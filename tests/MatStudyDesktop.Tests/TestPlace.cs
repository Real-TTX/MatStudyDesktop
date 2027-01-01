using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Tests;

/// <summary>A folder that is gone at the end, also when a file is let go of a moment late.</summary>
internal sealed class TestFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("matstudy-client-").FullName;

    public void Dispose()
    {
        for (var round = 0; ; round++)
        {
            try { Directory.Delete(Path, recursive: true); return; }
            catch (IOException) when (round < 20) { Thread.Sleep(50); }
        }
    }
}

/// <summary>A MatStudy of its own on this computer, with a clock that stands at the day of <see cref="FakeStudy"/>.</summary>
/// <param name="isStudent">Lena at a university instead of Anna at a school.</param>
internal sealed class TestPlace(bool isStudent = false) : IDisposable
{
    private readonly TestFolder _folder = new();

    public FakeStudy Server { get; } = new(isStudent);
    public Clock Time { get; } = new();

    public MatStudyApp Start() => new(new AppPaths(_folder.Path) { IsSeparate = true }, "0.1.0", new Borrowed(Server), Time);

    public async Task<MatStudyApp> ConnectAsync()
    {
        var app = Start();
        Server.Confirm();
        await app.ConnectAsync("study.example.com", StudyHost.Own, _ => { }, default);
        await Until(() => app.Study.State == StudyState.Connected && app.Study.Me is not null);
        return app;
    }

    public static async Task Until(Func<bool> isSo)
    {
        for (var round = 0; round < 400 && !isSo(); round++) await Task.Delay(25);
        Assert.True(isSo());
    }

    public void Dispose() => _folder.Dispose();

    /// <summary>The app disposes of its handler; the server is still wanted for the next start.</summary>
    private sealed class Borrowed(HttpMessageHandler server) : DelegatingHandler(server)
    {
        protected override void Dispose(bool disposing) { }
    }

    /// <summary>Stands still until it is moved; what waits goes on in real time.</summary>
    internal sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(FakeStudy.Moment, TimeZoneInfo.Local.GetUtcOffset(FakeStudy.Moment));
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }
}
