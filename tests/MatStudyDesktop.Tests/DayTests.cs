using Avalonia.Controls;
using Avalonia.VisualTree;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Pages;

namespace MatStudyDesktop.Tests;

/// <summary>The start page, the calendar, events and the notifications of the settings.</summary>
public sealed class DayTests : WindowTest
{
    /// <summary>What other areas answer and these pages ask for.</summary>
    internal static void Others(FakeStudy server)
    {
        server.On("GET", "subjects", _ => FakeStudy.Json(server.Rows("subjects").Where(row => row.Id("term") == server.TermId)));
        server.On("GET", "periods", _ => FakeStudy.Json(server.Rows("periods")));
        server.On("GET", "homework", call => FakeStudy.Json(server.Rows("homework").Where(row => row.Day("due") >= call.Day("from") && row.Day("due") <= call.Day("to"))));
        server.On("GET", "exams", call => FakeStudy.Json(server.Rows("exams").Where(row => row.Day("date") >= call.Day("from") && row.Day("date") <= call.Day("to"))));
        server.On("POST", "homework/*/check", call =>
        {
            var row = server.Find("homework", call.Id(1))!;
            row["done"] = call.Json.Flag("done");
            return FakeStudy.Json(row.DeepClone());
        });
    }

    /// <summary>The answer to a question of the window.</summary>
    internal static async Task AnswerAsync(Window window, string name)
    {
        await Until(() => window.OwnedWindows.Count > 0, () => "no question");
        await PressAsync(window.OwnedWindows[0], name);
        await Until(() => window.OwnedWindows.Count == 0);
    }

    internal static TextBox Box(Window window, string name) => window.GetVisualDescendants().OfType<TextBox>().First(box => box.IsEffectivelyVisible && Name(box) == name);
    /// <summary>A control by its name, as soon as it is there.</summary>
    internal static async Task<T> FindAsync<T>(Window window, string name) where T : Control
    {
        T? found = null;
        await Until(() => (found = window.GetVisualDescendants().OfType<T>().FirstOrDefault(item => item.IsEffectivelyVisible && Name(item) == name)) is not null, () => $"no {typeof(T).Name} “{name}”");
        return found!;
    }


    private static void Narrow(Window window) => (window.Width, window.Height) = (860, 560);

    // ---------------------------------------------------------------------------------------- today

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Today_shows_the_lesson_that_runs_the_next_one_and_what_is_due(string language) => Run(language, async (_, _, window) =>
    {
        await Says(window, language == "de" ? "Jetzt" : "Now", language == "de" ? "Danach" : "Then");
        await Shot(window, "10-today");
        Assert.Single(window.GetVisualDescendants().OfType<LessonTile>(), tile => Name(tile)!.StartsWith(language == "de" ? "Jetzt" : "Now", StringComparison.Ordinal));
        Narrow(window);
        await Shot(window, "10-today-narrow");
    }, before: Others);

    [Fact]
    public Task Homework_is_checked_off_and_put_back() => Run("de", async (place, _, window) =>
    {
        var text = place.Server.Rows("homework").First(row => row.Day("due") == FakeStudy.Today && !row.Flag("done") && row.Flag("canEdit")).Text("text")!;
        await PressAsync(window, $"„{text}“ abhaken");
        await PressAsync(window, $"„{text}“ wieder öffnen");
        await Until(() => window.GetVisualDescendants().OfType<CheckRound>().Any(round => Name(round) == $"„{text}“ abhaken"));
        Assert.Equal(["{\"done\":true}", "{\"done\":false}"], place.Server.Asked.Where(item => item.Path.EndsWith("/check", StringComparison.Ordinal)).Select(item => item.Body));
    }, before: Others);

