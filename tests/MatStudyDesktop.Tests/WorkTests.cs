using System.Net.Http;
using System.Reflection;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Dialogs;
using MatStudyDesktop.Pages;

namespace MatStudyDesktop.Tests;

/// <summary>Homework and exams: the lists, reading, entering, sharing.</summary>
public sealed class WorkTests : WindowTest
{
    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Every_page_shows_what_there_is(string language) => Work(language, async (place, window) =>
    {
        string Say(string german, string english) => language == "de" ? german : english;
        window.Go(Place.Homework);
        await Says(window, "Vokabeln Lektion 12", "Kapitel 6 lesen und zusammenfassen", Say("Überfällig", "Overdue"), Say("Nächste Woche", "Next week"));
        await Shot(window, "30-homework");
        Box(window, Say("Erledigte zeigen", "Show done")).IsChecked = true;
        await Says(window, Say("Erledigt", "Done"));
        await Shot(window, "31-homework-done");
        await PressAsync(window, Say("Neue Hausaufgabe", "New homework"));
        await Until(() => Boxes(window).Count() > 2);
        await Shot(window, "32-homework-new");
        window.Open(Place.Homework, () => new HomeworkView(window, 5, () => window.Go(Place.Homework)));
        await Says(window, "Arbeitsblatt „Die Zelle“");
        await Shot(window, "33-homework-view");
        await PressAsync(window, Say("Foto 1 öffnen", "Open photo 1"));
        await Shot(window, "34-homework-photo");
        window.Open(Place.Homework, () => new HomeworkDayPage(window, FakeStudy.Today, () => window.Go(Place.Homework)));
        await Says(window, "Geschichte", "Latein");
        await Shot(window, "35-homework-day");
        window.Go(Place.Exams);
        await Says(window, "Quadratische Funktionen", "Zellteilung");
        await Shot(window, "40-exams");
        window.Open(Place.Exams, () => new ExamPage(window, 1, () => window.Go(Place.Exams)));
        await Says(window, Say("Karteikarten", "Flashcards"), Say("Themen", "Topics"));
        await Shot(window, "41-exam");
        await PressAsync(window, Say("Bearbeiten", "Edit"));
        await Until(() => Boxes(window).Any(box => box.Text == "Taschenrechner erlaubt"));
        await Shot(window, "42-exam-edit");
        window.Open(Place.Exams, () => new ExamPage(window, 4, () => window.Go(Place.Exams)));
        await Says(window, Say("Note", "Grade"), "2-");
        await Shot(window, "43-exam-over");

        Narrow(window);
        window.Go(Place.Homework);
        await Says(window, "Vokabeln Lektion 12");
        await Shot(window, "50-narrow-homework");
        window.Open(Place.Homework, () => new HomeworkForm(window, null, () => { }));
        await Until(() => Boxes(window).Count() > 2);
        await Shot(window, "51-narrow-homework-new");
        window.Open(Place.Homework, () => new HomeworkView(window, 8, () => { }));
        await Says(window, "Workbook p. 31");
        await Shot(window, "52-narrow-homework-view");
        window.Open(Place.Homework, () => new HomeworkDayPage(window, FakeStudy.Today, () => { }));
        await Says(window, "Geschichte");
        await Shot(window, "53-narrow-homework-day");
        window.Go(Place.Exams);
        await Says(window, "Quadratische Funktionen");
        await Shot(window, "54-narrow-exams");
        window.Open(Place.Exams, () => new ExamPage(window, 1, () => { }));
        await Says(window, Say("Themen", "Topics"), Say("Karteikarten", "Flashcards"));
        await Shot(window, "55-narrow-exam");
        window.Open(Place.Exams, () => new ExamForm(window, null, () => { }));
        await Until(() => Boxes(window).Count() > 3);
        await Shot(window, "56-narrow-exam-new");
    });

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task A_student_has_assignments_and_exams_with_deadlines(string language) => Work(language, async (place, window) =>
    {
        string Say(string german, string english) => language == "de" ? german : english;
        window.Go(Place.Homework);
        await Says(window, "Übungsblatt 7", Say("Aufgaben", "Assignments"));
        await Shot(window, "60-lena-homework");
        await PressAsync(window, Say("Neue Aufgabe", "New assignment"));
        await Says(window, Say("Modul", "Module"), Say("An einem Datum", "On a date"));
        await Shot(window, "61-lena-homework-new");
        window.Go(Place.Exams);
        await Says(window, "Klausur Statistik I", Say("Fristen", "Deadlines"));
        await Shot(window, "62-lena-exams");
        window.Open(Place.Exams, () => new ExamPage(window, 6, () => window.Go(Place.Exams)));
        await Says(window, Say("Anmeldung", "Registration"));
        await Shot(window, "63-lena-exam");
        Toggle(window).IsChecked = true;
        await Until(() => Asked(place, "POST", "exams/6/register") is { } body && body.Flag("done"));
        await Until(() => window.GetVisualDescendants().OfType<ToggleSwitch>().SingleOrDefault()?.IsChecked == true);
        Assert.True(place.Server.Find("exams", 6)!.Flag("registered"));
        await PressAsync(window, Say("Bearbeiten", "Edit"));
        await Until(() => window.GetVisualDescendants().OfType<MatDateField>().Count() == 3);
        await Shot(window, "64-lena-exam-edit");
    }, isStudent: true);

