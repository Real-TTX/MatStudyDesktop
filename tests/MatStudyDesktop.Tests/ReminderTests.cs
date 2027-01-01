using System.Text.Json.Nodes;
using MatStudyDesktop.Core.Business;

namespace MatStudyDesktop.Tests;

/// <summary>What is said next to the clock, and when.</summary>
public sealed class ReminderTests : IDisposable
{
    private readonly TestPlace _place = new();
    private bool _isLocked;
    public void Dispose() => _place.Dispose();

    private async Task Run(Func<MatStudyApp, Reminders, Task> work, Action<FakeStudy>? before = null)
    {
        (Core.Infrastructure.CoreLanguage.IsGerman, Core.Infrastructure.CoreLanguage.Culture) = (true, new System.Globalization.CultureInfo("de-DE"));
        Words.Fixed = FakeStudy.Moment;
        before?.Invoke(_place.Server);
        using var app = await _place.ConnectAsync();
        await work(app, New(app));
        await app.Study.StopAsync();
    }

    private Reminders New(MatStudyApp app) => new(app, () => !_isLocked);

    private void At(int hour, int minute, int day = 14)
    {
        var moment = new DateTime(2027, 1, day, hour, minute, 0);
        _place.Time.Now = new DateTimeOffset(moment, TimeZoneInfo.Local.GetUtcOffset(moment));
    }

    private static async Task<IEnumerable<string>> Titles(Reminders reminders) => (await reminders.LookAsync()).Select(note => note.Title);

    private static JsonObject Event(long id, string title, string start, string? time, int? reminder) => new()
    {
        ["id"] = id, ["title"] = title, ["start"] = start, ["startTime"] = time, ["end"] = start, ["endTime"] = null, ["location"] = "Aula", ["notes"] = null, ["rule"] = null, ["ruleText"] = null, ["reminder"] = reminder,
        ["subject"] = null, ["shared"] = null, ["canEdit"] = true
    };

    private static Action<FakeStudy> Only(params JsonObject[] events) => server =>
    {
        server.Rows("homework").Clear();
        server.Rows("events").Clear();
        server.Rows("events").AddRange(events);
    };

    [Fact]
    public Task An_event_is_told_once_at_its_time_and_not_when_it_is_long_over() => Run(async (app, reminders) =>
    {
        At(9, 20);
        Assert.Empty(await reminders.LookAsync());
        At(9, 31);
        Assert.Equal([new Note("Probe", "Heute, 10:30 · Aula", NotePlace.Calendar)], await reminders.LookAsync());
        Assert.Empty(await reminders.LookAsync());
        // An event of the whole day begins at nine.
        At(8, 55, day: 16);
        Assert.Empty(await reminders.LookAsync());
        At(9, 0, day: 16);
        Assert.Equal(["Sportfest"], await Titles(reminders));
        At(9, 45, day: 18);
        Assert.Empty(await reminders.LookAsync());
        app.Settings.Update(settings => settings with { TellsReminders = false });
        At(10, 0, day: 20);
        Assert.Empty(await reminders.LookAsync());
    }, Only(Event(201, "Probe", "2027-01-14", "10:30", 60), Event(202, "Sportfest", "2027-01-17", null, 1440), Event(203, "Zu spät", "2027-01-18", "09:10", 0), Event(204, "Ausgeschaltet", "2027-01-20", "10:00", 0), Event(205, "Ohne Erinnerung", "2027-01-14", "09:31", null)));

    [Fact]
    public Task What_a_sleeping_computer_has_missed_is_told_as_long_as_it_is_ahead() => Run(async (_, reminders) =>
    {
        At(16, 30);
        Assert.Equal([new Note("Sportfest", "Morgen · Aula", NotePlace.Calendar), new Note("Ausflug", "Morgen, 10:00 · Aula", NotePlace.Calendar)], await reminders.LookAsync());
        Assert.Empty(await reminders.LookAsync());
    }, Only(Event(201, "Ausflug", "2027-01-15", "10:00", 1440), Event(202, "Sportfest", "2027-01-15", null, 1440), Event(203, "Vorbei", "2027-01-14", "15:00", 60)));

