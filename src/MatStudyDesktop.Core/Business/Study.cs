using System.Globalization;
using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Core.Business;

public enum StudyState
{
    /// <summary>This computer is connected to no MatStudy.</summary>
    NotConnected,
    /// <summary>The first answer has not come yet.</summary>
    Connecting,
    Connected,
    /// <summary>The server does not answer; the last answers are shown.</summary>
    Away,
    /// <summary>The server does not know this computer any more.</summary>
    SignedOut,
    /// <summary>Linux: the token lies in a closed keyring; the last answers are shown.</summary>
    Locked
}

/// <summary>A question to the server whose last answer is kept.</summary>
public sealed record Question<T>(string Path);

/// <summary>
/// The planner as the window sees it: who is signed in, the term they look at, and everything that can be asked and changed. Each area has its calls in Study.&lt;Area&gt;.cs.
/// Events come on any thread.
/// </summary>
public sealed partial class Study(MatStudyApp app) : IDisposable
{
    private static readonly Question<Me> AboutMe = new("me");
    private readonly SemaphoreSlim _refreshing = new(1, 1);
    private CancellationTokenSource? _listening;
    private Task _listener = Task.CompletedTask;

    public Me? Me { get; private set; }
    /// <summary>The term the person looks at: timetable, subjects and grades are of this one.</summary>
    public Term? Term => Me?.Terms.FirstOrDefault(term => term.Id == Me.Term) ?? Running ?? Me?.Terms.LastOrDefault();
    /// <summary>The term today lies in: today, homework and the next lesson always use it; null between two terms.</summary>
    public Term? Running => Me?.Terms.FirstOrDefault(term => term.Id == Me.Running);
    public bool IsUniversity => Me?.Kind == StudyKind.University;
    /// <summary>What the server cannot do is not shown.</summary>
    public bool Has(string feature) => Me?.Features.Contains(feature) == true;
    /// <summary>Those the person may share with.</summary>
    public IReadOnlyList<Group> ShareGroups => [.. (Me?.Groups ?? []).Where(group => group.CanShare)];
    public StudyState State { get; private set; } = StudyState.NotConnected;
    /// <summary>When the last answer came.</summary>
    public DateTimeOffset? LastAnswer { get; private set; }

    /// <summary>The state, the person or the term is another one.</summary>
    public event Action? Changed;
    /// <summary>Another device or somebody of a group has changed something: what is shown may be old.</summary>
    public event Action? ChangedElsewhere;
    /// <summary>This computer has changed something; the server does not tell it that again.</summary>
    public event Action? ChangedHere;
    /// <summary>What the server said instead of who the person is; null once it has answered.</summary>
    public string? Problem { get; private set; }

    public IReadOnlyList<string> Colors => Me?.Colors ?? [];

    // ---------------------------------------------------------------------------------------- the connection

    /// <summary>Shows what is kept at once, asks the server and listens for changes from then on.</summary>
    public void Start()
    {
        if (!app.IsConnected)
        {
            (Me, LastAnswer, Problem) = (null, null, null);
            Become(StudyState.NotConnected);
            Changed?.Invoke();
            return;
        }
        app.Kept.CleanUp();
        Me = Kept(AboutMe);
        LastAnswer = app.Kept.Time(AboutMe.Path);
        (State, Problem) = (StudyState.Connecting, null);
        Changed?.Invoke();
        _listening = new CancellationTokenSource();
        var stop = _listening.Token;
        _listener = Task.Run(() => ListenAsync(stop), CancellationToken.None);
    }

    public async Task StopAsync()
    {
        _listening?.Cancel();
        try { await _listener; }
        catch (OperationCanceledException) { }
        if (_sending is { } sending) await sending;
        _listening?.Dispose();
        _listening = null;
    }