    [Fact]
    public Task The_lesson_goes_along_with_the_clock_and_after_the_last_one_the_next_day_comes() => Run("de", async (place, _, window) =>
    {
        string Tile() => window.GetVisualDescendants().OfType<LessonTile>().Select(Name).FirstOrDefault() ?? "";
        await Until(() => Tile().StartsWith("Jetzt", StringComparison.Ordinal));
        var page = Assert.IsType<TodayPage>(window.Current);
        var before = Tile();
        Words.Fixed = FakeStudy.Moment.AddMinutes(5);
        page.Tick();
        Assert.NotEqual(before, Tile());
        var asked = place.Server.Asked.Count(item => item.Path == "home");
        Words.Fixed = FakeStudy.Today.ToDateTime(new TimeOnly(20, 0));
        page.Tick();
        await Until(() => Tile().StartsWith("Morgen", StringComparison.Ordinal), Tile);
        Assert.True(place.Server.Asked.Count(item => item.Path == "home") > asked);
        await Shot(window, "11-today-evening");
        Words.Fixed = new DateTime(2027, 1, 16, 11, 0, 0);
        page.Tick();
        await Until(() => Tile().StartsWith("Mo, 18. Januar", StringComparison.Ordinal), Tile);
        await Shot(window, "12-today-weekend");
    }, before: Others);

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Today_of_a_student(string language) => Run(language, async (_, _, window) =>
    {
        await Says(window, language == "de" ? "Demnächst" : "Coming up", language == "de" ? "Aufgaben · Heute" : "Assignments · Today");
        await Shot(window, "13-today-student");
    }, isStudent: true, before: Others);

    [Fact]
    public Task Without_lessons_the_start_says_what_to_do_first() => Run("de", async (place, app, window) =>
    {
        await Says(window, "Dein Stundenplan ist noch leer");
        await Shot(window, "14-today-empty");
        place.Server.Rows("periods").Clear();
        window.Go(Place.Today);
        await PressAsync(window, "Stundenzeiten eintragen");
        Assert.IsType<PeriodsPage>(window.Current);
    }, before: server => { Others(server); server.Empty(); server.Rows("periods").Add(new() { ["id"] = 1, ["number"] = 1, ["start"] = "08:00", ["end"] = "08:45" }); });

    [Fact]
    public Task A_day_off_the_days_off_that_are_missing_and_the_next_term() => Run("de", async (place, _, window) =>
    {
        await Says(window, "2. Halbjahr 9b");
        await Shot(window, "15-today-hints");
        await PressAsync(window, "Übernehmen");
        await Says(window, "„2. Halbjahr 9b“ ist angelegt.");
        place.Server.Rows("free").Add(new() { ["id"] = 77, ["name"] = "Pädagogischer Tag", ["start"] = "2027-01-14", ["end"] = "2027-01-14" });
        window.Go(Place.Today);
        await Says(window, "Heute ist frei");
        await Shot(window, "16-today-free");
    }, before: server =>
    {
        Others(server);
        server.Rows("free").Clear();
        var term = server.Rows("terms").MaxBy(row => row.Day("end"))!;
        foreach (var one in server.Rows("terms").Append(server.Me["terms"]!.AsArray().First(item => item!.AsObject().Id("id") == term.Id("id"))!.AsObject())) if (one.Id("id") == term.Id("id")) one["end"] = "2027-01-29";
        server.On("POST", "terms/next", _ =>
        {
            var next = term.DeepClone().AsObject();
            (next["id"], next["name"], next["start"], next["end"], next["running"]) = (server.New(), "2. Halbjahr 9b", "2027-01-30", "2027-07-20", false);
            server.Rows("terms").Add(next);
            return FakeStudy.Json(next.DeepClone());
        });
    });

    [Fact]
    public Task What_is_new_is_written_down_from_the_start() => Run("de", async (_, _, window) =>
    {
        await Says(window, "Danach");
        List<MenuItem> ways = [.. Assert.IsType<TodayPage>(window.Current).Ways().Cast<MenuItem>()];
        Assert.Equal(["Neue Hausaufgabe", "Hausaufgaben vom ganzen Tag", "Neue Arbeit", "Neuer Termin"], ways.Select(way => way.Header));
        ways[3].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.IsType<EventPage>(window.Current);
        window.Go(Place.Today);
        window.Current!.New();
        Assert.IsType<HomeworkForm>(window.Current);
    }, before: server => { Others(server); server.Cannot("grades"); });

