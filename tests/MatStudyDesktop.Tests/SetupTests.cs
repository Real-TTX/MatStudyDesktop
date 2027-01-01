using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Pages;

namespace MatStudyDesktop.Tests;

/// <summary>The first start, terms, subjects and days off in the window.</summary>
public sealed class SetupTests : WindowTest
{
    private static string? Error(Window window, string label) => FormField(window, label).Error;

    private static async Task ClickChipAsync(Window window, string name)
    {
        await Until(() => window.GetVisualDescendants().OfType<Chip>().Any(chip => Name(chip) == name));
        var chip = window.GetVisualDescendants().OfType<Chip>().First(one => Name(one) == name);
        chip.IsChecked = chip.IsChecked != true;
        chip.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    private static async Task WalkAsync(MainWindow window, string prefix)
    {
        async Task Page(string name, Func<Page> make)
        {
            window.Open(Place.Subjects, make);
            await Picture(window, $"{prefix}-{name}");
        }
        var terms = window.Core.Study.Me!.Terms;
        window.Go(Place.Subjects);
        await Until(() => window.GetVisualDescendants().OfType<CardGrid>().Any());
        await Picture(window, prefix + "-subjects");
        var subject = await window.Core.Study.AskAsync(window.Core.Study.Subjects());
        await Page("subject", () => new SubjectForm(window, subject[0], () => window.Go(Place.Subjects)));
        await Page("subject-new", () => new SubjectForm(window, null, () => window.Go(Place.Subjects)));
        await Page("terms", () => new TermsPage(window, () => window.Go(Place.Subjects)));
        await Page("term", () => new TermForm(window, window.Core.Study.Term, () => window.Go(Place.Subjects)));
        await Page("term-new", () => new TermForm(window, null, () => window.Go(Place.Subjects)));
        await Page("free", () => new FreeDaysPage(window, () => window.Go(Place.Subjects)));
        var free = await window.Core.Study.AskAsync(window.Core.Study.Free());
        await Page("free-edit", () => new FreeDaysForm(window, free.FirstOrDefault(), () => window.Go(Place.Subjects)));
        Assert.NotEmpty(terms);
    }

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Every_page_of_a_pupil_opens(string language) => Run(language, async (_, _, window) =>
    {
        await WalkAsync(window, "50");
        Narrow(window);
        await WalkAsync(window, "51-narrow");
    });

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Every_page_of_a_student_opens(string language) => Run(language, async (_, _, window) =>
    {
        await WalkAsync(window, "52-uni");
        Narrow(window);
        await WalkAsync(window, "53-uni-narrow");
    }, isStudent: true);

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task The_start_asks_for_the_usual_term(string language) => Run(language, async (place, app, window) =>
    {
        await Until(() => window.Current is StartPage);
        await ClickChipAsync(window, language == "de" ? "Mathe" : "Maths");
        await HasAsync(window, "Name");
        Assert.Equal(language == "de" ? "1. Halbjahr 2026/27" : "1st term 2026/27", FormBox(window, "Name").Text);
        await Picture(window, "40-start");
        await ClickChipAsync(window, language == "de" ? "Studium" : "University");
        await HasAsync(window, language == "de" ? "Vorlesungen von" : "Lectures from");
        Assert.Equal(language == "de" ? "Wintersemester 2026/27" : "Winter semester 2026/27", FormBox(window, "Name").Text);
        await Picture(window, "41-start-uni");
        Narrow(window);
        await Picture(window, "42-start-uni-narrow");
        await ClickChipAsync(window, language == "de" ? "Schule" : "School");
        await Picture(window, "43-start-narrow");
    }, before: server => server.NotStarted());

    [Fact]
    public Task Who_starts_gets_a_term_and_the_ticked_subjects() => Run("de", async (place, app, window) =>
    {
        await Until(() => window.Current is StartPage);
        place.Server.Refuses = ("name", "Bitte dieses Feld ausfüllen.");
        await PressAsync(window, "Los geht’s");
        await Until(() => Error(window, "Name") == "Bitte dieses Feld ausfüllen.");
        place.Server.Refuses = null;
        await ClickChipAsync(window, "Mathe");
        await ClickChipAsync(window, "Sport");
        FormBox(window, "Weitere Fächer, eins pro Zeile").Text = "Astronomie\n\n Töpfern ";
        await PressAsync(window, "Los geht’s");
        await Until(() => window.Current is TodayPage);
        var body = JsonNode.Parse(place.Server.Asked.Last(call => call is { Method: "POST", Path: "start" }).Body)!.AsObject();
        Assert.Equal(["Mathe", "Sport", "Astronomie", "Töpfern"], body["subjects"]!.AsArray().Select(name => name!.GetValue<string>()));
        Assert.Equal(("school", "de16", "2026-08-01", "2027-01-31"), (body.Text("kind"), body["term"]!.AsObject().Text("scale"), body["term"]!.AsObject().Text("start"), body["term"]!.AsObject().Text("end")));
        await Until(() => window.Said[0] == "1. Halbjahr 2026/27");
        window.Go(Place.Subjects);
        await Says(window, "Mathe", "Töpfern");
    }, before: server => server.NotStarted());

    [Fact]
    public Task A_subject_is_made_changed_and_deleted() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Subjects);
        await Says(window, "Mathe", "Deutsch");
        window.Current!.New();
        await HasAsync(window, "Kürzel");
        await PressAsync(window, "Speichern");
        await Until(() => Error(window, "Name") is not null);
        FormBox(window, "Name").Text = "Astronomie";
        FormBox(window, "Gewicht").Text = "viel";
        await PressAsync(window, "Speichern");
        await Until(() => Error(window, "Gewicht") == "Bitte eine Zahl eingeben.");
        await Picture(window, "54-refused");
        FormBox(window, "Gewicht").Text = "1,5";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is SubjectsPage);
        await Says(window, "Astronomie");
        var made = place.Server.Rows("subjects").Find(row => row.Text("name") == "Astronomie")!;
        Assert.Equal(1.5m, made.Number("factor"));

        await PressAsync(window, "Astronomie");
        await HasAsync(window, "Gewicht");
        Assert.Equal("1,5", FormBox(window, "Gewicht").Text);
        FormBox(window, "Raum").Text = "Dach";
        await PressAsync(window, "Speichern");
        await PressAsync(window, "Astronomie, Dach");
        await HasAsync(window, "Gewicht");
        await PressAsync(window, "Fach löschen");
        await AnswerAsync(window, "Abbrechen");
        await PressAsync(window, "Fach löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is SubjectsPage);
        await Until(() => !Texts(window).Contains("Astronomie"));
        Assert.Null(place.Server.Find("subjects", made.Id("id")));
    });

    [Fact]
    public Task Without_subjects_and_days_off_the_page_says_what_helps() => Run("de", async (_, _, window) =>
    {
        window.Go(Place.Subjects);
        await Says(window, "Noch keine Fächer");
        await Picture(window, "55-subjects-empty");
        await PressAsync(window, "Neues Fach");
        Assert.IsType<SubjectForm>(window.Current);
        window.Open(Place.Subjects, () => new FreeDaysPage(window, () => { }));
        await Says(window, "Noch keine freien Tage");
        await Picture(window, "56-free-empty");
        await PressAsync(window, "Freie Tage eintragen");
        Assert.IsType<FreeDaysForm>(window.Current);
    }, before: server => server.Empty());

    [Fact]
    public Task The_next_term_takes_everything_over_and_another_one_can_be_shown() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Subjects, () => new TermsPage(window, () => window.Go(Place.Subjects)));
        await PressAsync(window, "Neues Halbjahr");
        await PressAsync(window, "Speichern");
        await Says(window, "2. Halbjahr 2026/27", "1. Halbjahr 9b");
        await Picture(window, "57-terms-two");
        await PressAsync(window, "2. Halbjahr 2026/27 ansehen");
        await Until(() => window.Said[0] == "2. Halbjahr 2026/27" && window.Current is SubjectsPage);
        await Says(window, "Mathe");

        // Only one of several can be deleted; the first one is shown again then.
        window.Open(Place.Subjects, () => new TermForm(window, app.Study.Term, () => window.Go(Place.Subjects)));
        await PressAsync(window, "Halbjahr löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Said[0] == "1. Halbjahr 9b");
        window.Open(Place.Subjects, () => new TermForm(window, app.Study.Term, () => window.Go(Place.Subjects)));
        await PressAsync(window, "Speichern");
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Button>(), button => Name(button) == "Halbjahr löschen");
    });

    [Fact]
    public Task The_weeks_of_a_term_are_changed_after_a_question() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Subjects, () => new TermForm(window, app.Study.Term, () => window.Go(Place.Subjects)));
        await Until(() => window.GetVisualDescendants().OfType<Choice<int>>().Any());
        // There are grades: the scale stays.
        Assert.False(window.GetVisualDescendants().OfType<Choice<string>>().First().IsEnabled);
        window.GetVisualDescendants().OfType<Choice<int?>>().First().Choose(1);
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is SubjectsPage);
        Assert.Equal(1, place.Server.Rows("terms")[0].Int("thisWeek"));

        place.Server.Rows("lessons")[0]["weeks"] = new JsonArray(1);
        window.Open(Place.Subjects, () => new TermForm(window, app.Study.Term, () => window.Go(Place.Subjects)));
        await Until(() => window.GetVisualDescendants().OfType<Choice<int>>().Any());
        window.GetVisualDescendants().OfType<Choice<int>>().First().Choose(1);
        await PressAsync(window, "Speichern");
        await AnswerAsync(window, "Abbrechen");
        Assert.IsType<TermForm>(window.Current);
        await PressAsync(window, "Speichern");
        await AnswerAsync(window, "Wochen trotzdem ändern");
        await Until(() => window.Current is SubjectsPage);
        Assert.Equal(1, place.Server.Rows("terms")[0].Int("weeks"));
        Assert.Null(app.Study.Term!.ThisWeek);
    });

    [Fact]
    public Task A_new_term_is_refused_at_its_field_and_then_made() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Subjects, () => new TermsPage(window, () => window.Go(Place.Subjects)));
        window.Current!.New();
        await Until(() => window.GetVisualDescendants().OfType<Choice<long?>>().Any());
        Assert.Equal("2. Halbjahr 2026/27", FormBox(window, "Name").Text);
        var end = (MatDateField)FormField(window, "Bis").Content!;
        var usual = end.Value;
        end.Show(new DateOnly(2026, 1, 1));
        await PressAsync(window, "Speichern");
        await Until(() => Error(window, "Bis") == "Das Ende muss nach dem Anfang liegen.");
        end.Show(usual);
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is TermsPage);
        await Says(window, "2. Halbjahr 2026/27");
        Assert.Contains(place.Server.Asked, call => call is { Method: "POST", Path: "terms" } && call.Body.Contains("\"copyFrom\":1", StringComparison.Ordinal));
    });

    [Fact]
    public Task School_becomes_university() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Subjects, () => new TermsPage(window, () => window.Go(Place.Subjects)));
        await ClickChipAsync(window, "Studium");
        await Says(window, "Semester", "Neues Semester");
        Assert.Equal("university", place.Server.Me.Text("kind"));
    });

    [Fact]
    public Task Days_off_are_added_changed_and_deleted() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Subjects, () => new FreeDaysPage(window, () => window.Go(Place.Subjects)));
        await Until(() => window.GetVisualDescendants().OfType<Chip>().Any());
        window.Current!.New();
        await PressAsync(window, "Speichern");
        await Until(() => Error(window, "Name") is not null);
        FormBox(window, "Name").Text = "Brückentag";
        await PressAsync(window, "Speichern und weiter");
        await Says(window, "Brückentag, Do, 14. Januar ist eingetragen.");
        Assert.True(FormBox(window, "Name").Text is null or "");
        await Shot(window, "59-free-next");
        FormBox(window, "Name").Text = "Studientag";
        ((MatDateField)FormField(window, "Erster Tag").Content!).Show(new DateOnly(2027, 2, 1));
        await PressAsync(window, "Speichern");
        await Until(() => Error(window, "Letzter Tag") == "Der letzte Tag darf nicht vor dem ersten liegen.");
        ((MatDateField)FormField(window, "Letzter Tag").Content!).Show(new DateOnly(2027, 2, 1));
        await PressAsync(window, "Speichern");
        await Says(window, "Brückentag", "Studientag");
        await PressAsync(window, "Studientag, Mo, 1. Februar");
        await PressAsync(window, "Freie Tage löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is FreeDaysPage && !Texts(window).Contains("Studientag"));
        await Until(() => Texts(window).Contains("Brückentag"));
        await ClickChipAsync(window, "Vergangene");
        await Until(() => !Texts(window).Contains("Brückentag"));
        Assert.Contains(place.Server.Asked, call => call is { Method: "GET" } && call.Path.StartsWith("free", StringComparison.Ordinal));
        await Picture(window, "58-free-past");
    });

    [Fact]
    public Task Days_off_are_saved_once_and_what_is_typed_meanwhile_stays() => Run("de", async (place, _, window) =>
    {
        window.Open(Place.Subjects, () => new FreeDaysForm(window, null, () => { }));
        await HasAsync(window, "Name");
        FormBox(window, "Name").Text = "Brückentag";
        var silence = new TaskCompletionSource();
        place.Server.Silence = silence.Task;
        await PressAsync(window, "Speichern und weiter");
        Assert.False((await FindAsync<Button>(window, "Speichern und weiter")).IsEnabled);
        FormBox(window, "Name").Text = "Studientag";
        silence.SetResult();
        await Says(window, "Brückentag, Do, 14. Januar ist eingetragen.");
        Assert.Equal("Studientag", FormBox(window, "Name").Text);
    });

    [Fact]
    public Task Who_only_reads_in_every_group_is_not_asked_with_whom_to_share() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Subjects, () => new SubjectForm(window, null, () => { }));
        await HasAsync(window, "Kürzel");
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<MatFormField>(), field => field.Label == "Teilen mit");
    }, before: server =>
    {
        foreach (var group in server.Groups) (group["role"], group["canShare"]) = ("reader", false);
        foreach (var subject in server.Rows("subjects")) subject["group"] = null;
    });

    [Theory]
    [InlineData(StudyKind.School, "2027-01-14", "1. Halbjahr 2026/27", "2026-08-01", "2027-01-31")]
    [InlineData(StudyKind.School, "2027-02-01", "2. Halbjahr 2026/27", "2027-02-01", "2027-07-31")]
    [InlineData(StudyKind.University, "2027-04-01", "Sommersemester 2027", "2027-04-01", "2027-09-30")]
    [InlineData(StudyKind.University, "2027-03-31", "Wintersemester 2026/27", "2026-10-01", "2027-03-31")]
    internal void A_term_is_proposed_as_it_usually_is(StudyKind kind, string day, string name, string start, string end)
    {
        Core.Infrastructure.CoreLanguage.IsGerman = true;
        var term = UsualTerm.Of(kind, DateOnly.Parse(day));
        Assert.Equal((name, DateOnly.Parse(start), DateOnly.Parse(end)), (term.Name, term.Start, term.End));
        Assert.Equal(kind == StudyKind.University, term.LecturesFrom is not null);
    }

    [Fact]
    public void The_next_term_begins_after_the_last_one()
    {
        // It ended a little early: the rest of it is not a term of its own.
        var next = UsualTerm.Next(StudyKind.School, new DateOnly(2027, 1, 22), FakeStudy.Today);
        Assert.Equal((2, new DateOnly(2027, 2, 1)), (next.Half, next.Start));
        next = UsualTerm.Next(StudyKind.School, new DateOnly(2027, 2, 5), FakeStudy.Today);
        Assert.Equal((2, new DateOnly(2027, 2, 6)), (next.Half, next.Start));
        // After a long break it is the one of today.
        Assert.Equal(2026, UsualTerm.Next(StudyKind.School, new DateOnly(2024, 1, 31), FakeStudy.Today).Year);
        next = UsualTerm.Next(StudyKind.University, new DateOnly(2027, 4, 23), FakeStudy.Today);
        Assert.Equal((new DateOnly(2027, 4, 24), new DateOnly(2027, 4, 24)), (next.Start, next.LecturesFrom));
    }
}
