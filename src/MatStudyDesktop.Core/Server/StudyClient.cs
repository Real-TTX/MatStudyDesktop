using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Core.Server;

public sealed record DeviceStart(string DeviceCode, string UserCode, string VerificationUrl, int Interval, int ExpiresIn);
public sealed record DeviceKey(string Token, string AccountName);

/// <summary>MatStudy has answered, and the answer is no. <see cref="Exception.Message"/> is its sentence for the person, <see cref="Field"/> the field it is about.</summary>
public sealed class StudyException(string code, string message, HttpStatusCode status, string? field = null) : Exception(message)
{
    public string Code { get; } = code;
    public string? Field { get; } = field;
    /// <summary>This computer was signed out at the server; nothing goes on before it is connected again.</summary>
    public bool IsSignedOut => status == HttpStatusCode.Unauthorized;
    public bool IsMissing => status == HttpStatusCode.NotFound;
    /// <summary>Too many calls: a little later it works.</summary>
    public bool IsTooMany => status == HttpStatusCode.TooManyRequests;
}

/// <summary>The API of MatStudy for apps (docs/APP-API.md there): the same calls at a MatStudy of its own and in MatCloud, only their address and the sign-in differ.</summary>
public sealed class StudyClient(HttpClient http, string server, StudyHost host, string? token)
{
    /// <summary>The address of MatCloud.</summary>
    public const string CloudAddress = "https://matcloud.info";
    /// <summary>This program as MatStudy knows it.</summary>
    public const string Name = "matstudy-desktop";
    /// <summary>MatStudy as MatCloud knows it.</summary>
    private const string CloudApp = "study";
    private const string CloudDevices = "/api/v1/devices/";
    private readonly string _server = Normalize(server);
    private readonly string _base = host == StudyHost.Cloud ? "/api/v1/study/" : "/api/apps/v1/";

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) { Converters = { new ClockConverter(), new WordConverter() } };

    /// <summary>What a person types, as an address: without a scheme it is https.</summary>
    public static string Normalize(string address)
    {
        var text = address.Trim();
        if (!text.Contains("://", StringComparison.Ordinal)) text = "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var url) && url.Scheme is "https" or "http" && url.Host.Length > 0
            ? url.GetLeftPart(UriPartial.Path).TrimEnd('/') : throw new ArgumentException(T("Das ist keine gültige Adresse.", "This is not a valid address."), nameof(address));
    }

    public async Task<DeviceStart> StartAsync(string deviceName, string version, CancellationToken cancellationToken)
    {
        if (host == StudyHost.Own) return await SendAsync<DeviceStart>(HttpMethod.Post, "device/start", new { client = Name, deviceName }, cancellationToken);
        var platform = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";
        try
        {
            var link = await SendAsync<CloudLink>(HttpMethod.Post, CloudDevices + "link", new { deviceName, platform, appVersion = version, app = CloudApp }, cancellationToken);
            return new DeviceStart(link.PollToken, link.Code, link.VerificationUrl, link.IntervalSeconds, link.ExpiresInSeconds);
        }
        catch (StudyException exception) when (exception.Field == "app")
        {
            throw new StudyException("app", T("Dieses MatCloud kennt MatStudy noch nicht. Es braucht ein Update.", "This MatCloud does not know MatStudy yet. It needs an update."), HttpStatusCode.UnprocessableEntity);
        }
    }

    /// <returns>Null as long as nobody has said yes.</returns>
    public async Task<DeviceKey?> PollAsync(string deviceCode, CancellationToken cancellationToken)
    {
        if (host == StudyHost.Cloud)
        {
            var poll = await SendAsync<CloudPoll>(HttpMethod.Post, CloudDevices + "link/poll", new { pollToken = deviceCode }, cancellationToken);
            return poll.State switch
            {
                CloudLinkState.Approved when poll.Login is { } login => new DeviceKey(login.Token, login.Account.DisplayName),
                CloudLinkState.Denied => throw new StudyException("access_denied", T("Die Anmeldung wurde im Browser abgelehnt.", "The sign-in was refused in the browser."), HttpStatusCode.Forbidden),
                CloudLinkState.Expired => throw new StudyException("expired_token", T("Der Code ist abgelaufen. Versuche es noch einmal.", "The code has expired. Try again."), HttpStatusCode.Forbidden),
                _ => null
            };
        }
        try { return await SendAsync<DeviceKey>(HttpMethod.Post, "device/poll", new { deviceCode }, cancellationToken); }
        catch (StudyException exception) when (exception.Code == "authorization_pending") { return null; }
    }

    public Task SignOutAsync(CancellationToken cancellationToken) => SendAsync(HttpMethod.Post, host == StudyHost.Cloud ? CloudDevices + "logout" : "device/logout", null, cancellationToken);

    /// <summary>The answer as it came: what is shown is also kept for the next start and for the time without a connection.</summary>
    public async Task<byte[]> GetAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await AskAsync(HttpMethod.Get, path, null, cancellationToken);
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    public async Task SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var response = await AskAsync(method, path, ContentOf(body), cancellationToken);
    }

    public async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var response = await AskAsync(method, path, ContentOf(body), cancellationToken);
        return Read<T>(await response.Content.ReadAsByteArrayAsync(cancellationToken), response.StatusCode);
    }

    public static T Read<T>(byte[] answer, HttpStatusCode status = HttpStatusCode.OK)
    {
        try { return JsonSerializer.Deserialize<T>(answer, Json) ?? throw NotMatStudy(status); }
        catch (JsonException) { throw NotMatStudy(status); }
    }

    private static HttpContent? ContentOf(object? body) => body is null ? null : body as HttpContent ?? JsonContent.Create(body, body.GetType(), options: Json);

    /// <summary>Hears every change that somebody else or another device of the person makes, until the line ends: the server ends it after ten minutes.</summary>
    /// <param name="open">The line is there.</param>
    public async Task ListenAsync(Action open, Action changed, CancellationToken cancellationToken)
    {
        using var request = Request(HttpMethod.Get, "live");
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode) throw await ProblemAsync(response, cancellationToken);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(cancellationToken));
        open();
        while (true)
        {
            // A word comes at least every 25 seconds; a line that says nothing for a minute is dead.
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            limit.CancelAfter(TimeSpan.FromSeconds(60));
            string? line;
            try { line = await reader.ReadLineAsync(limit.Token); }
            catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) { throw new HttpRequestException("The line is silent.", exception); }
            if (line is null) return;
            if (line == "event: changed") changed();
        }
    }

    /// <param name="path">One that begins with a slash belongs to MatCloud itself, not to MatStudy in it.</param>
    private HttpRequestMessage Request(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, _server + (path.StartsWith('/') ? path : _base + path));
        if (host == StudyHost.Cloud) request.Headers.Add("X-MatCloud-Protocol", "1");
        if (token is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.AcceptLanguage.ParseAdd(T("de", "en"));
        return request;
    }

    private async Task<HttpResponseMessage> AskAsync(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(content is MultipartFormDataContent ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(30));
        using var request = Request(method, path);
        request.Content = content;
        HttpResponseMessage response;
        try { response = await http.SendAsync(request, limit.Token); }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested) { throw new HttpRequestException("MatStudy does not answer.", exception); }
        if (response.IsSuccessStatusCode) return response;
        using (response) throw await ProblemAsync(response, cancellationToken);
    }

    private static async Task<Exception> ProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        // What stands in front of MatStudy answers for it while it starts or is away.
        if (response.StatusCode is HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout) return new HttpRequestException("MatStudy is away.");
        try
        {
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json, cancellationToken);
            return new StudyException(problem.TryGetProperty("error", out var code) ? code.GetString() ?? "" : "", problem.GetProperty("message").GetString() ?? "", response.StatusCode, problem.TryGetProperty("field", out var field) ? field.GetString() : null);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or NotSupportedException) { return NotMatStudy(response.StatusCode); }
    }

    private static StudyException NotMatStudy(HttpStatusCode status) =>
        new("unknown", T($"Unter dieser Adresse antwortet kein MatStudy (HTTP {(int)status}).", $"No MatStudy answers at this address (HTTP {(int)status})."), status == HttpStatusCode.Unauthorized ? HttpStatusCode.Forbidden : status);

    /// <summary>The words of the server are in lower case and written together ("movedaway"). One this program does not know yet is no error: it becomes "other" where there is one, else the first value, which is the harmless one.</summary>
    private sealed class WordConverter : JsonConverterFactory
    {
        public override bool CanConvert(Type type) => type.IsEnum;
        public override JsonConverter CreateConverter(Type type, JsonSerializerOptions options) => (JsonConverter)Activator.CreateInstance(typeof(Of<>).MakeGenericType(type))!;

        private sealed class Of<T> : JsonConverter<T> where T : struct, Enum
        {
            private static readonly T Unknown = Enum.TryParse<T>("Other", out var other) ? other : default;
            public override T Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
                reader.TokenType != JsonTokenType.String ? throw new JsonException() : reader.GetString() is { } word && !char.IsAsciiDigit(word.FirstOrDefault()) && Enum.TryParse<T>(word, ignoreCase: true, out var known) ? known : Unknown;
            public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString().ToLowerInvariant());
        }
    }

    private enum CloudLinkState
    {
        Pending,
        Approved,
        Denied,
        Expired
    }

    private sealed record CloudLink(string Code, string VerificationUrl, string PollToken, int ExpiresInSeconds, int IntervalSeconds);
    private sealed record CloudPoll(CloudLinkState State, CloudLogin? Login);
    private sealed record CloudLogin(string Token, CloudAccount Account);
    private sealed record CloudAccount(string DisplayName);

    /// <summary>A form with pictures (multipart/form-data).</summary>
    public static MultipartFormDataContent Form(IEnumerable<KeyValuePair<string, string>> fields, IEnumerable<KeyValuePair<string, Picture>> pictures)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields) form.Add(new StringContent(value), name);
        foreach (var (name, picture) in pictures)
        {
            var part = new ByteArrayContent(picture.Data);
            part.Headers.ContentType = new MediaTypeHeaderValue(TypeOf(picture.Data));
            form.Add(part, name, "photo");
        }
        return form;
    }

    private static string TypeOf(byte[] data) => data is [0x89, 0x50, ..] ? "image/png" : data is [0x52, 0x49, 0x46, 0x46, ..] ? "image/webp" : data is [0x47, 0x49, 0x46, ..] ? "image/gif" : "image/jpeg";

    /// <summary>"17:00", the way the server writes a time.</summary>
    private sealed class ClockConverter : JsonConverter<TimeOnly>
    {
        public override TimeOnly Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
            TimeOnly.TryParseExact(reader.GetString(), ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : throw new JsonException();
        public override void Write(Utf8JsonWriter writer, TimeOnly value, JsonSerializerOptions options) => writer.WriteStringValue(value.ToString("HH:mm", CultureInfo.InvariantCulture));
    }
}
