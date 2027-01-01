using System.Text.Json.Nodes;
using MatStudyDesktop.Core.Business;

namespace MatStudyDesktop.Tests;

/// <summary>What is said next to the clock, and when.</summary>
public sealed class ReminderTests : IDisposable
{
    private readonly TestPlace _place = new();
    public void Dispose() => _place.Dispose();

    private async Task Run(Func<MatStudyApp, Reminders, Task> work, Action<FakeStudy>? before = null)
    {
        Core.Infrastructure.CoreLanguage.Culture = new System.Globalization.CultureInfo("de-DE");
        DayTests.Others(_place.Server);
        before?.Invoke(_place.Server);
        using var app = await _place.ConnectAsync();
        await work(app, new Reminders(app));
        await app.Study.StopAsync();
    }

    private void At(int hour, int minute, int day = 14)
    {
        var moment = new DateTime(2027, 1, day, hour, minute, 0);
        _place.Time.Now = new DateTimeOffset(moment, TimeZoneInfo.Local.GetUtcOffset(moment));
    }

    private static JsonObject Event(long id, string title, string start, string? time, int? reminder) => new()
    {
        ["id"] = id, ["title"] = title, ["start"] = start, ["startTime"] = time, ["end"] = start, ["endTime"] = null, ["location"] = "Aula", ["notes"] = null, ["rule"] = null, ["ruleText"] = null, ["reminder"] = reminder,
        ["subject"] = null, ["shared"] = null, ["canEdit"] = true
    };

    [Fact]
    public Task An_event_is_told_once_at_its_time_and_not_when_it_is_long_over() => Run(async (app, reminders) =>
    {
        At(9, 20);
        Assert.Empty(await reminders.LookAsync(default));
        At(9, 31);
        Assert.Equal([new Note("Probe", "Heute, 10:30 · Aula", NotePlace.Calendar)], await reminders.LookAsync(default));
        Assert.Empty(await reminders.LookAsync(default));
        // An event of the whole day begins at nine: a day before is today at nine, more than half an hour ago.
        At(9, 25, day: 16);
        reminders.Forget();
        Assert.Equal(["Sportfest"], (await reminders.LookAsync(default)).Select(note => note.Title));
        At(9, 45, day: 18);
        reminders.Forget();
        Assert.Empty(await reminders.LookAsync(default));
        app.Settings.Update(settings => settings with { TellsReminders = false });
        At(10, 0, day: 20);
        Assert.Empty(await reminders.LookAsync(default));
    }, server =>
    {
        server.Rows("events").Clear();
        server.Rows("homework").Clear();
        server.Rows("events").AddRange([Event(201, "Probe", "2027-01-14", "10:30", 60), Event(202, "Sportfest", "2027-01-17", null, 1440), Event(203, "Zu spät", "2027-01-18", "09:10", 0), Event(204, "Ausgeschaltet", "2027-01-20", "10:00", 0), Event(205, "Ohne Erinnerung", "2027-01-14", "09:31", null)]);
    });

    [Fact]
    public Task Own_open_homework_is_told_two_hours_before() => Run(async (_, reminders) =>
    {
        At(12, 1);
        var note = Assert.Single(await reminders.LookAsync(default));
        Assert.Equal((NotePlace.Homework, true), (note.Place, note.Text.StartsWith("Fällig: Heute, 14:00", StringComparison.Ordinal)));
    }, server =>
    {
        server.Rows("events").Clear();
        var (own, other) = (server.Rows("homework").First(row => row["shared"] is null), server.Rows("homework").First(row => row["shared"] is JsonObject shared && !shared.Flag("isMe")));
        server.Rows("homework").RemoveAll(row => row != own && row != other);
        foreach (var row in new[] { own, other }) (row["due"], row["dueTime"], row["done"]) = ("2027-01-14", "14:00", false);
    });

    [Fact]
    public Task The_evening_says_once_what_is_open_for_tomorrow() => Run(async (app, reminders) =>
    {
        app.Settings.Update(settings => settings with { TellsReminders = false });
        At(16, 59);
        Assert.Empty(await reminders.LookAsync(default));
        At(17, 1);
        // Without a network nothing is said, and it is asked again.
        _place.Server.IsAway = true;
        Assert.Empty(await reminders.LookAsync(default));
        _place.Server.IsAway = false;
        var note = Assert.Single(await reminders.LookAsync(default));
        Assert.Equal(("Für morgen", NotePlace.Today), (note.Title, note.Place));
        var lines = note.Text.Split('\n');
        Assert.StartsWith("Deutsch: ", lines[0]);
        Assert.Equal(["In 4 Tagen: Vokabeltest Unit 4", "Anmelden: Referat (Sonntag, 17. Januar 2027)"], lines[1..3]);
        Assert.EndsWith("Karten sind fällig", lines[^1]);
        Assert.Empty(await reminders.LookAsync(default));
        Assert.Empty(await new Reminders(app).LookAsync(default));
        // The computer was off in the evening.
        At(20, 0, day: 15);
        Assert.Empty(await reminders.LookAsync(default));
        app.Settings.Update(settings => settings with { TellsEvening = false });
        At(17, 30, day: 16);
        Assert.Empty(await reminders.LookAsync(default));
    }, server =>
    {
        server.Me["notifications"]!["cards"] = true;
        foreach (var exam in server.Rows("exams")) (exam["reminderDays"], exam["registerBy"], exam["withdrawBy"]) = (null, null, null);
        server.Rows("exams").First(row => row.Text("title")!.StartsWith("Vokabeltest", StringComparison.Ordinal))["reminderDays"] = 4;
        var talk = server.Rows("exams").First(row => row.Text("title")!.StartsWith("Referat", StringComparison.Ordinal));
        (talk["title"], talk["registerBy"], talk["registered"]) = ("Referat", "2027-01-17", false);
    });

    [Fact]
    public Task Nothing_is_said_in_the_evening_when_there_is_nothing() => Run(async (app, reminders) =>
    {
        At(17, 5);
        Assert.Empty(await reminders.LookAsync(default));
        Assert.Equal(FakeStudy.Today, app.Settings.Read().LastEvening);
    }, server => server.Empty());
}