    [Fact]
    public Task After_a_night_without_the_server_a_reminder_names_the_day_of_today() => Run(async (_, reminders) =>
    {
        At(22, 0);
        Assert.Empty(await reminders.LookAsync());
        _place.Server.IsAway = true;
        At(7, 35, day: 15);
        Assert.Equal([new Note("Ausflug", "Heute, 08:00 · Aula", NotePlace.Calendar)], await reminders.LookAsync());
    }, Only(Event(201, "Ausflug", "2027-01-15", "08:00", 30)));

    [Fact]
    public Task The_next_start_remembers_what_was_told_and_reminds_without_a_server() => Run(async (app, reminders) =>
    {
        At(10, 0);
        Assert.Equal(["Probe"], await Titles(reminders));
        _place.Server.IsAway = true;
        await app.Study.StopAsync();
        using var next = _place.Start();
        next.Study.Start();
        reminders = New(next);
        Assert.Empty(await reminders.LookAsync());
        At(10, 31);
        Assert.Equal(["Chor"], await Titles(reminders));
        // The server is asked again after a minute, not after ten.
        _place.Server.Rows("events").Add(Event(203, "Neu", "2027-01-14", "11:00", 30));
        _place.Server.IsAway = false;
        At(10, 32);
        Assert.Equal(["Neu"], await Titles(reminders));
        await next.Study.StopAsync();
        await next.DisconnectAsync(default);
        Assert.Empty(next.Settings.Read().Told);
    }, Only(Event(201, "Probe", "2027-01-14", "10:10", 15), Event(202, "Chor", "2027-01-14", "11:00", 30)));

    [Fact]
    public Task What_is_changed_here_counts_at_once() => Run(async (app, reminders) =>
    {
        app.Study.ChangedHere += reminders.Forget;
        At(11, 55);
        Assert.Empty(await reminders.LookAsync());
        await app.Study.CheckHomeworkAsync(_place.Server.Rows("homework")[0].Id("id")!.Value, true);
        At(12, 1);
        Assert.Empty(await reminders.LookAsync());
    }, OneHomework);

    [Fact]
    public Task Nothing_is_said_while_the_screen_is_locked_and_nothing_is_lost() => Run(async (app, reminders) =>
    {
        _isLocked = true;
        At(17, 5);
        Assert.Empty(await reminders.LookAsync());
        Assert.Null(app.Settings.Read().LastEvening);
        _isLocked = false;
        At(17, 20);
        Assert.Equal(["Ausflug", "Für morgen"], await Titles(reminders));
    }, server =>
    {
        Only(Event(201, "Ausflug", "2027-01-14", "18:00", 60))(server);
        server.Rows("homework").Add(Homework(900, "Lesen", "2027-01-15"));
    });

    [Fact]
    public Task Who_has_switched_reminders_off_in_MatStudy_gets_none_here() => Run(async (_, reminders) =>
    {
        At(9, 31);
        Assert.Empty(await reminders.LookAsync());
    }, server =>
    {
        Only(Event(201, "Probe", "2027-01-14", "10:30", 60))(server);
        server.Me["notifications"]!["reminders"] = false;
    });

    [Fact]
    public Task Own_open_homework_is_told_two_hours_before() => Run(async (_, reminders) =>
    {
        At(12, 1);
        var note = Assert.Single(await reminders.LookAsync());
        Assert.Equal((NotePlace.Homework, true), (note.Place, note.Text.StartsWith("Fällig: Heute, 14:00", StringComparison.Ordinal)));
    }, OneHomework);

    /// <summary>One of the person and one of somebody else, both due today at two.</summary>
    private static void OneHomework(FakeStudy server)
    {
        server.Rows("events").Clear();
        var (own, other) = (server.Rows("homework").First(row => row["shared"] is null), server.Rows("homework").First(row => row["shared"] is JsonObject shared && !shared.Flag("isMe")));
        server.Tables["homework"] = [own, other];
        foreach (var row in new[] { own, other }) (row["due"], row["dueTime"], row["done"]) = ("2027-01-14", "14:00", false);
    }

    private static JsonObject Homework(long id, string text, string due) => new()
    {
        ["id"] = id, ["subject"] = null, ["text"] = text, ["notes"] = null, ["given"] = "2027-01-14", ["due"] = due, ["dueTime"] = null, ["forLesson"] = false, ["done"] = false, ["doneAt"] = null, ["photos"] = new JsonArray(),
        ["shared"] = null, ["canEdit"] = true
    };

