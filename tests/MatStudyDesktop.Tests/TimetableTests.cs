using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Pages;

namespace MatStudyDesktop.Tests;

/// <summary>The week, a lesson of the plan, one day that is different, an extra lesson, the times.</summary>
public sealed class TimetableTests : WindowTest
{
    /// <summary>The little these pages want from other areas.</summary>
    private static void Others(FakeStudy server)
    {
        server.On("GET", "subjects", _ => FakeStudy.Json(server.Rows("subjects").Where(row => row.Id("term") == server.TermId)));
        server.On("GET", "homework", call => FakeStudy.Json(server.Rows("homework").Where(row => row.Day("due") >= call.Day("from") && row.Day("due") <= call.Day("to"))));
        server.On("POST", "homework/move", call =>
        {
            var rows = server.Rows("homework").Where(row => (row["subject"] as JsonObject)?.Id("id") == call.Json.Id("subject") && row.Day("due") == call.Json.Day("date") && !row.Flag("done")).ToList();
            foreach (var row in rows) row["due"] = FakeStudy.Text(server.NextLesson(call.Json.Id("subject")!.Value, call.Json.Day("date")!.Value)!.Value);
            return FakeStudy.Json(new JsonObject { ["moved"] = rows.Count });
        });
    }

    private static Action<FakeStudy> With(Action<FakeStudy> more) => server => { Others(server); more(server); };
    private static void Resize(Window window, double width, double height) => (window.Width, window.Height) = (width, height);

    private static async Task<WeekGrid> WeekAsync(MainWindow window)
    {
        window.Go(Place.Timetable);
        await Until(() => window.Current is TimetablePage { Grid: not null });
        return ((TimetablePage)window.Current!).Grid!;
    }

    private static Slot On(FakeStudy server, DateOnly day, string subject) =>
        System.Text.Json.JsonSerializer.Deserialize<PlanDay>(server.PlanOf(day).ToJsonString(), Core.Server.StudyClient.Json)!.Lessons.First(slot => slot.Subject.Name == subject);

    private static async Task<T> OpenAsync<T>(MainWindow window, Func<T> make) where T : Page
    {
        window.Open(Place.Timetable, make);
        await Until(() => window.GetVisualDescendants().OfType<Button>().Any(button => button.IsEffectivelyVisible && button.IsDefault) || window.GetVisualDescendants().OfType<MatFacts>().Any());
        return (T)window.Current!;
    }

    private static ComboBox Box(Window window, string name) => window.GetVisualDescendants().OfType<ComboBox>().First(box => Name(box) == name && box.IsEffectivelyVisible);
    private static TextBox Field(Window window, string name) => Boxes(window).First(box => Name(box) == name && box.IsEffectivelyVisible);
    private static AutoCompleteBox TimeBox(Window window, string name) => window.GetVisualDescendants().OfType<AutoCompleteBox>().First(box => Name(box) == name && box.IsEffectivelyVisible);
    /// <summary>A field appears with the next layout.</summary>
    private static Task Ready(Window window, string name) => Until(() => window.GetVisualDescendants().OfType<Control>().Any(control => control is ComboBox or AutoCompleteBox or TextBox && Name(control) == name && control.IsEffectivelyVisible), () => "no field " + name);
    private static void Choose(Window window, string name, string entry) => Box(window, name).SelectedItem = Box(window, name).Items.OfType<string>().First(text => text.StartsWith(entry, StringComparison.Ordinal));
    private static string? Refusal(Window window, string field) => window.GetVisualDescendants().OfType<MatFormField>().FirstOrDefault(one => MatFormFields.GetField(one) == field && one.IsEffectivelyVisible)?.Error;
    private static string? Sent(TestPlace place, string method, string path) => place.Server.Asked.LastOrDefault(one => one.Method == method && one.Path == path).Body;