    [Fact]
    public Task Homework_is_checked_off_in_its_list_and_put_back() => Work("de", async (place, window) =>
    {
        window.Go(Place.Homework);
        await PressAsync(window, "„Vokabeln Lektion 12“ abhaken");
        await Until(() => !Texts(window).Contains("Vokabeln Lektion 12"));
        Assert.DoesNotContain("Überfällig", Texts(window));
        Box(window, "Erledigte zeigen").IsChecked = true;
        await PressAsync(window, "„Vokabeln Lektion 12“ wieder öffnen");
        await Until(() => place.Server.Find("homework", 4)!.Flag("done") == false && Texts(window).Contains("Überfällig"));
        // What the server refuses is not checked off.
        place.Server.Refuses = ("done", "Gerade nicht.");
        await PressAsync(window, "„Vokabeln Lektion 12“ abhaken");
        await Says(window, "Gerade nicht.");
        await Until(() => Buttons(window).Contains("„Vokabeln Lektion 12“ abhaken"));
    });

    [Fact]
    public Task A_redrawn_page_stays_where_it_was_with_the_keyboard_at_the_same_round() => Work("de", async (place, window) =>
    {
        window.Height = window.MinHeight;
        window.Open(Place.Exams, () => new ExamPage(window, 1, () => window.Go(Place.Exams)));
        await Says(window, "0 von 20 gelernt");
        CheckRound Last() => window.GetVisualDescendants().OfType<CheckRound>().Last();
        var scroll = Last().FindAncestorOfType<ScrollViewer>()!;
        Last().BringIntoView();
        Last().Focus(NavigationMethod.Tab);
        await Shot(window, "42-exam-below");
        var (offset, entry, before) = (scroll.Offset, Last().Entry, Last());
        Assert.True(offset.Y > 0);
        await PressAsync(window, Name(before)!);
        await Says(window, "1 von 20 gelernt");
        await Until(() => Last() != before && Last().IsFocused);
        Assert.Equal((offset, entry), (scroll.Offset, Last().Entry));
    }, before: server => server.Find("exams", 1)!["topics"] = new JsonArray([.. Enumerable.Range(1, 20).Select(at => new JsonObject { ["id"] = 900 + at, ["text"] = "Thema " + at, ["done"] = false })]));

    [Fact]
    public Task What_is_checked_off_is_done_also_when_somebody_goes_on_at_once() => Work("de", async (place, window) =>
    {
        window.Go(Place.Homework);
        await Says(window, "Vokabeln Lektion 12");
        var silence = new TaskCompletionSource();
        place.Server.Silence = silence.Task;
        await PressAsync(window, "„Vokabeln Lektion 12“ abhaken");
        window.Go(Place.Calendar);
        silence.SetResult();
        await Until(() => place.Server.Find("homework", 4)!.Flag("done"));
    });

    [Fact]
    public Task The_list_is_searched_and_filtered() => Work("de", async (place, window) =>
    {
        window.Go(Place.Homework);
        await Says(window, "Workbook p. 31");
        var search = Boxes(window).First();
        search.Text = "halbe Seite";
        await Until(() => Texts(window).Contains("Kapitel 6 lesen und zusammenfassen") && !Texts(window).Contains("Workbook p. 31"));
        search.Text = "gibt es nicht";
        await Says(window, "Nichts gefunden");
        await Shot(window, "36-homework-not-found");
        await PressAsync(window, "Zurücksetzen");
        await Says(window, "Workbook p. 31");
        Choice<long?>(window, "Fach").Choose(6);
        await Until(() => Texts(window).Contains("Versuch auswerten") && !Texts(window).Contains("Workbook p. 31"));
        // The filter is still there when one comes back, and a new one is of this subject.
        window.Current!.New();
        await Until(() => window.Current is HomeworkForm && Boxes(window).Count() > 2);
        Assert.Equal(6, Choice<long?>(window, "Fach").Chosen);
        await PressAsync(window, "Zurück");
        await Until(() => Texts(window).Contains("Versuch auswerten") && !Texts(window).Contains("Workbook p. 31"));
    });