    // ---------------------------------------------------------------------------------------- the calendar

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task The_calendar_shows_a_month_and_the_chosen_day(string language) => Run(language, async (place, _, window) =>
    {
        window.Go(Place.Calendar);
        await Until(() => Texts(window).Any(text => text?.Contains("Quadratische Funktionen", StringComparison.Ordinal) == true));
        await Shot(window, "20-calendar");
        var page = Assert.IsType<CalendarPage>(window.Current);
        page.Turn(new DateOnly(2027, 2, 8));
        await Until(() => Texts(window).Any(text => text == "Klassenfahrt"));
        await Shot(window, "21-calendar-february");
        page.Turn(new DateOnly(2027, 1, 21));
        await Until(() => page.Grid is not null && Texts(window).Any(text => text?.Contains("Quadratische Funktionen", StringComparison.Ordinal) == true));
        Narrow(window);
        await Shot(window, "22-calendar-narrow");
    }, before: Others);

    [Fact]
    public Task The_calendar_shows_only_what_is_chosen_and_every_entry_opens_its_page() => Run("de", async (place, _, window) =>
    {
        window.Go(Place.Calendar);
        async Task OpensAsync<T>(DateOnly day, string entry)
        {
            window.Go(Place.Calendar);
            var page = Assert.IsType<CalendarPage>(window.Current);
            page.Turn(day);
            List<string?> names = [];
            await Until(() => (names = [.. window.GetVisualDescendants().OfType<Button>().Select(Name)]).Any(name => name?.Contains(entry, StringComparison.Ordinal) == true), () => string.Join(" | ", names));
            await PressAsync(window, names.First(name => name?.Contains(entry, StringComparison.Ordinal) == true)!);
            Assert.IsType<T>(window.Current);
        }
        await OpensAsync<ExamPage>(new(2027, 1, 21), "Quadratische Funktionen");
        await OpensAsync<HomeworkView>(new(2027, 1, 15), "Deutsch: ");
        await OpensAsync<EventPage>(new(2027, 1, 25), "Elternabend");
        await OpensAsync<FreeDaysPage>(new(2027, 2, 16), "ferien");
        window.Go(Place.Calendar);
        (await FindAsync<Choice<Core.Business.CalendarShow>>(window, "Was?")).Choose(Core.Business.CalendarShow.Exams);
        Assert.IsType<CalendarPage>(window.Current).Turn(new(2027, 1, 21));
        await Until(() => place.Server.Asked.Any(item => item.Path.StartsWith("calendar", StringComparison.Ordinal)) && Texts(window).Any(text => text?.Contains("Quadratische Funktionen", StringComparison.Ordinal) == true) && Texts(window).All(text => text?.Contains("Elternabend", StringComparison.Ordinal) != true));
        window.Go(Place.Calendar);
        Assert.Equal(Core.Business.CalendarShow.Exams, (await FindAsync<Choice<Core.Business.CalendarShow>>(window, "Was?")).Chosen);
    }, before: Others);

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task The_address_of_the_calendar_is_made_renewed_and_ended(string language) => Run(language, async (place, _, window) =>
    {
        window.Go(Place.Calendar);
        await PressAsync(window, language == "de" ? "Kalender-Abo" : "Subscription");
        await PressAsync(window, language == "de" ? "Adresse erstellen" : "Create address");
        await Until(() => Boxes(window).Any(box => box.Text?.EndsWith(".ics", StringComparison.Ordinal) == true));
        await Shot(window, "29-feed");
        var first = Boxes(window).First(box => box.Text?.EndsWith(".ics", StringComparison.Ordinal) == true).Text;
        (await FindAsync<Choice<bool?>>(window, language == "de" ? "Stundenplan" : "Timetable")).Choose(true);
        await Until(() => place.Server.Asked.Any(item => item.Path == "feed" && item.Body.Contains("\"lessons\":true", StringComparison.Ordinal)));
        await PressAsync(window, language == "de" ? "Neue Adresse" : "New address");
        await AnswerAsync(window, language == "de" ? "Neue Adresse" : "New address");
        await Until(() => Boxes(window).Any(box => box.Text?.EndsWith(".ics", StringComparison.Ordinal) == true && box.Text != first));
        await PressAsync(window, language == "de" ? "Abo beenden" : "End subscription");
        await AnswerAsync(window, language == "de" ? "Beenden" : "End");
        await Says(window, language == "de" ? "Das Abo ist beendet." : "The subscription has ended.");
        Assert.Contains(place.Server.Asked, item => item is { Method: "DELETE", Path: "feed" });
    }, before: Others);