    private static async Task AnswerAsync(Window window, string button)
    {
        await Until(() => window.OwnedWindows.Count == 1);
        var dialog = window.OwnedWindows[0];
        await Shot(dialog, "19-question");
        await PressAsync(dialog, button);
        await Until(() => window.OwnedWindows.Count == 0);
    }

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Every_page_opens_wide_and_narrow(string language) => Run(language, async (place, _, window) =>
    {
        var day = FakeStudy.Today;
        List<(string Name, Func<Page> Page)> pages =
        [
            ("11-lesson-changed", () => new SlotPage(window, On(place.Server, day, "Biologie"), () => { })),
            ("12-lesson-moved", () => new SlotPage(window, On(place.Server, new(2027, 1, 20), "Mathe"), () => { })),
            ("13-lesson-extra", () => new SlotPage(window, On(place.Server, new(2027, 1, 22), "Physik"), () => { })),
            ("14-new", () => new LessonPage(window, null, day, null, () => { })),
            ("15-change", () => new ChangePage(window, On(place.Server, day, "Biologie"), ChangeKind.Changed, 4, () => { }, () => { })),
            ("16-move", () => new ChangePage(window, On(place.Server, day, "Mathe"), ChangeKind.Moved, 1, () => { }, () => { })),
            ("17-extra", () => new ExtraLessonPage(window, day, null, () => { })),
            ("18-times", () => new PeriodsPage(window, () => { }))
        ];
        foreach (var isWide in new[] { true, false })
        {
            Resize(window, isWide ? 1280 : window.MinWidth, isWide ? 820 : window.MinHeight);
            var size = isWide ? "" : "-narrow";
            await WeekAsync(window);
            await Shot(window, "10-week" + size);
            await PressAsync(window, MatLanguage.T("Nächste Woche", "Next week"));
            await Says(window, "20");
            await Shot(window, "10-week-next" + size);
            await PressAsync(window, MatLanguage.T("Vorherige Woche", "Previous week"));
            foreach (var (name, page) in pages)
            {
                await OpenAsync(window, page);
                await Shot(window, name + size);
            }
        }
    }, before: Others);