    [Fact]
    public Task The_evening_says_once_what_is_open_for_tomorrow() => Run(async (app, reminders) =>
    {
        app.Settings.Update(settings => settings with { TellsReminders = false });
        At(16, 59);
        Assert.Empty(await reminders.LookAsync());
        At(17, 1);
        // Without a network nothing is said, and it is asked again.
        _place.Server.IsAway = true;
        Assert.Empty(await reminders.LookAsync());
        _place.Server.IsAway = false;
        At(17, 2);
        var note = Assert.Single(await reminders.LookAsync());
        Assert.Equal(("Für morgen", NotePlace.Today), (note.Title, note.Place));
        var lines = note.Text.Split('\n');
        Assert.StartsWith("Deutsch: ", lines[0]);
        Assert.Equal([$"Anmelden: Referat ({new DateOnly(2027, 1, 17):ddd, d. MMM})", "In 4 Tagen: Vokabeltest Unit 4"], lines[^3..^1]);
        Assert.EndsWith("Karten sind fällig", lines[^1]);
        Assert.Empty(await reminders.LookAsync());
        Assert.Empty(await New(app).LookAsync());
        // The computer was off in the evening.
        At(20, 0, day: 15);
        Assert.Empty(await reminders.LookAsync());
        app.Settings.Update(settings => settings with { TellsEvening = false });
        At(17, 30, day: 16);
        Assert.Empty(await reminders.LookAsync());
    }, server =>
    {
        server.Me["notifications"]!["cards"] = true;
        foreach (var exam in server.Rows("exams")) (exam["reminderDays"], exam["registerBy"], exam["withdrawBy"]) = (null, null, null);
        server.Rows("exams").First(row => row.Text("title")!.StartsWith("Vokabeltest", StringComparison.Ordinal))["reminderDays"] = 4;
        var talk = server.Rows("exams").First(row => row.Text("title")!.StartsWith("Referat", StringComparison.Ordinal));
        (talk["title"], talk["registerBy"], talk["registered"]) = ("Referat", "2027-01-17", false);
    });

    [Fact]
    public Task A_full_evening_has_room_for_the_last_day_and_says_what_is_left_out() => Run(async (_, reminders) =>
    {
        At(17, 1);
        var lines = Assert.Single(await reminders.LookAsync()).Text.Split('\n');
        Assert.Equal(6, lines.Length);
        Assert.All(lines, line => Assert.InRange(line.Length, 1, 40));
        Assert.Equal("und 4 weitere", lines[3]);
        Assert.StartsWith("Anmelden: Ein Referat", lines[4]);
        Assert.EndsWith("fällig", lines[5]);
    }, server =>
    {
        Only()(server);
        for (var number = 1; number <= 7; number++) server.Rows("homework").Add(Homework(900 + number, $"Seite {number} lesen und alle Aufgaben darunter in das Heft schreiben", "2027-01-15"));
        server.Me["notifications"]!["cards"] = true;
        foreach (var exam in server.Rows("exams")) (exam["reminderDays"], exam["registerBy"], exam["withdrawBy"], exam["date"]) = (null, null, null, "2027-02-10");
        var talk = server.Rows("exams")[0];
        (talk["title"], talk["registerBy"], talk["registered"]) = ("Ein Referat mit einem sehr langen Titel über die Dürre", "2027-01-17", false);
    });

    [Fact]
    public Task An_error_in_the_evening_keeps_no_reminder_back_and_is_asked_again_after_a_minute() => Run(async (_, reminders) =>
    {
        var asked = 0;
        _place.Server.On("GET", "home", _ =>
        {
            asked++;
            return FakeStudy.Problem(System.Net.HttpStatusCode.InternalServerError, "error", "Kaputt.");
        });
        At(17, 1);
        Assert.Equal(["Ausflug"], await Titles(reminders));
        Assert.Empty(await reminders.LookAsync());
        Assert.Equal(1, asked);
        At(17, 2);
        Assert.Empty(await reminders.LookAsync());
        Assert.Equal(2, asked);
    }, Only(Event(201, "Ausflug", "2027-01-14", "18:00", 60)));

    [Fact]
    public Task Nothing_is_said_in_the_evening_when_there_is_nothing() => Run(async (app, reminders) =>
    {
        At(17, 5);
        Assert.Empty(await reminders.LookAsync());
        Assert.Equal(FakeStudy.Today, app.Settings.Read().LastEvening);
    }, server => server.Empty());
}