    [Fact]
    public Task Without_a_connection_what_was_never_loaded_is_missing_and_not_something_else() => Work("de", async (place, window) =>
    {
        const string Away = "Keine Verbindung zu MatStudy.";
        bool SaysAway() => Texts(window).Any(text => text?.StartsWith(Away, StringComparison.Ordinal) == true);
        window.Go(Place.Exams);
        await Says(window, "Quadratische Funktionen");
        window.Go(Place.Homework);
        await Says(window, "Workbook p. 31");
        place.Server.IsAway = true;
        Boxes(window).First().Text = "halbe Seite";
        await Says(window, "Hausaufgaben nicht geladen");
        await Until(SaysAway);
        Assert.DoesNotContain("Workbook p. 31", Texts(window));
        await Shot(window, "36-homework-missing");
        Boxes(window).First().Text = "";
        await Says(window, "Workbook p. 31");
        Box(window, "Erledigte zeigen").IsChecked = true;
        await Says(window, "Workbook p. 31", "Nicht geladen");
        Assert.True(SaysAway());
        window.Go(Place.Exams);
        await Says(window, "Quadratische Funktionen");
        Choice<long?>(window, "Fach").Choose(4);
        await Says(window, "Arbeiten nicht geladen");
        Assert.True(SaysAway());
        window.Open(Place.Homework, () => new HomeworkDayPage(window, FakeStudy.Today, () => { }));
        await Says(window, "Tag nicht geladen");
        place.Server.IsAway = false;
        await PressAsync(window, "Noch einmal");
        await Until(() => Boxes(window).Any(box => Name(box) == "Biologie"));
        // The fields of one day are not those of another.
        place.Server.IsAway = true;
        await PressAsync(window, "Tag danach");
        await Says(window, "Tag nicht geladen");
        Assert.DoesNotContain("Speichern", Buttons(window));
        Assert.DoesNotContain(Boxes(window), box => Name(box) == "Biologie");
        await Shot(window, "37-homework-day-missing");
    });

    [Fact]
    public Task A_long_list_is_loaded_page_by_page() => Work("de", async (place, window) =>
    {
        window.Go(Place.Homework);
        await Says(window, "Workbook p. 31");
        Box(window, "Erledigte zeigen").IsChecked = true;
        await Until(() => Buttons(window).Contains("„Alt 60“ wieder öffnen"));
        Assert.DoesNotContain("Alt 3", Texts(window));
        await PressAsync(window, "Mehr laden");
        await Says(window, "Alt 3");
        Assert.DoesNotContain("Mehr laden", Buttons(window));
    }, before: server =>
    {
        for (var at = 1; at <= 60; at++) server.Rows("homework").Add(new JsonObject { ["id"] = 500 + at, ["subject"] = null, ["text"] = $"Alt {at}", ["notes"] = null, ["given"] = "2026-12-01", ["due"] = "2026-12-02", ["dueTime"] = null, ["forLesson"] = false, ["done"] = true, ["doneAt"] = $"2027-02-01T10:{at - 1:00}:00Z", ["photos"] = new JsonArray(), ["shared"] = null, ["canEdit"] = true });
    });

