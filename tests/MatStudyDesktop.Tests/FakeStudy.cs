using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

/// <summary>
/// A small MatStudy in memory. It answers as docs/APP-API.md of MatStudy says, and what is changed in it stays changed.
/// What belongs to the person lies in tables as a real server had it (Data/anna.json, Data/lena.json, their days moved by whole weeks), one row for each record; what follows from it – the
/// timetable of a day, averages, what is due – is worked out when somebody asks. Each area does its part in FakeStudy.&lt;Area&gt;.cs: <c>On("POST", "homework/*/check", call => …)</c>.
/// </summary>
internal sealed partial class FakeStudy : HttpMessageHandler
{
    public const string Address = "https://study.example.com";
    /// <summary>A Thursday in the middle of a morning: for Anna history is over, biology runs in another room, English is next. The tests set the clock to it.</summary>
    public static readonly DateTime Moment = new(2027, 1, 14, 9, 20, 0);
    public static readonly DateOnly Today = DateOnly.FromDateTime(Moment);
    private static readonly DateOnly RecordedWeek = new(2026, 12, 28);

    /// <summary>One request: "homework/7/check" has the parts "homework", "7", "check".</summary>
    internal sealed record Call(string Method, string Path, IReadOnlyDictionary<string, string> Query, JsonObject Json, IReadOnlyList<byte[]> Photos)
    {
        public string[] Parts { get; } = Path.Split('/');
        public long Id(int part) => long.TryParse(Parts.ElementAtOrDefault(part), out var id) ? id : 0;
        public DateOnly? Day(string name) => Query.TryGetValue(name, out var text) ? DateOnly.ParseExact(text, "yyyy-MM-dd") : null;
        public long? Number(string name) => Query.TryGetValue(name, out var text) ? long.Parse(text) : null;
        public string? Word(string name) => Query.GetValueOrDefault(name);
    }

    private readonly Lock _gate = new();
    private readonly List<(string Method, string Path, string Body)> _asked = [];
    private readonly List<(string Method, string[] Parts, Func<Call, HttpResponseMessage> Answer)> _handlers = [];
    private readonly List<LiveContent> _lines = [];
    private long _next = 1000;
    private bool _isConfirmed;