    /// <summary>Holds the line on which the server says that something has changed. While it is down it tries again, a little later each time.</summary>
    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        var pause = TimeSpan.FromSeconds(2);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await app.OpenKeyringAsync(() => Become(StudyState.Locked), cancellationToken);
                await RefreshAsync(cancellationToken);
                await app.Client().ListenAsync(() =>
                {
                    pause = TimeSpan.FromSeconds(2);
                    // What happened while there was no line.
                    ChangedElsewhere?.Invoke();
                    _ = SendAnswersAsync();
                }, () => _ = OnChangedAsync(cancellationToken), cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (Exception exception) when (exception is HttpRequestException or IOException or StudyException or NotConnectedException or OperationCanceledException)
            {
                Heard(exception);
                app.LogFor<Study>().LogInformation("No line to the server: {Reason}", exception.Message);
                if (State == StudyState.SignedOut) return;
            }
            try { await Task.Delay(pause, app.Time, cancellationToken); }
            catch (OperationCanceledException) { return; }
            pause = pause * 2 < TimeSpan.FromMinutes(1) ? pause * 2 : TimeSpan.FromMinutes(1);
        }
    }

    private async Task OnChangedAsync(CancellationToken cancellationToken)
    {
        try { await RefreshAsync(cancellationToken); }
        catch (Exception exception) when (exception is HttpRequestException or StudyException or NotConnectedException or OperationCanceledException) { }
        ChangedElsewhere?.Invoke();
    }

    /// <summary>Asks anew who the person is, with their terms and groups.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        await _refreshing.WaitAsync(cancellationToken);
        try { (Me, Problem) = (await AskAsync(AboutMe, cancellationToken), null); }
        catch (StudyException exception)
        {
            Problem = exception.Message;
            Changed?.Invoke();
            throw;
        }
        finally { _refreshing.Release(); }
        Changed?.Invoke();
    }

    /// <summary>An answer or its absence says how the connection is.</summary>
    private void Heard(Exception? exception)
    {
        if (exception is null) LastAnswer = app.Time.GetUtcNow();
        Become(exception switch
        {
            StudyException { IsSignedOut: true } => StudyState.SignedOut,
            NotConnectedException { IsKeyringLocked: true } => StudyState.Locked,
            NotConnectedException => StudyState.NotConnected,
            null or StudyException => StudyState.Connected,
            _ => StudyState.Away
        });
    }

    private void Become(StudyState state)
    {
        if (State == state) return;
        State = state;
        if (state == StudyState.Connected) _ = SendAnswersAsync();
        Changed?.Invoke();
    }

    // ---------------------------------------------------------------------------------------- asking and changing

    /// <summary>The last answer, without asking.</summary>
    public T? Kept<T>(Question<T> question) where T : class
    {
        if (app.Kept.Read(question.Path) is not { } answer) return null;
        try { return StudyClient.Read<T>(answer); }
        // Kept by a version that saw it differently.
        catch (StudyException) { return null; }
    }

    public async Task<T> AskAsync<T>(Question<T> question, CancellationToken cancellationToken = default) where T : class => (await RenewAsync(question, cancellationToken)).Value;

    /// <summary>Shows the last answer at once and the present one when it says something else.</summary>
    public async Task ShowAsync<T>(Question<T> question, Action<T> show, CancellationToken cancellationToken) where T : class
    {
        var kept = Kept(question);
        if (kept is not null) show(kept);
        var (value, isNew) = await RenewAsync(question, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (isNew || kept is null) show(value);
    }

    private async Task<(T Value, bool IsNew)> RenewAsync<T>(Question<T> question, CancellationToken cancellationToken) where T : class
    {
        var answer = await RunAsync(client => client.GetAsync(question.Path, cancellationToken));
        var value = StudyClient.Read<T>(answer);
        var isNew = app.Kept.Save(question.Path, answer);
        if (!isNew) app.Kept.Touch(question.Path);
        return (value, isNew);
    }

    private async Task SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        await RunAsync(async client =>
        {
            await client.SendAsync(method, path, body, cancellationToken);
            return true;
        });
        ChangedHere?.Invoke();
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        var answer = await RunAsync(client => client.SendAsync<T>(method, path, body, cancellationToken));
        ChangedHere?.Invoke();
        return answer;
    }

    private async Task<T> RunAsync<T>(Func<StudyClient, Task<T>> work)
    {
        try
        {
            var result = await work(app.Client());
            Heard(null);
            return result;
        }
        catch (Exception exception) when (exception is HttpRequestException or StudyException or NotConnectedException)
        {
            Heard(exception);
            throw;
        }
    }

    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);
    private static string Text(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Text<T>(T word) where T : struct, Enum => word.ToString().ToLowerInvariant();
    /// <summary>"homework?show=open&page=2"; what is null is left out.</summary>
    private static string Path(string path, params (string Name, string? Value)[] query)
    {
        var given = query.Where(one => one.Value is { Length: > 0 }).Select(one => $"{one.Name}={Uri.EscapeDataString(one.Value!)}").ToList();
        return given.Count == 0 ? path : path + "?" + string.Join('&', given);
    }
    /// <summary>A new record or one that is changed.</summary>
    private Task<T> SaveAsync<T>(string path, long? id, object body, CancellationToken cancellationToken) =>
        id is { } known ? SendAsync<T>(HttpMethod.Put, $"{path}/{Text(known)}", body, cancellationToken) : SendAsync<T>(HttpMethod.Post, path, body, cancellationToken);
    private Task DeleteAsync(string path, long id, CancellationToken cancellationToken) => SendAsync(HttpMethod.Delete, $"{path}/{Text(id)}", null, cancellationToken);

    public void Dispose()
    {
        _listening?.Cancel();
        _listening?.Dispose();
        _listening = null;
    }
}
