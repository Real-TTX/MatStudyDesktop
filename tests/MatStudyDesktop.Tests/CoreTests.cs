using System.Text.Json;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly TestPlace _place = new();
    public void Dispose() => _place.Dispose();

    [Fact]
    public async Task Connecting_shows_the_code_and_the_next_start_knows_the_person_without_a_server()
    {
        DeviceStart? shown = null;
        using (var app = _place.Start())
        {
            Assert.False(app.IsConnected);
            var connecting = app.ConnectAsync(" study.example.com/ ", StudyHost.Own, start => shown = start, default);
            await TestPlace.Until(() => _place.Server.Asked.Any(item => item.Path == "device/poll"));
            Assert.Equal("KRTM-4821", shown!.UserCode);
            Assert.False(connecting.IsCompleted);
            _place.Server.Confirm();
            await connecting;
            Assert.Equal((FakeStudy.Address, "Anna"), (app.Settings.Read().Server, app.Settings.Read().AccountName));
            await TestPlace.Until(() => app.Study.Term?.Name == "1. Halbjahr 9b");
            await app.Study.StopAsync();
        }
        _place.Server.IsAway = true;
        using var again = _place.Start();
        again.Study.Start();
        Assert.True(again.IsConnected);
        Assert.Equal("1. Halbjahr 9b", again.Study.Term?.Name);
        await TestPlace.Until(() => again.Study.State == StudyState.Away);
        Assert.NotNull(again.Study.LastAnswer);
        await Assert.ThrowsAsync<HttpRequestException>(() => again.Study.DeleteGradeAsync(3));
        await again.Study.StopAsync();
    }

    [Fact]
    public async Task In_MatCloud_MatStudy_is_the_same_and_the_sign_in_is_the_one_of_MatCloud()
    {
        using var app = _place.Start();
        _place.Server.KnowsMatStudy = false;
        var unknown = await Assert.ThrowsAsync<StudyException>(() => app.ConnectAsync("matcloud.info", StudyHost.Cloud, _ => { }, default));
        Assert.Contains("MatCloud", unknown.Message);
        _place.Server.KnowsMatStudy = true;
        _place.Server.IsDenied = true;
        await Assert.ThrowsAsync<StudyException>(() => app.ConnectAsync("matcloud.info", StudyHost.Cloud, _ => { }, default));
        _place.Server.IsDenied = false;
        Assert.False(app.IsConnected);

        _place.Server.Confirm();
        DeviceStart? shown = null;
        await app.ConnectAsync("matcloud.info", StudyHost.Cloud, start => shown = start, default);
        Assert.Equal("KRTM-4821", shown!.UserCode);
        Assert.Equal((StudyClient.CloudAddress, StudyHost.Cloud, "Anna"), (app.Settings.Read().Server, app.Settings.Read().Host, app.Settings.Read().AccountName));
        await TestPlace.Until(() => app.Study.Term?.Name == "1. Halbjahr 9b");
        await app.DisconnectAsync(default);
        Assert.Contains(_place.Server.Asked, item => item.Path == "devices/logout");
        Assert.DoesNotContain(_place.Server.Asked, item => item.Path.StartsWith("device/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Disconnecting_leaves_nothing_here_and_a_key_that_was_withdrawn_is_noticed()
    {
        using var app = await _place.ConnectAsync();
        _place.Server.IsSignedOut = true;
        await Assert.ThrowsAsync<StudyException>(() => app.Study.RefreshAsync());
        Assert.Equal(StudyState.SignedOut, app.Study.State);
        await app.DisconnectAsync(default);
        Assert.False(app.IsConnected);
        Assert.Equal(StudyState.NotConnected, app.Study.State);
        Assert.Empty(app.Settings.Read().Server);
        Assert.False(Directory.Exists(Path.Combine(app.Paths.DataFolder, "kept")) && Directory.EnumerateFiles(Path.Combine(app.Paths.DataFolder, "kept")).Any());
    }

    [Fact]
    public async Task A_sign_in_goes_on_when_the_server_is_away_for_a_moment()
    {
        using var app = _place.Start();
        int Polls() => _place.Server.Asked.Count(item => item.Path == "device/poll");
        var connecting = app.ConnectAsync("study.example.com", StudyHost.Own, _ => { }, default);
        await TestPlace.Until(() => Polls() > 0);
        _place.Server.IsAway = true;
        var before = Polls();
        await TestPlace.Until(() => Polls() > before);
        _place.Server.IsAway = false;
        _place.Server.Confirm();
        await connecting;
        Assert.True(app.IsConnected);
        await app.Study.StopAsync();
    }

    [Fact]
    public async Task A_kept_answer_that_another_program_holds_does_not_stop_the_disconnecting()
    {
        using var app = await _place.ConnectAsync();
        await app.Study.StopAsync();
        using (File.Open(Directory.GetFiles(Path.Combine(app.Paths.DataFolder, "kept"))[0], FileMode.Open, FileAccess.Read, FileShare.None)) await app.DisconnectAsync(default);
        Assert.Equal((StudyState.NotConnected, ""), (app.Study.State, app.Settings.Read().Server));
    }

    [Fact]
    public async Task Somebody_reading_the_settings_does_not_keep_them_from_being_written()
    {
        using var app = _place.Start();
        app.Settings.Update(settings => settings with { Theme = "dark" });
        var reader = new FileStream(app.Paths.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.Read);
        var closing = Task.Run(async () => { await Task.Delay(120); reader.Dispose(); });
        app.Settings.Update(settings => settings with { Theme = "light" });
        await closing;
        Assert.Contains("light", File.ReadAllText(app.Paths.SettingsFile));
    }

    [Fact]
    public void Settings_that_another_program_holds_end_nothing_and_are_not_replaced()
    {
        // Only there can a program keep others from a file.
        if (!OperatingSystem.IsWindows()) return;
        using var app = _place.Start();
        var file = app.Paths.SettingsFile;
        app.Settings.Update(settings => settings with { Theme = "dark" });
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal("de", app.Settings.Update(settings => settings with { Language = "de" }).Language);
            var next = new JsonFile<AppSettings>(file);
            Assert.Equal("", next.Read().Theme);
            next.Update(settings => settings with { Language = "en" });
        }
        Assert.Equal("dark", new JsonFile<AppSettings>(file).Read().Theme);
        app.Settings.Update(settings => settings with { IsMenuFolded = true });
        Assert.Equal(("dark", "de", true), new JsonFile<AppSettings>(file).Read() is var all ? (all.Theme, all.Language, all.IsMenuFolded) : default);
    }

    /// <summary>Every system can be asked; what it says depends on who sits there.</summary>
    [Fact]
    public void Whether_the_screen_is_locked_can_be_asked() => Assert.Null(Record.Exception(() => Core.Platform.Session.IsLocked));

    [Fact]
    public async Task What_somebody_else_changes_is_heard_and_an_answer_is_shown_only_when_it_is_new()
    {
        using var app = await _place.ConnectAsync();
        var question = new Question<Me>("me");
        List<string> shown = [];
        await app.Study.ShowAsync(question, me => shown.Add(me.Person.Name), default);
        Assert.Equal(["Anna"], shown);
        var heard = 0;
        app.Study.ChangedElsewhere += () => Interlocked.Increment(ref heard);
        await TestPlace.Until(() => _place.Server.Asked.Any(item => item.Path == "live"));
        await TestPlace.Until(() =>
        {
            _place.Server.Tell();
            return heard > 0;
        });
        await app.Study.StopAsync();
        _place.Server.Me["person"]!["name"] = "Anna B.";
        await app.Study.ShowAsync(question, me => shown.Add(me.Person.Name), default);
        // The kept one at once, then the new one.
        Assert.Equal(["Anna", "Anna", "Anna B."], shown);
    }

    [Fact]
    public void A_word_of_a_newer_server_is_no_error()
    {
        Assert.Equal(ExamKind.Other, JsonSerializer.Deserialize<ExamKind>("\"portfolio\"", StudyClient.Json));
        Assert.Equal(Role.Reader, JsonSerializer.Deserialize<Role>("\"owner\"", StudyClient.Json));
        Assert.Equal(SlotState.MovedAway, JsonSerializer.Deserialize<SlotState>("\"movedaway\"", StudyClient.Json));
        Assert.Equal("\"alreadysafe\"", JsonSerializer.Serialize(NeedKind.AlreadySafe, StudyClient.Json));
    }

    [Theory]
    [InlineData("FREQ=DAILY"), InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,TH"), InlineData("FREQ=MONTHLY;X-BYWEEKDAY=1;UNTIL=20271231"), InlineData("FREQ=YEARLY")]
    public void A_rule_is_written_as_it_was_read(string text) => Assert.Equal(text, Rule.Parse(text)!.Text);

    [Theory]
    [InlineData(null), InlineData(""), InlineData("FREQ=HOURLY"), InlineData("FREQ=DAILY;COUNT=3"), InlineData("nonsense")]
    public void What_the_form_cannot_show_is_no_rule(string? text) => Assert.Null(Rule.Parse(text));

    [Theory]
    [InlineData("study.example.com", "https://study.example.com"), InlineData(" http://nas:7140/ ", "http://nas:7140"), InlineData("https://example.com/study/", "https://example.com/study")]
    public void An_address_is_completed(string typed, string address) => Assert.Equal(address, StudyClient.Normalize(typed));

    [Theory]
    [InlineData(""), InlineData("ftp://example.com"), InlineData("https://")]
    public void What_is_no_address_is_said(string typed) => Assert.Throws<ArgumentException>(() => StudyClient.Normalize(typed));

    [Theory]
    [InlineData("https://study.example.com/Join/0d1c8f0e-7f1b-4a5c-9a57-2f8a6b1c3d4e", true), InlineData("0d1c8f0e-7f1b-4a5c-9a57-2f8a6b1c3d4e", true), InlineData("https://study.example.com/Join", false)]
    public void The_key_is_found_in_the_link(string link, bool isOne) => Assert.Equal(isOne, Study.KeyOf(link) is not null);
}