    /// <param name="isStudent">Lena at a university instead of Anna at a school.</param>
    public FakeStudy(bool isStudent = false)
    {
        var recorded = Moved(JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", isStudent ? "lena.json" : "anna.json")))!, new DateOnly(2027, 1, 11).DayNumber - RecordedWeek.DayNumber)!.AsObject();
        Me = recorded["me"]!.AsObject();
        Degree = recorded["studies"] as JsonObject;
        Tables = recorded["tables"]!.AsObject().ToDictionary(table => table.Key, table => table.Value!.AsArray().Select(row => row!.AsObject()).ToList());
        MemberPlans = recorded["plans"]!.AsObject().ToDictionary(plan => plan.Key, plan => plan.Value!.AsArray().Select(day => day!.AsObject()).ToList());
        On("GET", "me", _ => Json(MyAnswer()));
        On("PUT", "me/kind", call => { Me["kind"] = call.Json.Text("kind"); return Nothing; });
        On("PUT", "me/notifications", call => { Me["notifications"] = call.Json.DeepClone(); return Nothing; });
        AddSetup();
        AddTimetable();
        AddWork();
        AddGrades();
        AddCards();
        AddGroups();
        AddDay();
    }

    // Each area answers its questions in a file of its own.
    partial void AddSetup();
    partial void AddTimetable();
    partial void AddWork();
    partial void AddGrades();
    partial void AddCards();
    partial void AddGroups();
    partial void AddDay();

    /// <summary>Who the person is and what holds for everything.</summary>
    public JsonObject Me { get; }
    /// <summary>The degree of a student.</summary>
    public JsonObject? Degree { get; set; }
    public Dictionary<string, List<JsonObject>> Tables { get; }
    /// <summary>The timetables of the members who show theirs, by "group/member".</summary>
    public Dictionary<string, List<JsonObject>> MemberPlans { get; }
    public bool IsAway { get; set; }
    /// <summary>No answer comes before this has ended.</summary>
    public Task Silence { get; set; } = Task.CompletedTask;
    public bool IsSignedOut { get; set; }
    /// <summary>False: a MatCloud from before MatStudy.</summary>
    public bool KnowsMatStudy { get; set; } = true;
    /// <summary>The person says no in the browser.</summary>
    public bool IsDenied { get; set; }
    /// <summary>The next change is refused with this sentence at this field.</summary>
    public (string Field, string Message)? Refuses { get; set; }
    public IReadOnlyList<(string Method, string Path, string Body)> Asked { get { lock (_gate) return [.. _asked]; } }
    public void Confirm() => _isConfirmed = true;
    /// <summary>Somebody else has changed something: everybody who listens hears it.</summary>
    public void Tell() { lock (_gate) foreach (var line in _lines) line.Say("event: changed\ndata: {}\n\n"); }
    /// <summary>The server ends the lines, as it does every ten minutes.</summary>
    public void HangUp()
    {
        lock (_gate)
        {
            foreach (var line in _lines) line.End();
            _lines.Clear();
        }
    }

    // ---------------------------------------------------------------------------------------- what the areas use

    /// <summary>Answers a kind of request; * stands for one part of the path. What is added later comes first.</summary>
    public void On(string method, string path, Func<Call, HttpResponseMessage> answer) => _handlers.Insert(0, (method, path.Split('/'), answer));

    public List<JsonObject> Rows(string table) => Tables.TryGetValue(table, out var rows) ? rows : Tables[table] = [];
    public JsonObject? Find(string table, long? id) => id is null ? null : Rows(table).Find(row => row.Id("id") == id);
    public JsonObject Added(string table, JsonObject row)
    {
        Rows(table).Add(row);
        return row;
    }
    /// <summary>The number of something new.</summary>
    public long New() => ++_next;
    public long TermId => Me.Id("term") ?? 0;

    /// <summary>{ id, name, short, color } of a subject, or null.</summary>
    public JsonNode? SubjectName(long? id) => Find("subjects", id) is { } subject ? new JsonObject { ["id"] = id, ["name"] = subject.Text("name"), ["short"] = subject.Text("short"), ["color"] = subject.Text("color") } : null;

    /// <summary>Who shared it: the person, with this group; null without one.</summary>
    public JsonNode? Shared(long? group) => GroupOf(group) is { } found
        ? new JsonObject { ["group"] = group, ["groupName"] = found.Text("name"), ["name"] = Me["person"]!.AsObject().Text("name"), ["isMe"] = true, ["canUnshare"] = true } : null;
    public IEnumerable<JsonObject> Groups => Me["groups"]!.AsArray().Select(group => group!.AsObject());
    public JsonObject? GroupOf(long? id) => Groups.FirstOrDefault(group => group.Id("id") == id);
    public static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <summary>Takes something out of its group: one's own stays, that of somebody else is gone.</summary>
    public HttpResponseMessage Unshare(string table, long id)
    {
        if (Find(table, id) is not { } row || row["shared"] is not JsonObject shared) return Missing;
        if (!shared.Flag("canUnshare")) return Forbidden;
        if (row.Flag("canEdit")) row["shared"] = null;
        else Rows(table).Remove(row);
        return Nothing;
    }

    /// <summary>Fifty rows, as the server gives them.</summary>
    public static HttpResponseMessage PageOf(IEnumerable<JsonObject> rows, Call call) => Json(new JsonArray([.. rows.Skip((int)((call.Number("page") ?? 1) - 1) * 50).Take(50).Select(row => row.DeepClone())]));
    public static HttpResponseMessage Json(JsonNode? answer, HttpStatusCode status = HttpStatusCode.OK) => new(status) { Content = new StringContent(answer?.ToJsonString() ?? "null", Encoding.UTF8, "application/json") };
    public static HttpResponseMessage Json(IEnumerable<JsonObject> rows) => Json(new JsonArray([.. rows.Select(row => row.DeepClone())]));
    /// <summary>One of the records of the program, written as the server does.</summary>
    public static HttpResponseMessage Json(object answer) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(answer, answer.GetType(), StudyClient.Json), Encoding.UTF8, "application/json") };
    public static HttpResponseMessage Nothing => new(HttpStatusCode.NoContent);
    public static HttpResponseMessage Missing => Problem(HttpStatusCode.NotFound, "not_found", "Das gibt es nicht mehr.");
    public static HttpResponseMessage Forbidden => Problem(HttpStatusCode.Forbidden, "forbidden", "Das darfst du hier nicht.");
    public static HttpResponseMessage Invalid(string field, string message = "Bitte dieses Feld ausfüllen.") => Problem(HttpStatusCode.UnprocessableEntity, "invalid", message, field);
    public static HttpResponseMessage Problem(HttpStatusCode status, string error, string message, string? field = null) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(new { error, message, field }, StudyClient.Json), Encoding.UTF8, "application/json") };
    public static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    // ---------------------------------------------------------------------------------------- other people

    /// <summary>Somebody who has just signed up: no kind, no term.</summary>
    public void NotStarted()
    {
        Empty();
        (Me["kind"], Me["term"], Me["running"]) = (null, null, null);
        (Tables["terms"], Tables["periods"]) = ([], []);
    }

    /// <summary>A person with a term and the times of the lessons, but without any entry.</summary>
    public void Empty()
    {
        foreach (var table in Tables.Keys.Where(table => table is not ("terms" or "periods")).ToList()) Tables[table] = [];
        MemberPlans.Clear();
        Me["groups"] = new JsonArray();
    }

    /// <summary>What a server cannot do is not in its features.</summary>
    public void Cannot(string feature) => Me["features"] = new JsonArray([.. Me["features"]!.AsArray().Where(one => one!.GetValue<string>() != feature).Select(one => one!.DeepClone())]);

    public JsonObject MyAnswer()
    {
        Me["terms"] = new JsonArray([.. Rows("terms").Select(term => term.DeepClone())]);
        return Me;
    }

    // ---------------------------------------------------------------------------------------- answering

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var data = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
        var body = Encoding.UTF8.GetString(data);
        var url = request.RequestUri!;
        var isCloud = url.AbsolutePath.StartsWith("/api/v1/", StringComparison.Ordinal);
        if (isCloud && !request.Headers.Contains("X-MatCloud-Protocol")) return Problem(HttpStatusCode.BadRequest, "protocol", "");
        var path = url.AbsolutePath[(url.AbsolutePath.StartsWith("/api/v1/study/", StringComparison.Ordinal) ? "/api/v1/study/" : isCloud ? "/api/v1/" : "/api/apps/v1/").Length..];
        await Silence.WaitAsync(cancellationToken);
        lock (_gate)
        {
            _asked.Add((request.Method.Method, path + url.Query, body));
            if (IsAway) throw new HttpRequestException(HttpRequestError.ConnectionError, "away");
            var isSignIn = path.StartsWith("device", StringComparison.Ordinal);
            if (IsSignedOut && !isSignIn) return Problem(HttpStatusCode.Unauthorized, "unauthorized", "Bitte melde dich an.");
            if (request.Method != HttpMethod.Get && !isSignIn && Refuses is { } refusal)
            {
                Refuses = null;
                return Invalid(refusal.Field, refusal.Message);
            }
            if (path == "live")
            {
                var line = new LiveContent();
                _lines.Add(line);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = line };
            }
            if (path.StartsWith("photos/", StringComparison.Ordinal)) return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(TestPictures.Make(long.Parse(path[7..]))) };
            var query = url.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]));
            var (fields, photos) = request.Content is MultipartFormDataContent form ? Form(form) : (body.Length == 0 ? [] : JsonNode.Parse(body)!.AsObject(), []);
            var call = new Call(request.Method.Method, path, query, fields, photos);
            if (isSignIn) return SignIn(call);
            var (_, _, answer) = _handlers.Find(one => one.Method == call.Method && one.Parts.Length == call.Parts.Length && one.Parts.Zip(call.Parts).All(pair => pair.First == "*" || pair.First == pair.Second));
            return answer?.Invoke(call) ?? Missing;
        }
    }

    /// <summary>The fields of a form as texts, an empty one as null, and its pictures; removePhotos may come more than once.</summary>
    private static (JsonObject, IReadOnlyList<byte[]>) Form(MultipartFormDataContent form)
    {
        var (fields, photos) = (new JsonObject(), new List<byte[]>());
        foreach (var part in form)
        {
            var name = part.Headers.ContentDisposition!.Name!.Trim('"');
            var data = part.ReadAsByteArrayAsync().GetAwaiter().GetResult();
            if (part.Headers.ContentDisposition.FileName is not null) photos.Add(data);
            else if (name == "removePhotos") (fields[name] ??= new JsonArray()).AsArray().Add(Encoding.UTF8.GetString(data));
            else fields[name] = data.Length == 0 ? null : Encoding.UTF8.GetString(data);
        }
        return (fields, photos);
    }

    private HttpResponseMessage SignIn(Call call)
    {
        var person = Me["person"]!.AsObject();
        return call.Path switch
        {
            "device/start" => Json(new { deviceCode = "code-1", userCode = "KRTM-4821", verificationUrl = Address + "/Account/Apps/Link?code=KRTM-4821", interval = 1, expiresIn = 600 }),
            "device/poll" => _isConfirmed ? Json(new { token = "mst_test", accountName = person.Text("name") }) : Problem(HttpStatusCode.PreconditionRequired, "authorization_pending", ""),
            // The sign-in of MatCloud, whose app MatStudy is.
            "devices/link" when !KnowsMatStudy || call.Json.Text("app") != "study" => Problem(HttpStatusCode.UnprocessableEntity, "invalid", "Diese Anwendung gibt es nicht.", "app"),
            "devices/link" => Json(new { code = "KRTM-4821", verificationUrl = Address + "/link?code=KRTM-4821", pollToken = "poll-1", expiresInSeconds = 600, intervalSeconds = 1 }),
            "devices/link/poll" when IsDenied => Json(new { state = "Denied" }),
            "devices/link/poll" => _isConfirmed ? Json(new { state = "Approved", login = new { token = "mct_test", deviceId = 7, account = new { userName = person.Text("email"), displayName = person.Text("name") } } }) : Json(new { state = "Pending" }),
            "device/logout" or "devices/logout" => Nothing,
            _ => Missing
        };
    }

    /// <summary>Every day and every moment in it, so many days later.</summary>
    private static JsonNode? Moved(JsonNode? value, int days) => value switch
    {
        JsonObject item => new JsonObject(item.Select(pair => KeyValuePair.Create(pair.Key, Moved(pair.Value, days)))),
        JsonArray list => new JsonArray([.. list.Select(one => Moved(one, days))]),
        JsonValue one when one.GetValueKind() == JsonValueKind.String && one.GetValue<string>() is { Length: >= 10 } text && (text.Length == 10 || text[10] == 'T') && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", out var day) => Text(day.AddDays(days)) + text[10..],
        JsonValue one when one.GetValueKind() == JsonValueKind.String && one.GetValue<string>() is var text && text.StartsWith("FREQ=", StringComparison.Ordinal) && Core.Models.Rule.Parse(text) is { Until: { } until } rule => (rule with { Until = until.AddDays(days) }).Text,
        _ => value?.DeepClone()
    };

    /// <summary>The line that stays open.</summary>
    private sealed class LiveContent : HttpContent
    {
        private readonly System.IO.Pipelines.Pipe _pipe = new();
        public LiveContent()
        {
            Headers.ContentType = new MediaTypeHeaderValue("text/event-stream");
            Say(": hello\n\n");
        }
        public void Say(string words)
        {
            System.Buffers.BuffersExtensions.Write(_pipe.Writer, Encoding.UTF8.GetBytes(words));
            _ = _pipe.Writer.FlushAsync().AsTask();
        }
        public void End() => _pipe.Writer.Complete();
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult(_pipe.Reader.AsStream());
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => throw new NotSupportedException();
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
    }
}

