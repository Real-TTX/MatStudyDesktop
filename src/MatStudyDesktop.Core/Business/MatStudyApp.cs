using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Learning;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Core.Business;

/// <summary>Everything one running MatStudy shares: its files, its connection and its log.</summary>
public sealed class MatStudyApp : IDisposable
{
    private readonly ILoggerFactory _logs;
    private readonly TokenStore _tokens;
    private readonly HttpClient _http;
    private string? _token;
    /// <summary>Linux: the token lies in a closed keyring, and <see cref="Business.Study"/> waits until that is open.</summary>
    private volatile bool _isLocked;

    public MatStudyApp(AppPaths paths, string version, HttpMessageHandler? handler = null, TimeProvider? time = null)
    {
        (Paths, Version, Time) = (paths, version, time ?? TimeProvider.System);
        _logs = LoggerFactory.Create(logging => logging.AddProvider(new FileLog(paths.LogFolder)));
        _tokens = new TokenStore(paths);
        // The window does not wait until somebody has typed the password of the keyring.
        _isLocked = _tokens.IsLocked;
        if (!_isLocked) _token = _tokens.Read();
        // Whoever asks sets the limits: the line for the changes stays open.
        _http = new HttpClient(handler ?? new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5), ConnectTimeout = TimeSpan.FromSeconds(15), UseCookies = false }) { Timeout = Timeout.InfiniteTimeSpan };
        Settings = new JsonFile<AppSettings>(paths.SettingsFile);
        Kept = new KeptAnswers(Path.Combine(paths.DataFolder, "kept"));
        Answers = new AnswerBox(Path.Combine(paths.DataFolder, "answers.json"));
        Study = new Study(this);
    }

    /// <summary>What people call this computer; MATSTUDY_COMPUTER_NAME gives it another one, for example for pictures.</summary>
    public static string ComputerName { get; } = Environment.GetEnvironmentVariable("MATSTUDY_COMPUTER_NAME") is { Length: > 0 } name ? name : Environment.MachineName.Split('.')[0];

    public AppPaths Paths { get; }
    public string Version { get; }
    public TimeProvider Time { get; }
    public JsonFile<AppSettings> Settings { get; }
    public KeptAnswers Kept { get; }
    /// <summary>What the person has answered to cards and the server does not know yet.</summary>
    internal AnswerBox Answers { get; }
    public Study Study { get; }

    public bool IsConnected => Settings.Read().Server.Length > 0 && (_token is not null || _isLocked);

    public ILogger<T> LogFor<T>() => _logs.CreateLogger<T>();

    internal StudyClient Client() => Settings.Read() is { Server.Length: > 0 } settings && _token is { } token
        ? new StudyClient(_http, settings.Server, settings.Host, token) : throw new NotConnectedException(_isLocked);

    /// <summary>Linux: goes on when the keyring with the token is open. The desktop asks for its password, once; after a "no" somebody may open it for another program.</summary>
    internal async Task OpenKeyringAsync(Action onLocked, CancellationToken cancellationToken)
    {
        if (!OperatingSystem.IsLinux() || !_isLocked) return;
        await LinuxApp.WaitForKeyringAsync(cancellationToken, onLocked);
        cancellationToken.ThrowIfCancellationRequested();
        _token = _tokens.Read();
        _isLocked = _token is null && _tokens.IsLocked;
    }

    /// <summary>Connects this computer: <paramref name="show"/> gets the address to open and the code to compare, then the person decides in the browser.</summary>
    public async Task ConnectAsync(string server, StudyHost host, Action<DeviceStart> show, CancellationToken cancellationToken)
    {
        server = StudyClient.Normalize(server);
        var client = new StudyClient(_http, server, host, null);
        var start = await client.StartAsync(ComputerName, Version, cancellationToken);
        show(start);
        DeviceKey? key = null;
        var (pause, end) = (Math.Max(1, start.Interval), Time.GetUtcNow().AddSeconds(start.ExpiresIn));
        while (key is null)
        {
            try { key = await client.PollAsync(start.DeviceCode, cancellationToken); }
            // The person is still in the browser: it asks less often and goes on as long as the code is good.
            catch (Exception exception) when (exception is HttpRequestException or StudyException { IsTooMany: true } && Time.GetUtcNow() < end) { pause = Math.Min(pause * 2, 15); }
            if (key is null) await Task.Delay(TimeSpan.FromSeconds(pause), Time, cancellationToken);
        }
        var me = await new StudyClient(_http, server, host, key.Token).SendAsync<Me>(HttpMethod.Get, "me", null, cancellationToken);
        await Study.StopAsync();
        // Another person or another server: nothing of the one before may show up.
        var before = Settings.Read();
        if (before.Server != server || before.Account != me.Person.Email) Forget();
        await Task.Run(() => _tokens.Save(key.Token), CancellationToken.None);
        (_token, _isLocked) = (key.Token, false);
        Settings.Update(settings => settings with { Server = server, Host = host, Account = me.Person.Email, AccountName = me.Person.Name });
        Study.Start();
    }

    /// <summary>The data stay at the server. Without a connection the key is forgotten here all the same.</summary>
    public async Task DisconnectAsync(CancellationToken cancellationToken)
    {
        await Study.StopAsync();
        try { await Client().SignOutAsync(cancellationToken); }
        catch (Exception exception) when (exception is HttpRequestException or StudyException or NotConnectedException) { LogFor<MatStudyApp>().LogWarning("MatStudy was not told about the disconnecting: {Reason}", exception.Message); }
        await Task.Run(_tokens.Delete, CancellationToken.None);
        (_token, _isLocked) = (null, false);
        Forget();
        Settings.Update(settings => settings with { Server = "", Host = StudyHost.Own, Account = "", AccountName = "" });
        Study.Start();
    }

    private void Forget()
    {
        Kept.Clear();
        Answers.Clear();
        Settings.Update(settings => settings with { LastEvening = null, Told = new Dictionary<string, DateOnly>() });
    }

    public void Dispose()
    {
        Study.Dispose();
        _http.Dispose();
        _logs.Dispose();
    }
}

/// <param name="isKeyringLocked">Linux: it is, but its token lies in a closed keyring.</param>
public sealed class NotConnectedException(bool isKeyringLocked = false) : Exception(isKeyringLocked
    ? T("Der Schlüsselbund ist gesperrt. Starte MatStudy neu und gib sein Kennwort ein.", "The keyring is locked. Restart MatStudy and enter its password.")
    : T("Dieser Computer ist mit keinem MatStudy verbunden.", "This computer is not connected to a MatStudy."))
{
    public bool IsKeyringLocked => isKeyringLocked;
}