    // ---------------------------------------------------------------------------------------- events

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task An_event_is_made(string language) => Run(language, async (place, _, window) =>
    {
        var isGerman = language == "de";
        window.Open(Place.Calendar, () => new EventPage(window, FakeStudy.Today, () => window.Go(Place.Calendar)));
        await Says(window, isGerman ? "Neuer Termin" : "New event");
        await Until(() => Boxes(window).Any());
        await PressAsync(window, isGerman ? "Speichern" : "Save");
        await Says(window, "Bitte dieses Feld ausfüllen.");
        Box(window, isGerman ? "Was?" : "What?").Text = "Probe der Schulband";
        (await FindAsync<Choice<RuleUnit?>>(window, isGerman ? "Wiederholen" : "Repeat")).Choose(RuleUnit.Weekly);
        (await FindAsync<Choice<long?>>(window, isGerman ? "Teilen mit" : "Share with")).Choose(1);
        await Shot(window, "23-event-new");
        (await FindAsync<TimeField>(window, isGerman ? "Beginn, Uhrzeit" : "Start, time")).Text = "viertel";
        await PressAsync(window, isGerman ? "Speichern" : "Save");
        await Says(window, isGerman ? "Gib eine Uhrzeit ein, zum Beispiel 17:00." : "Enter a time, for example 17:00.");
        (await FindAsync<TimeField>(window, isGerman ? "Beginn, Uhrzeit" : "Start, time")).Text = "17";
        (await FindAsync<TimeField>(window, isGerman ? "Ende, Uhrzeit" : "End, time")).Text = "18:30";
        await PressAsync(window, isGerman ? "Speichern" : "Save");
        await Until(() => window.Current is CalendarPage);
        var made = place.Server.Rows("events").Last();
        Assert.Equal(("Probe der Schulband", "2027-01-14", "FREQ=WEEKLY;BYDAY=TH", 60, 1L), (made.Text("title"), made.Text("start"), made.Text("rule"), made.Int("reminder"), (made["shared"] as System.Text.Json.Nodes.JsonObject)?.Id("group")));
        Assert.Equal(new TimeOnly(17, 0), made.Time("startTime"));
        await Until(() => Texts(window).Any(text => text?.Contains("Probe der Schulband", StringComparison.Ordinal) == true));
    }, before: Others);