/// <summary>What a body or a row has: numbers and flags may be texts (in a form), null and what is missing is nothing.</summary>
internal static class JsonRows
{
    private static string? Raw(JsonObject row, string name) => row[name] is JsonValue value && value.GetValueKind() != JsonValueKind.Null ? value.ToString() : null;
    public static long? Id(this JsonObject row, string name) => long.TryParse(Raw(row, name), out var id) ? id : null;
    public static int? Int(this JsonObject row, string name) => int.TryParse(Raw(row, name), out var number) ? number : null;
    public static decimal? Number(this JsonObject row, string name) => decimal.TryParse(Raw(row, name), System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : null;
    public static bool Flag(this JsonObject row, string name) => bool.TryParse(Raw(row, name), out var isSo) && isSo;
    /// <summary>Without the spaces around it; an empty one is none.</summary>
    public static string? Text(this JsonObject row, string name) => Raw(row, name)?.Trim() is { Length: > 0 } text ? text : null;
    public static DateOnly? Day(this JsonObject row, string name) => Text(row, name) is { } text ? DateOnly.ParseExact(text, "yyyy-MM-dd") : null;
    public static TimeOnly? Time(this JsonObject row, string name) => Text(row, name) is { } text ? TimeOnly.ParseExact(text, "HH:mm") : null;
    public static IReadOnlyList<JsonObject> Objects(this JsonObject row, string name) => [.. (row[name] as JsonArray ?? []).OfType<JsonObject>()];
    /// <summary>These fields, null where the body has none.</summary>
    public static JsonObject Fields(this JsonObject row, params string[] names) => new(names.Select(name => KeyValuePair.Create(name, row[name] is JsonValue value && value.GetValueKind() == JsonValueKind.String ? Text(row, name) : row[name]?.DeepClone())));
    /// <summary>Puts these fields over those of the row.</summary>
    public static JsonObject With(this JsonObject row, JsonObject fields)
    {
        foreach (var (name, value) in fields) row[name] = value?.DeepClone();
        return row;
    }
}
