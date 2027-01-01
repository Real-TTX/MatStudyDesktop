using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Tests;

/// <summary>
/// Everything the program asks, against a real TEST MatStudy that tests/e2e/seed.mjs of MatStudy has filled: MATSTUDY_SERVER and MATSTUDY_TOKEN (Anna, a pupil), MATSTUDY_OTHER_TOKEN for a second
/// computer of hers and MATSTUDY_STUDENT_TOKEN for Lena, a student (MatStudy: scripts/test-token.mjs). MATSTUDY_HOST=cloud: the server is a MatCloud, the tokens those of devices of the app "study".
/// Each area has its calls in &lt;Area&gt;LiveTests.cs; a test deletes what it has made.
/// </summary>
public abstract class LiveTest : IDisposable
{
    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "matstudy-client-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose()
    {
        for (var round = 0; ; round++)
        {
            try { Directory.Delete(_root, recursive: true); break; }
            catch (IOException) when (round < 20) { Thread.Sleep(50); }
        }
        GC.SuppressFinalize(this);
    }

    /// <summary>A computer that was connected before, and its planner once it has answered.</summary>
    /// <param name="variable">Whose token.</param>
    internal async Task Run(Func<Study, Task> work, string variable = "MATSTUDY_TOKEN")
    {
        var paths = new AppPaths(Path.Combine(_root, Guid.NewGuid().ToString("N"))) { IsSeparate = true };
        Directory.CreateDirectory(paths.DataFolder);
        new TokenStore(paths).Save(Environment.GetEnvironmentVariable(variable)!);
        new JsonFile<AppSettings>(paths.SettingsFile).Update(settings => settings with { Server = Environment.GetEnvironmentVariable("MATSTUDY_SERVER")!, Host = Environment.GetEnvironmentVariable("MATSTUDY_HOST") == "cloud" ? StudyHost.Cloud : StudyHost.Own });
        using var app = new MatStudyApp(paths, "0.1.0");
        app.Study.Start();
        await TestPlace.Until(() => app.Study is { State: StudyState.Connected, Me: not null });
        try { await work(app.Study); }
        finally { await app.Study.StopAsync(); }
    }
}

/// <summary>Skipped as long as no real MatStudy is named.</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        var missing = new[] { "MATSTUDY_SERVER", "MATSTUDY_TOKEN", "MATSTUDY_OTHER_TOKEN", "MATSTUDY_STUDENT_TOKEN" }.Where(name => Environment.GetEnvironmentVariable(name) is not { Length: > 0 }).ToList();
        if (missing.Count > 0) Skip = $"no real MatStudy, missing: {string.Join(", ", missing)}";
    }
}

public sealed class ConnectionLiveTests : LiveTest
{
    [LiveFact]
    public Task What_one_computer_changes_the_other_one_hears() => Run(study => Run(async other =>
    {
        var heard = 0;
        study.ChangedElsewhere += () => Interlocked.Increment(ref heard);
        var before = study.Me!.Notifications;
        // The line for the changes opens a moment after the connection.
        for (var round = 0; round < 20 && heard == 0; round++)
        {
            await other.SaveNotificationsAsync(before with { Cards = round % 2 == 0 });
            await Task.Delay(300);
        }
        Assert.True(heard > 0);
        await other.SaveNotificationsAsync(before);
    }, "MATSTUDY_OTHER_TOKEN"));
}