    [Fact]
    public Task One_time_of_a_series_is_changed_and_the_following_ones_are_deleted() => Run("de", async (place, _, window) =>
    {
        var day = new DateOnly(2027, 1, 21);
        void Open() => window.Open(Place.Calendar, () => new EventPage(window, 2, day, () => window.Go(Place.Calendar)));
        Open();
        await Until(() => Boxes(window).Any(box => box.Text == "Theater-AG"));
        await Shot(window, "24-event-series");
        // For one time there is no rule to change.
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Choice<RuleUnit?>>(), item => item.IsEffectivelyVisible);
        Box(window, "Wo?").Text = "Turnhalle";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is CalendarPage);
        var sent = place.Server.Asked.Last(item => item.Method == "PUT").Body;
        Assert.Contains("\"scope\":\"one\"", sent);
        Assert.Contains("\"date\":\"2027-01-21\"", sent);
        Assert.Equal(("Turnhalle", "2027-01-21", null), (place.Server.Rows("events").Last().Text("location"), place.Server.Rows("events").Last().Text("start"), place.Server.Rows("events").Last().Text("rule")));
        day = new DateOnly(2027, 1, 26);
        Open();
        await Until(() => Boxes(window).Any(box => box.Text == "Theater-AG"));
        (await FindAsync<Choice<SeriesScope>>(window, "Gilt für")).Choose(SeriesScope.Following);
        await Until(() => window.GetVisualDescendants().OfType<Choice<RuleUnit?>>().Any(item => item.IsEffectivelyVisible));
        await Shot(window, "25-event-following");
        await PressAsync(window, "Termin löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is CalendarPage);
        Assert.Contains(place.Server.Asked, item => item.Method == "DELETE" && item.Path.StartsWith("events/2", StringComparison.Ordinal));
        Assert.Contains("UNTIL=20270125", place.Server.Find("events", 2)!.Text("rule"));
    }, before: Others);

    [Fact]
    public Task Who_only_reads_an_event_sees_no_form_and_an_organiser_takes_it_out_of_the_group() => Run("de", async (place, _, window) =>
    {
        window.Open(Place.Calendar, () => new EventPage(window, 3, FakeStudy.Today, () => window.Go(Place.Calendar)));
        await Says(window, "Museum", "Naturkundemuseum");
        Assert.Empty(Boxes(window));
        await Shot(window, "26-event-read");
        await PressAsync(window, "Aus der Gruppe nehmen");
        await AnswerAsync(window, "Herausnehmen");
        await Until(() => window.Current is CalendarPage);
        Assert.Contains(place.Server.Asked, item => item.Path == "events/3/unshare");
        window.Open(Place.Calendar, () => new EventPage(window, 999, FakeStudy.Today, () => window.Go(Place.Calendar)));
        await Says(window, "Das gibt es nicht mehr.");
    }, before: server =>
    {
        Others(server);
        var museum = server.Find("events", 3)!;
        (museum["title"], museum["canEdit"]) = ("Museum", false);
        (museum["shared"]!["isMe"], museum["shared"]!["name"], museum["shared"]!["canUnshare"]) = (false, "Ben", true);
    });

    // ---------------------------------------------------------------------------------------- notifications

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task The_evening_has_a_time_and_names_the_cards(string language) => Run(language, async (place, app, window) =>
    {
        window.ShowSettings(SettingsTab.Notifications);
        var time = language == "de" ? "Uhrzeit" : "Time";
        await Until(() => window.GetVisualDescendants().OfType<TimeField>().Any());
        await Shot(window, "95-notifications");
        (await FindAsync<ToggleSwitch>(window, language == "de" ? "Mit den fälligen Karteikarten" : "With the cards that are due")).IsChecked = true;
        await Until(() => app.Study.Me!.Notifications.Cards);
        var field = await FindAsync<TimeField>(window, time);
        field.Text = "19:30";
        field.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Input.InputElement.LostFocusEvent));
        await Until(() => app.Study.Me!.Notifications.Evening == new TimeOnly(19, 30));
        Assert.Equal(new Notifications(new TimeOnly(19, 30), true, true, true), app.Study.Me!.Notifications);
        (await FindAsync<ToggleSwitch>(window, language == "de" ? "Für morgen" : "For tomorrow")).IsChecked = false;
        await Until(() => !window.GetVisualDescendants().OfType<TimeField>().Any());
        Assert.False(app.Settings.Read().TellsEvening);
        Assert.Equal(2, place.Server.Asked.Count(item => item is { Method: "PUT", Path: "me/notifications" }));
    }, before: Others);
}