    [Fact]
    public Task The_week_says_what_is_different_and_fits_the_window() => Run("de", async (place, _, window) =>
    {
        foreach (var (width, height) in new[] { (1280d, 820d), (860, 560), (1900, 1100) })
        {
            Resize(window, width, height);
            var week = await WeekAsync(window);
            await Until(() => week.Bounds.Width > 0);
            await Shot(window, $"20-week-{width}");
            var scroll = week.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroll.Extent.Height <= scroll.Viewport.Height + 0.5, $"{width}: {scroll.Extent.Height} in {scroll.Viewport.Height}");
            await Until(() => window.Current is TimetablePage { Grid: { } grid } && grid.Said.Any(words => words.StartsWith("Bio", StringComparison.Ordinal) && words.Contains("Bio 2", StringComparison.Ordinal)));
        }
        Resize(window, 1280, 820);
        await Until(() => window.Current is TimetablePage { Grid: { } grid } && grid.Said.Any(words => words.Contains("Entfällt", StringComparison.Ordinal)));
        await Says(window, "Woche B");
        for (var turn = 0; turn < 2; turn++) await PressAsync(window, "Nächste Woche");
        await Says(window, "Beweglicher Ferientag");
        await Shot(window, "20-day-off");
        // Nothing can be entered on a day off.
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), button => Name(button)?.StartsWith("Stunde eintragen, Freitag", StringComparison.Ordinal) == true);
    }, before: Others);

    [Fact]
    public Task Holidays_are_one_field_and_lessons_at_the_same_time_share_their_day() => Run("de", async (place, _, window) =>
    {
        var week = await WeekAsync(window);
        for (var turn = 0; turn < 5; turn++) await PressAsync(window, "Nächste Woche");
        await Until(() => Texts(window).Contains("Winterferien"));
        Assert.Single(Texts(window), "Winterferien");
        await Shot(window, "21-holidays");
        // The other one of this name is the first page.
        window.GetVisualDescendants().OfType<Button>().Last(button => Name(button) == "Heute").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Says(window, "11. Jan. – 15. Jan.");
        // Two more on Wednesday at 8, and one on Saturday evening.
        place.Server.Rows("changes").AddRange(
        [
            new JsonObject { ["id"] = 90, ["kind"] = "extra", ["date"] = "2027-01-13", ["start"] = "08:00", ["end"] = "08:45", ["subject"] = 6, ["lessonKind"] = "lesson" },
            new JsonObject { ["id"] = 91, ["kind"] = "extra", ["date"] = "2027-01-13", ["start"] = "08:30", ["end"] = "09:35", ["subject"] = 5, ["lessonKind"] = "lesson" },
            new JsonObject { ["id"] = 92, ["kind"] = "extra", ["date"] = "2027-01-16", ["start"] = "17:10", ["end"] = "18:00", ["subject"] = 10, ["lessonKind"] = "lesson", ["note"] = "Turnier" }
        ]);
        place.Server.Tell();
        await Says(window, "Sa", "17:10", "Sport");
        await Shot(window, "22-side-by-side");
        Resize(window, window.MinWidth, window.MinHeight);
        await Shot(window, "22-side-by-side-narrow");
    }, before: Others);

    [Fact]
    public Task Without_times_the_week_has_hours_and_a_group_only_looks() => Run("de", async (place, app, window) =>
    {
        await WeekAsync(window);
        await Says(window, "8:00".PadLeft(5, '0'), "15:00");
        await Shot(window, "23-hours");
        // The timetable of somebody in a group: nothing to press in it.
        var days = Enumerable.Range(0, 7).Select(step => System.Text.Json.JsonSerializer.Deserialize<PlanDay>(place.Server.PlanOf(new DateOnly(2027, 1, 11).AddDays(step)).ToJsonString(), Core.Server.StudyClient.Json)!).ToList();
        var other = new Window { Width = 900, Height = 600, Content = new WeekGrid(days, [], null, null) };
        other.Show();
        await Shot(other, "24-member");
        Assert.DoesNotContain(other.GetVisualDescendants().OfType<Button>(), button => button.IsEffectivelyVisible && Name(button) is { Length: > 0 });
        other.Close();
    }, before: With(server => server.Tables["periods"] = []));

    [Fact]
    public Task A_lesson_is_cancelled_its_homework_goes_along_and_it_takes_place_again() => Run("de", async (place, _, window) =>
    {
        await WeekAsync(window);
        await PressAsync(window, "Donnerstag, 14. Januar 2027, Mathe, 11:50 – 12:35, 204, Frau Kern");
        await Says(window, "Diesen Tag ändern", "Buch S. 48 Nr. 3 bis 7");
        await Shot(window, "30-slot");
        await PressAsync(window, "Entfällt");
        await AnswerAsync(window, "Verschieben");
        await Until(() => window.Current is TimetablePage);
        Assert.Contains("\"kind\":\"cancelled\"", Sent(place, "PUT", "lessons/19/changes/2027-01-14"));
        Assert.Equal("""{"subject":1,"date":"2027-01-14"}""", Sent(place, "POST", "homework/move"));
        await Until(() => window.Current is TimetablePage { Grid: { } grid } && grid.Said.Count(words => words.Contains("Entfällt", StringComparison.Ordinal)) == 2);
        await OpenAsync(window, () => new SlotPage(window, On(place.Server, FakeStudy.Today, "Mathe"), () => window.Go(Place.Timetable)));
        await Shot(window, "31-slot-cancelled");
        await PressAsync(window, "Wieder wie geplant");
        await Until(() => window.Current is TimetablePage { Grid: { } grid } && grid.Said.Count(words => words.Contains("Entfällt", StringComparison.Ordinal)) == 1);
    }, before: Others);

    [Fact]
    public Task The_homework_stays_when_the_person_says_so() => Run("de", async (place, _, window) =>
    {
        await OpenAsync(window, () => new SlotPage(window, On(place.Server, FakeStudy.Today, "Mathe"), () => window.Go(Place.Timetable)));
        await PressAsync(window, "Entfällt");
        await AnswerAsync(window, "So lassen");
        await Until(() => window.Current is TimetablePage);
        Assert.DoesNotContain(place.Server.Asked, one => one.Path == "homework/move");
    }, before: Others);

    [Fact]
    public Task A_lesson_is_different_or_moves_to_another_time() => Run("de", async (place, _, window) =>
    {
        await OpenAsync(window, () => new SlotPage(window, On(place.Server, new(2027, 1, 13), "Latein"), () => window.Go(Place.Timetable)));
        await PressAsync(window, "Etwas ist anders");
        await Until(() => window.Current is ChangePage && window.GetVisualDescendants().OfType<ComboBox>().Any(box => box.IsEffectivelyVisible));
        // Nothing is different: the server says so.
        await PressAsync(window, "Speichern");
        await Says(window, "Trag ein, was anders ist.");
        Field(window, "Raum").Text = "Aula";
        Field(window, "Notiz").Text = "Film";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is TimetablePage { Grid: { } grid } && grid.Said.Any(words => words.Contains("Aula", StringComparison.Ordinal)));
        await OpenAsync(window, () => new SlotPage(window, On(place.Server, new(2027, 1, 13), "Latein"), () => window.Go(Place.Timetable)));
        await Says(window, "Aula (geplant: 118)", "Film");

        await PressAsync(window, "Verschieben");
        await Until(() => window.Current is ChangePage && window.GetVisualDescendants().OfType<ComboBox>().Any(box => box.IsEffectivelyVisible));
        await PressAsync(window, "Speichern");
        await Until(() => Refusal(window, "newDate") == "Wähle einen anderen Tag oder eine andere Zeit.");
        await Shot(window, "32-move-refused");
        Choose(window, "Stunde", "Eigene Zeit");
        await Ready(window, "Von");
        Assert.Equal("11:50", TimeBox(window, "Von").Text);
        TimeBox(window, "Von").Text = "abc";
        await PressAsync(window, "Speichern");
        await Until(() => Refusal(window, "start")?.StartsWith("Gib eine Uhrzeit ein", StringComparison.Ordinal) == true);
        TimeBox(window, "Von").Text = "1610";
        TimeBox(window, "Bis").Text = "16:55";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is TimetablePage);
        var sent = JsonNode.Parse(Sent(place, "PUT", "lessons/14/changes/2027-01-13")!)!.AsObject();
        Assert.Equal(("moved", "2027-01-13", "16:10", "16:55"), (sent.Text("kind"), sent.Text("newDate"), sent.Text("start"), sent.Text("end")));
        await Says(window, "16:10");
        await Shot(window, "33-moved");
    }, before: Others);

    [Fact]
    public Task A_timetable_is_typed_in_one_go() => Run("de", async (place, _, window) =>
    {
        window.Go(Place.Timetable);
        await Says(window, "Noch kein Stundenplan", "Trag erst die Stundenzeiten ein, dann die Stunden.");
        await Shot(window, "40-empty");
        await PressAsync(window, "Stundenzeiten");
        await Until(() => Boxes(window).Count(box => Name(box)?.StartsWith("Nummer", StringComparison.Ordinal) == true) == 6);
        await PressAsync(window, "Weitere Stunde");
        await Until(() => window.GetVisualDescendants().OfType<AutoCompleteBox>().Any(box => Name(box) == "7. Stunde, von" && box.Text == "13:25"));
        await PressAsync(window, "7. Stunde entfernen");
        TimeBox(window, "2. Stunde, von").Text = "8:40";
        await PressAsync(window, "Speichern");
        await Until(() => Refusal(window, "periods") == "Beginnt, bevor die davor endet.");
        await Shot(window, "41-times-refused");
        TimeBox(window, "2. Stunde, von").Text = "";
        await PressAsync(window, "Speichern");
        await Until(() => Refusal(window, "row2")?.StartsWith("Gib zwei Uhrzeiten ein", StringComparison.Ordinal) == true);
        TimeBox(window, "2. Stunde, von").Text = "8:50";
        await PressAsync(window, "Speichern");
        await Says(window, "Trag deine erste Stunde ein.");
        await Shot(window, "42-empty-times");

        window.Current!.New();
        // The first subject is made with the lesson.
        await Until(() => window.Current is LessonPage && Boxes(window).Any(box => Name(box) == "Neues Fach"));
        await PressAsync(window, "Speichern und weiter");
        await Until(() => Refusal(window, "newSubject") == "Bitte dieses Feld ausfüllen.");
        Field(window, "Neues Fach").Text = "Chemie";
        await PressAsync(window, "Speichern und weiter");
        await Says(window, "Chemie, Donnerstag, 08:00 – 08:45 ist eingetragen.");
        await Ready(window, "Stunde");
        Assert.StartsWith("2. Stunde", (string)Box(window, "Stunde").SelectedItem!);
        await Shot(window, "43-next");
        await PressAsync(window, "Speichern");
        await Until(() => Refusal(window, "subject") == "Bitte wähle etwas aus der Liste.");
        Choose(window, "Fach", "Chemie");
        Choose(window, "Bis Stunde", "3. Stunde");
        foreach (var chip in window.GetVisualDescendants().OfType<Chip>().ToList()) chip.IsChecked = false;
        await PressAsync(window, "Speichern");
        await Until(() => Refusal(window, "weeks") == "Wähle mindestens eine Woche.");
        window.GetVisualDescendants().OfType<Chip>().First(chip => Name(chip) == "Woche B").IsChecked = true;
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is TimetablePage { Grid: { } grid } && grid.Said.Count() == 2);
        var sent = JsonNode.Parse(Sent(place, "POST", "lessons")!)!.AsObject();
        Assert.Equal((4, "08:50", "10:40", "[2]"), (sent.Int("weekday"), sent.Text("start"), sent.Text("end"), sent["weeks"]!.ToJsonString()));
    }, before: With(server =>
    {
        server.Empty();
        server.Tables["periods"] = [];
    }));

    [Fact]
    public Task An_empty_place_takes_a_lesson_and_the_last_period_of_the_week_ends_it() => Run("de", async (place, _, window) =>
    {
        await WeekAsync(window);
        await PressAsync(window, "Stunde eintragen, Mittwoch, 14:00");
        await Until(() => window.Current is LessonPage && window.GetVisualDescendants().OfType<ComboBox>().Any(box => box.IsEffectivelyVisible));
        Assert.Equal(("Mittwoch", true), (Box(window, "Wochentag").SelectedItem, ((string)Box(window, "Stunde").SelectedItem!).StartsWith("7. Stunde", StringComparison.Ordinal)));
        Choose(window, "Fach", "Musik");
        Choose(window, "Wochentag", "Freitag");
        Choose(window, "Stunde", "8. Stunde");
        await PressAsync(window, "Speichern und weiter");
        await Until(() => window.Current is TimetablePage);
        Assert.Contains(place.Server.Rows("lessons"), row => row.Id("subject") == 9 && row.Int("weekday") == 5 && row.Text("start") == "14:50");
    }, before: Others);

    [Fact]
    public Task A_double_click_on_an_empty_place_adds_a_lesson_there() => Run("de", async (_, _, window) =>
    {
        await WeekAsync(window);
        Button? plus = null;
        await Until(() => (plus = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => Name(button) == "Stunde eintragen, Mittwoch, 14:00")) is { Bounds.Width: > 0 });
        Assert.Equal(0, plus!.Opacity);
        // Beside the plus.
        var at = plus.TranslatePoint(new Point(-40, 10), window)!.Value;
        window.MouseMove(at);
        await Until(() => plus.Opacity == 1);
        await Shot(window, "25-plus");
        for (var click = 0; click < 2; click++)
        {
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
        }
        await Until(() => window.Current is LessonPage && window.GetVisualDescendants().OfType<ComboBox>().Any(box => box.IsEffectivelyVisible));
        Assert.Equal("Mittwoch", Box(window, "Wochentag").SelectedItem);
        Assert.StartsWith("7. Stunde", (string)Box(window, "Stunde").SelectedItem!);
    }, before: Others);

    [Fact]
    public Task A_lesson_of_the_plan_changes_from_a_day_on_and_goes() => Run("de", async (place, _, window) =>
    {
        var day = new DateOnly(2027, 1, 20);
        await OpenAsync(window, () => new SlotPage(window, On(place.Server, day, "Latein"), () => window.Go(Place.Timetable)));
        await PressAsync(window, "Stunde bearbeiten");
        await Until(() => window.Current is LessonPage && window.GetVisualDescendants().OfType<ComboBox>().Any(box => Name(box) == "Ändern"));
        await Shot(window, "50-edit");
        Resize(window, window.MinWidth, window.MinHeight);
        await Shot(window, "50-edit-narrow");
        Assert.Equal("118", Field(window, "Raum").Watermark);
        Field(window, "Raum").Text = "Turm";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is TimetablePage { Grid: { } grid } && grid.Said.Any(words => words.Contains("Turm", StringComparison.Ordinal)));
        Assert.Contains("\"fromDay\":\"2027-01-20\"", Sent(place, "PUT", "lessons/14"));
        Assert.Equal("118", place.Server.PlanOf(new(2027, 1, 13)).Objects("lessons").First(slot => slot.Id("lesson") == 14).Text("room"));

        await OpenAsync(window, () => new SlotPage(window, On(place.Server, day, "Latein"), () => window.Go(Place.Timetable)));
        await PressAsync(window, "Stunde bearbeiten");
        await Until(() => window.Current is LessonPage && window.GetVisualDescendants().OfType<ComboBox>().Any(box => Name(box) == "Ändern"));
        Choose(window, "Ändern", "Immer");
        await PressAsync(window, "Löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is TimetablePage);
        Assert.Contains(place.Server.Asked, one => one.Method == "DELETE" && one.Path.StartsWith("lessons/", StringComparison.Ordinal) && !one.Path.Contains("fromDay", StringComparison.Ordinal));
    }, before: Others);

    [Fact]
    public Task An_extra_lesson_comes_changes_and_goes() => Run("de", async (place, _, window) =>
    {
        await OpenAsync(window, () => new ExtraLessonPage(window, FakeStudy.Today, null, () => window.Go(Place.Timetable)));
        await PressAsync(window, "Speichern");
        await Until(() => Refusal(window, "subject") is not null);
        Choose(window, "Fach", "Physik");
        Assert.Equal("Ph 2", Field(window, "Raum").Watermark);
        Choose(window, "Stunde", "7. Stunde");
        place.Server.Refuses = ("room", "Zu lang.");
        await PressAsync(window, "Speichern");
        await Until(() => Refusal(window, "room") == "Zu lang.");
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is TimetablePage { Grid: { } grid } && grid.Said.Any(words => words.Contains("Zusätzlich", StringComparison.Ordinal)));
        await OpenAsync(window, () => new SlotPage(window, On(place.Server, FakeStudy.Today, "Physik"), () => window.Go(Place.Timetable)));
        await PressAsync(window, "Bearbeiten");
        await Until(() => window.Current is ExtraLessonPage && Boxes(window).Any(box => Name(box) == "Notiz"));
        Field(window, "Notiz").Text = "Nachholen";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is TimetablePage);
        await OpenAsync(window, () => new SlotPage(window, On(place.Server, FakeStudy.Today, "Physik"), () => window.Go(Place.Timetable)));
        await Says(window, "Nachholen");
        await PressAsync(window, "Löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is TimetablePage);
        Assert.DoesNotContain(place.Server.PlanOf(FakeStudy.Today).Objects("lessons"), slot => slot.Text("state") == "extra");
    }, before: Others);

    [Fact]
    public Task A_university_has_its_words_kinds_and_days_of_lectures() => Run("de", async (place, _, window) =>
    {
        foreach (var size in new[] { "", "-narrow" })
        {
            if (size.Length > 0) Resize(window, window.MinWidth, window.MinHeight);
            await WeekAsync(window);
            await Says(window, "Veranstaltung eintragen");
            await Shot(window, "60-lena" + size);
            await OpenAsync(window, () => new LessonPage(window, null, FakeStudy.Today, null, () => { }));
            Assert.Equal("Vorlesung", Box(window, "Art").SelectedItem);
            await Shot(window, "61-lena-new" + size);
            await OpenAsync(window, () => new SlotPage(window, On(place.Server, new(2027, 1, 13), "Betriebssysteme"), () => { }));
            await Shot(window, "62-lena-slot" + size);
        }
        var term = window.Core.Study.Term!;
        window.Memory.TimetableDay = term.LecturesTo!.Value.AddDays(9);
        window.Go(Place.Timetable);
        await Says(window, $"Veranstaltungen sind vom {term.LecturesFrom!.Value.ToString("d. MMMM yyyy", MatLanguage.Culture)} bis {term.LecturesTo!.Value.ToString("d. MMMM yyyy", MatLanguage.Culture)}.");
        Resize(window, 1280, 820);
        await Shot(window, "63-lena-outside");
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), button => Name(button)?.StartsWith("Veranstaltung eintragen,", StringComparison.Ordinal) == true);
    }, isStudent: true, before: Others);

    [Fact]
    public Task The_menu_leads_to_the_rest_and_to_the_import_in_the_browser() => Run("de", async (_, _, window) =>
    {
        await WeekAsync(window);
        await PressAsync(window, "Mehr");
        var more = window.GetVisualDescendants().OfType<Button>().First(button => Name(button) == "Mehr");
        var menu = (MatFreshMenu)more.Flyout!;
        if (menu.Entries.Count == 0) menu.ShowAt(more);
        var entries = menu.Entries.OfType<MenuItem>().ToList();
        Assert.Equal(["Zusätzliche Stunde", "Stundenzeiten", "Freie Tage", "Im Browser importieren"], entries.Select(entry => entry.Header));
        string? opened = null;
        TimetablePage.OpenPage = address => opened = address;
        entries[3].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(FakeStudy.Address + "/Import", opened);
        entries[1].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.IsType<PeriodsPage>(window.Current);
    }, before: Others);

    [Fact]
    public Task A_week_that_cannot_be_loaded_says_so() => Run("de", async (place, _, window) =>
    {
        await WeekAsync(window);
        place.Server.IsAway = true;
        await PressAsync(window, "Nächste Woche");
        await Says(window, "Diese Woche fehlt");
        await Shot(window, "70-away");
        place.Server.IsAway = false;
        await PressAsync(window, "Noch einmal");
        await Until(() => window.Current is TimetablePage { Grid: not null });
    }, before: Others);

    [Fact]
    public Task On_a_weekend_the_next_lessons_are_shown() => Run("de", async (_, _, window) =>
    {
        Words.Fixed = new DateTime(2027, 1, 23, 10, 0, 0);
        window.Memory.TimetableDay = Words.Today;
        await WeekAsync(window);
        await Until(() => Texts(window).Any(text => text?.StartsWith("25.", StringComparison.Ordinal) == true));
        Assert.Equal(new DateOnly(2027, 1, 25), window.Memory.TimetableDay);
    }, before: Others);
}