    [Fact]
    public Task New_homework_is_due_with_the_next_lesson_and_shared_with_the_group_of_its_subject() => Work("de", async (place, window) =>
    {
        window.Go(Place.Homework);
        window.Current!.New();
        await Until(() => Boxes(window).Count() > 2);
        // Biology is on, and comes again on Monday.
        Assert.Equal(4, Choice<long?>(window, "Fach").Chosen);
        await Says(window, "Mo, 18. Januar");
        Assert.Null(Choice<long?>(window, "Teilen mit").Chosen);
        Choice<long?>(window, "Fach").Choose(2);
        await Until(() => Choice<long?>(window, "Teilen mit").Chosen == 1);
        // Without words the server says what is missing, at the field.
        await PressAsync(window, "Speichern");
        await Says(window, "Bitte dieses Feld ausfüllen.");
        await Shot(window, "37-homework-refused");
        Boxes(window).First().Text = "Gedicht lernen";
        var photos = window.GetVisualDescendants().OfType<PhotoField>().Single();
        photos.Add([new Picture("a.jpg", TestPictures.Make(1)), new Picture("b.jpg", TestPictures.Make(2))]);
        await Shot(window, "38-homework-photos");
        await PressAsync(window, "„b.jpg“ entfernen");
        // Photos are dropped anywhere on the form, up to the limit; what is no photo is said.
        void Drop(params (string Name, byte[] Data)[] files)
        {
            var data = new DataTransfer();
            foreach (var (name, content) in files) data.Add(DataTransferItem.CreateFile(DroppedFile.Make(name, content)));
            window.DragDrop(new Avalonia.Point(500, 600), RawDragEventType.DragEnter, data, DragDropEffects.Copy);
            window.DragDrop(new Avalonia.Point(500, 600), RawDragEventType.Drop, data, DragDropEffects.Copy);
        }
        Drop(("brief.pdf", [1, 2, 3]));
        await Says(window, "„brief.pdf“ ist kein Foto, das MatStudy lesen kann.");
        Drop([.. Enumerable.Range(1, 5).Select(at => ($"{at}.jpg", TestPictures.Make(at, 300, 400)))]);
        await Says(window, "Höchstens 5 Fotos.");
        Assert.Equal(5, photos.Added.Count);
        Assert.DoesNotContain("Foto wählen", Buttons(window));
        await Shot(window, "38-homework-photos-full");
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is HomeworkPage && Texts(window).Contains("Gedicht lernen"));
        var saved = place.Server.Rows("homework").Last();
        Assert.Equal((true, 5, 1L), (saved.Flag("forLesson"), saved.Objects("photos").Count, saved["shared"]!.AsObject().Id("group")));
        Assert.Contains("clientKey", place.Server.Asked.Last(one => one.Method == "POST").Body);
    }, before: server => server.Find("subjects", 2)!["group"] = 1);

    [Fact]
    public Task A_due_date_can_be_typed_with_a_time() => Work("de", async (place, window) =>
    {
        window.Open(Place.Homework, () => new HomeworkForm(window, null, () => window.Go(Place.Homework), 1, FakeStudy.Today.AddDays(6)));
        await Until(() => Boxes(window).Count() > 2);
        Boxes(window).First().Text = "Plakat";
        var time = window.GetVisualDescendants().OfType<TimeField>().Single();
        await TypeAsync(window, time, "abends");
        await PressAsync(window, "Speichern");
        await Says(window, "Gib eine Uhrzeit ein, zum Beispiel 17:00.");
        await TypeAsync(window, time, "18");
        window.GetVisualDescendants().OfType<MatDateField>().Single().Show(null);
        await PressAsync(window, "Speichern");
        await Says(window, "Bitte ein Datum eingeben.");
        window.GetVisualDescendants().OfType<MatDateField>().Single().Show(FakeStudy.Today.AddDays(7));
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is HomeworkPage);
        var body = Asked(place, "POST", "homework")!;
        Assert.Equal((false, "2027-01-21", "18:00"), (body.Flag("nextLesson"), body.Text("due"), body.Text("dueTime")![..5]));
        // No lesson follows: the server says it at the field.
        place.Server.Refuses = ("due", "Es folgt keine Stunde mehr.");
        window.Current!.New();
        await Until(() => Boxes(window).Count() > 2);
        Boxes(window).First().Text = "Noch etwas";
        await PressAsync(window, "Speichern");
        await Says(window, "Es folgt keine Stunde mehr.");
    });

    [Fact]
    public Task Homework_is_read_changed_taken_out_of_the_group_and_deleted() => Work("de", async (place, window) =>
    {
        window.Go(Place.Homework);
        await PressAsync(window, "Buch S. 48 Nr. 3 bis 7, Mathe");
        await Says(window, "mit Klasse 9b");
        await PressAsync(window, "Erledigt");
        await PressAsync(window, "Wieder öffnen");
        await Until(() => !place.Server.Find("homework", 1)!.Flag("done"));
        await PressAsync(window, "Aus der Gruppe nehmen");
        await AnswerAsync(window, "Herausnehmen");
        await Until(() => place.Server.Find("homework", 1)!["shared"] is null && !Texts(window).Contains("mit Klasse 9b"));
        await PressAsync(window, "Bearbeiten");
        await Until(() => Boxes(window).Count() > 2);
        Boxes(window).First().Text = "Buch S. 49";
        await PressAsync(window, "Speichern");
        await Says(window, "Buch S. 49");
        Assert.IsType<HomeworkView>(window.Current);
        await PressAsync(window, "Bearbeiten");
        await PressAsync(window, "Hausaufgabe löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is HomeworkPage && place.Server.Find("homework", 1) is null);
    });

    [Fact]
    public Task Several_photos_are_looked_through_with_the_keys() => Work("de", async (place, window) =>
    {
        window.Open(Place.Homework, () => new HomeworkView(window, 5, () => window.Go(Place.Homework)));
        await PressAsync(window, "Foto 2 öffnen");
        await Says(window, "Foto 2 von 3");
        void Key(PhysicalKey key) => window.KeyPressQwerty(key, RawInputModifiers.None);
        await Until(() => window.FocusManager?.GetFocusedElement() is ContentControl { Content: PhotoView });
        Key(PhysicalKey.ArrowRight);
        Key(PhysicalKey.ArrowRight);
        await Says(window, "Foto 1 von 3");
        Key(PhysicalKey.Escape);
        await Until(() => window.Current is HomeworkView && Buttons(window).Contains("Foto 3 öffnen"));
        await Shot(window, "33-homework-view-photos");
    }, before: server =>
    {
        var photos = server.Find("homework", 5)!["photos"]!.AsArray();
        for (var at = 2; at <= 3; at++)
        {
            var photo = photos[0]!.DeepClone().AsObject();
            photo["id"] = at;
            photos.Add(photo);
        }
    });

    [Fact]
    public Task What_somebody_else_shared_is_read_and_hidden_but_not_changed() => Work("de", async (place, window) =>
    {
        window.Open(Place.Homework, () => new HomeworkView(window, 8, () => window.Go(Place.Homework)));
        await Says(window, "von Ben (Klasse 9b)");
        Assert.DoesNotContain("Bearbeiten", Buttons(window));
        Assert.DoesNotContain("Aus der Gruppe nehmen", Buttons(window));
        await PressAsync(window, "Ausblenden");
        await AnswerAsync(window, "Ausblenden");
        await Until(() => window.Current is HomeworkPage && place.Server.Find("homework", 8) is null);
        // Who only reads in the group is not offered to share with it.
        window.Current!.New();
        await Until(() => Boxes(window).Count() > 2);
        Assert.DoesNotContain("Teilen mit", Texts(window));
        await Shot(window, "39-homework-reader");
    }, before: server =>
    {
        server.Groups.Single()["role"] = "reader";
        server.Find("homework", 8)!["shared"]!["canUnshare"] = false;
    });

    [Fact]
    public Task A_whole_day_is_entered_at_once() => Work("de", async (place, window) =>
    {
        window.Go(Place.Homework);
        await PressAsync(window, "Ganzer Tag");
        await Says(window, "Mathe", "Mit Klasse 9b teilen");
        await PressAsync(window, "Speichern");
        await Says(window, "Fülle mindestens ein Feld aus.");
        Box("Mathe").Text = "S. 50";
        Box("Englisch").Text = "Unit 5";
        // Another day has other lessons; what was typed is still there afterwards.
        await PressAsync(window, "Tag davor");
        await Until(() => !Boxes(window).Any(box => Name(box) == "Biologie"));
        await PressAsync(window, "Tag danach");
        await Until(() => Boxes(window).Any(box => Name(box) == "Biologie"));
        Assert.Equal("S. 50", Box("Mathe").Text);
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is HomeworkPage);
        var body = Asked(place, "POST", "homework/day")!;
        Assert.Equal(("2027-01-14", "Unit 5", 1L, "S. 50", (long?)null), (body.Text("date"), body.Objects("entries")[0].Text("text"), body.Objects("entries")[0].Id("group")!.Value, body.Objects("entries")[1].Text("text"), body.Objects("entries")[1].Id("group")));
        await Says(window, "Unit 5", "S. 50");
        window.Open(Place.Homework, () => new HomeworkDayPage(window, new DateOnly(2027, 1, 16), () => { }));
        await Says(window, "An diesem Tag ist kein Unterricht");
        Assert.DoesNotContain("Speichern", Buttons(window));
        await Shot(window, "37-homework-day-free");

        TextBox Box(string name) => Boxes(window).First(box => Name(box) == name);
    }, before: server => server.Find("subjects", 3)!["group"] = 1);

    [Fact]
    public Task Who_types_on_the_whole_day_goes_on_when_somebody_else_changes_something() => Work("de", async (place, window) =>
    {
        window.Open(Place.Homework, () => new HomeworkDayPage(window, FakeStudy.Today, () => { }));
        await Until(() => Boxes(window).Any(box => Name(box) == "Biologie"));
        var box = Boxes(window).First(box => Name(box) == "Biologie");
        box.Focus();
        int Asked() => place.Server.Asked.Count(one => one.Path.StartsWith("timetable", StringComparison.Ordinal));
        var before = Asked();
        place.Server.Tell();
        await Until(() => Asked() > before);
        await Shot(window, "35-homework-day-typing");
        Assert.True(box.IsFocused);
        // Another lesson is the next one: the field shows it.
        place.Server.Find("subjects", 4)!["name"] = "Bio";
        place.Server.Tell();
        await Until(() => Texts(window).Contains("Bio"));
    });

    [Fact]
    public Task Who_has_nothing_finds_the_way_to_the_first_entry() => Work("de", async (_, window) =>
    {
        window.Go(Place.Homework);
        await Says(window, "Nichts offen");
        await Shot(window, "44-empty-homework");
        window.Go(Place.Exams);
        await Says(window, "Keine Arbeit in Sicht");
        await Shot(window, "45-empty-exams");
        window.Current!.New();
        await Until(() => window.Current is ExamForm && Boxes(window).Count() > 3);
        window.Open(Place.Homework, () => new HomeworkForm(window, null, () => { }));
        await Until(() => Boxes(window).Count() > 2);
        await Shot(window, "46-empty-homework-new");
        window.Open(Place.Homework, () => new HomeworkDayPage(window, FakeStudy.Today, () => { }));
        await Says(window, "An diesem Tag ist kein Unterricht");
    }, before: server => server.Empty());

    [Fact]
    public Task An_exam_has_topics_cards_and_a_grade() => Work("de", async (place, window) =>
    {
        window.Go(Place.Exams);
        await PressAsync(window, "Quadratische Funktionen, Do, 21. Januar, 08:00 · 204 · 2 von 4 gelernt");
        await Says(window, "2 von 4 gelernt", "Noch keine Stapel");
        var open = Buttons(window).First(name => name?.EndsWith("“ abhaken", StringComparison.Ordinal) == true)!;
        await PressAsync(window, open);
        await Says(window, "3 von 4 gelernt");
        place.Server.Refuses = ("done", "Gerade nicht.");
        await PressAsync(window, open.Replace("abhaken", "wieder öffnen"));
        await Says(window, "Gerade nicht.", "3 von 4 gelernt");
        await PressAsync(window, "Neuer Stapel");
        await Until(() => window.Current is DeckForm);
        // One that is over has no cards to make, but a grade.
        window.Open(Place.Exams, () => new ExamPage(window, 5, () => window.Go(Place.Exams)));
        await Says(window, "Note");
        place.Server.Rows("grades").RemoveAll(grade => grade.Id("exam") == 5);
        await window.Current!.LoadAsync();
        Assert.DoesNotContain("Neuer Stapel", Buttons(window));
        await PressAsync(window, "Note eintragen");
        await Until(() => window.Current is GradeForm);
        window.Open(Place.Exams, () => new ExamPage(window, 2, () => window.Go(Place.Exams)));
        await PressAsync(window, "Englisch Unit 4, 14 Karten");
        await Until(() => window.Current is DeckPage);
    });

    [Fact]
    public Task An_exam_is_entered_changed_and_deleted() => Work("de", async (place, window) =>
    {
        window.Go(Place.Exams);
        await Says(window, "Quadratische Funktionen");
        window.Current!.New();
        await Until(() => Boxes(window).Count() > 3);
        Choice<long?>(window, "Fach").Choose(6);
        Choice<ExamKind>(window, "Art").Choose(ExamKind.Short);
        await PressAsync(window, "Speichern");
        await Says(window, "Bitte ein Datum eingeben.");
        window.GetVisualDescendants().OfType<MatDateField>().First().Show(FakeStudy.Today.AddDays(10));
        var times = window.GetVisualDescendants().OfType<TimeField>().ToList();
        await TypeAsync(window, times[0], "10");
        await TypeAsync(window, times[1], "9:30");
        await PressAsync(window, "Speichern");
        await Says(window, "Das Ende liegt vor dem Beginn.");
        await Shot(window, "47-exam-refused");
        await TypeAsync(window, times[1], "10:45");
        Boxes(window).Single(box => box.AcceptsReturn && Hint(box) == "Ein Thema pro Zeile").Text = "Optik\r\n\r\n Linsen ";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is ExamsPage && Texts(window).Contains("Physik: Test"));
        var saved = place.Server.Rows("exams").Last();
        Assert.Equal(("10:00", 7, "Linsen"), (saved.Text("start")![..5], saved.Int("reminderDays"), saved.Objects("topics")[1].Text("text")));
        window.Open(Place.Exams, () => new ExamPage(window, saved.Id("id")!.Value, () => window.Go(Place.Exams)));
        await PressAsync(window, "Bearbeiten");
        await Until(() => Boxes(window).Count() > 3);
        // The title nobody has typed stands there as a proposal.
        Assert.Contains(Boxes(window), box => box.Watermark == "Physik: Test" && string.IsNullOrEmpty(box.Text));
        await PressAsync(window, "Arbeit löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is ExamsPage && place.Server.Find("exams", saved.Id("id")) is null);
        await Says(window, "Quadratische Funktionen");
        Choice<long?>(window, "Fach").Choose(8);
        await Says(window, "Nichts gefunden");
        await PressAsync(window, "Alle Fächer");
        await Says(window, "Quadratische Funktionen");
    });

    [Fact]
    public async Task A_photo_is_sent_no_larger_than_needed()
    {
        var small = await Task.Run(() => Pictures.Smaller(TestPictures.Make(1, 4000, 3000)));
        using var photo = SkiaSharp.SKBitmap.Decode(small);
        Assert.Equal((2048, 1536), (photo.Width, photo.Height));
        Assert.Null(Pictures.Smaller([1, 2, 3]));
    }

    // ---------------------------------------------------------------------------------------- what the tests use

    private static Task Work(string language, Func<TestPlace, MainWindow, Task> walk, bool isStudent = false, Action<FakeStudy>? before = null) => Run(language, (place, _, window) => walk(place, window), isStudent, before);

    private static List<string?> Buttons(Window window) => [.. window.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).Select(Name)];
    private static CheckBox Box(Window window, string words) => window.GetVisualDescendants().OfType<CheckBox>().Single(box => box.Content as string == words);
    private static ToggleSwitch Toggle(Window window) => window.GetVisualDescendants().OfType<ToggleSwitch>().Single();
    private static Choice<T> Choice<T>(Window window, string name) => window.GetVisualDescendants().OfType<Choice<T>>().Single(choice => Name(choice) == name);
    /// <summary>As somebody does it: a list that opens under a field changes what is only set.</summary>
    private static async Task TypeAsync(Window window, TimeField field, string text)
    {
        var box = field.GetVisualDescendants().OfType<TextBox>().Single();
        await Until(() =>
        {
            // A page that has just opened gives the focus to its first field.
            box.Focus();
            box.SelectAll();
            window.KeyTextInput(text);
            return field.Text == text;
        });
    }

    private static string? Hint(Control control) => control.FindAncestorOfType<MatFormField>()?.Hint;
    private static JsonObject? Asked(TestPlace place, string method, string path) => place.Server.Asked.LastOrDefault(one => one.Method == method && one.Path == path) is { Body: { Length: > 0 } body } ? JsonNode.Parse(body)!.AsObject() : null;

    /// <summary>A file somebody drops on the window; Avalonia lets nobody else write one.</summary>
    public class DroppedFile : DispatchProxy
    {
        private (string Name, byte[] Data) _file;

        public static IStorageFile Make(string name, byte[] data)
        {
            var file = Create<IStorageFile, DroppedFile>();
            ((DroppedFile)(object)file)._file = (name, data);
            return file;
        }

        protected override object? Invoke(MethodInfo? method, object?[]? arguments) => method?.Name switch
        {
            "get_Name" => _file.Name, "get_Path" => new Uri("file:///C:/" + _file.Name), nameof(IStorageFile.OpenReadAsync) => Task.FromResult<Stream>(new MemoryStream(_file.Data)), _ => null
        };
    }
}
