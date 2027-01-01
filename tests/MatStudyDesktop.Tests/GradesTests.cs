using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.VisualTree;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Pages;

namespace MatStudyDesktop.Tests;

/// <summary>Grades, averages and the degree in the window.</summary>
public sealed class GradesTests : WindowTest
{
    private static long IdOf(MainWindow window, FakeStudy server, string name) => server.Rows("subjects").First(row => row.Id("term") == window.Core.Study.Term!.Id && row.Text("name") == name).Id("id")!.Value;

    private static async Task WalkAsync(MainWindow window, FakeStudy server, string prefix, bool isStudent)
    {
        window.Go(Place.Grades);
        await Until(() => window.GetVisualDescendants().OfType<CardGrid>().Any());
        if (isStudent) await Until(() => window.GetVisualDescendants().OfType<ProgressBar>().Any());
        await Picture(window, prefix + "-grades");
        var study = window.Core.Study;
        var averages = (await study.AskAsync(study.Grades())).Subjects;
        foreach (var (name, item) in new[] { ("target", averages.First(one => one.Target is not null)), ("most", averages.MaxBy(one => one.Count)!), ("none", averages.First(one => one.Count == 0)) })
        {
            window.Open(Place.Grades, () => new SubjectGradesPage(window, item.Subject.Id!.Value, () => window.Go(Place.Grades)));
            await Until(() => Texts(window).Contains(item.Subject.Name));
            await Picture(window, $"{prefix}-subject-{name}");
        }
        var subject = await study.AskAsync(study.Subject(averages.MaxBy(one => one.Count)!.Subject.Id!.Value));
        var grades = await study.AskAsync(study.SubjectGrades(subject.Id));
        window.Open(Place.Grades, () => new GradeForm(window, grades.Grades[0], null, null, () => { }));
        await HasAsync(window, T("Notizen", "Notes"));
        await Picture(window, prefix + "-grade");
        window.Open(Place.Grades, () => new GradeForm(window, null, subject.Id, null, () => { }));
        await HasAsync(window, T("Notizen", "Notes"));
        await Picture(window, prefix + "-grade-new");
        window.Open(Place.Grades, () => new WeightsPage(window, subject, () => { }));
        await Picture(window, prefix + "-weights");
        if (!isStudent) return;
        window.Open(Place.Grades, () => new DegreePage(window, () => { }));
        await HasAsync(window, T("Wunschnote", "Target grade"));
        await Picture(window, prefix + "-degree");
    }

    private static string T(string german, string english) => MatLanguage.T(german, english);

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Every_page_of_a_pupil_opens(string language) => Run(language, async (place, _, window) =>
    {
        await WalkAsync(window, place.Server, "60", false);
        Narrow(window);
        await WalkAsync(window, place.Server, "61-narrow", false);
    });

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Every_page_of_a_student_opens(string language) => Run(language, async (place, _, window) =>
    {
        await WalkAsync(window, place.Server, "62-uni", true);
        Narrow(window);
        await WalkAsync(window, place.Server, "63-uni-narrow", true);
    }, isStudent: true);

    [Fact]
    public Task Averages_are_shown_as_the_server_writes_them() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Grades);
        var all = await app.Study.AskAsync(app.Study.Grades());
        await Says(window, [all.Average!, .. all.Subjects.Select(subject => subject.Average).OfType<string>()]);
        var maths = all.Subjects.First(subject => subject.Subject.Name == "Mathe");
        window.Open(Place.Grades, () => new SubjectGradesPage(window, maths.Subject.Id!.Value, () => window.Go(Place.Grades)));
        await Says(window, maths.Average!, "2-", "2", "1-", "Schriftlich", "Mündlich", "zählt 2×");
        // It has a target: what is needed is asked at once.
        await Until(() => Texts(window).Any(text => text is "Du brauchst mindestens" or "Jede Note reicht" or "Mit einer Note nicht zu schaffen"));
        Assert.Contains(place.Server.Asked, call => call.Path.StartsWith($"subjects/{maths.Subject.Id}/need", StringComparison.Ordinal));
    });

    [Fact]
    public Task A_grade_is_entered_changed_and_deleted() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Grades);
        await Says(window, "Mathe");
        window.Current!.New();
        await HasAsync(window, "Note");
        FormBox(window, "Note").Text = "2+";
        await PressAsync(window, "Speichern");
        await Until(() => FormField(window, "Fach").Error == "Bitte wähle etwas aus der Liste.");

        var maths = IdOf(window, place.Server, "Mathe");
        window.Open(Place.Grades, () => new SubjectGradesPage(window, maths, () => window.Go(Place.Grades)));
        await Says(window, "Mathe");
        window.Current!.New();
        await HasAsync(window, "Note");
        FormBox(window, "Note").Text = "sehr gut";
        await PressAsync(window, "Speichern");
        await Until(() => FormField(window, "Note").Error == "1 bis 6, auch 2+, 2- oder 2-3");
        Assert.Null(FormField(window, "Note").Hint);
        await Picture(window, "64-refused");
        FormBox(window, "Note").Text = "2+";
        Assert.Equal((null, "1 bis 6, auch 2+, 2- oder 2-3"), (FormField(window, "Note").Error, FormField(window, "Note").Hint));
        FormBox(window, "Wofür").Text = "Kopfrechnen";
        FormBox(window, "Gewicht").Text = "0,5";
        await PressAsync(window, "Speichern");
        await Says(window, "Kopfrechnen", "2+");
        var made = place.Server.Rows("grades").Find(row => row.Text("title") == "Kopfrechnen")!;
        Assert.Equal((maths, 0.5m, 1.75m, "2027-01-14"), (made.Id("subject")!.Value, made.Number("weight")!.Value, made.Number("number")!.Value, made.Text("date")));

        await PressAsync(window, "2+: Kopfrechnen, Do, 14. Januar, Schriftlich, zählt 0,5×");
        await HasAsync(window, "Note");
        Assert.Equal("2+", FormBox(window, "Note").Text);
        await PressAsync(window, "Note löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is SubjectGradesPage);
        await Until(() => !Texts(window).Contains("Kopfrechnen"));
        Assert.DoesNotContain(made, place.Server.Rows("grades"));
    });

    [Fact]
    public Task The_grade_of_an_exam_begins_with_what_is_known() => Run("de", async (place, app, window) =>
    {
        var maths = IdOf(window, place.Server, "Mathe");
        var exam = new Exam(777, new SubjectName(maths, "Mathe", "Ma", "#000000"), "Gleichungen", ExamKind.Written, FakeStudy.Today.AddDays(-3), null, null, null, null, [], null, null, false, null, null, true);
        window.Open(Place.Exams, () => new GradeForm(window, null, null, exam, () => window.Go(Place.Grades)));
        await HasAsync(window, "Note");
        Assert.Equal("Gleichungen", FormBox(window, "Wofür").Text);
        FormBox(window, "Note").Text = "3-4";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is GradesPage);
        var made = place.Server.Rows("grades")[^1];
        Assert.Equal((maths, 777L, "2027-01-11", 3.5m), (made.Id("subject")!.Value, made.Id("exam")!.Value, made.Text("date"), made.Number("number")!.Value));
    });

    [Fact]
    public Task An_exam_of_an_earlier_term_gets_its_grade_there() => Run("de", async (place, app, window) =>
    {
        var subject = place.Server.Rows("subjects").Find(row => row.Text("name") == "Astronomie")!;
        var exam = new Exam(777, new SubjectName(subject.Id("id"), "Astronomie", "As", "#000000"), "Planeten", ExamKind.Written, new(2026, 7, 20), null, null, null, null, [], null, null, false, null, null, true);
        window.Open(Place.Exams, () => new GradeForm(window, null, null, exam, () => window.Go(Place.Grades)));
        await HasAsync(window, "Note");
        Assert.Equal(("Astronomie", "0 bis 15 Punkte"), (((ComboBox)FormField(window, "Fach").Content!).SelectedItem, FormField(window, "Note").Hint));
        await Picture(window, "69-earlier-term");
        FormBox(window, "Note").Text = "12";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is GradesPage);
        Assert.Equal((subject.Id("id"), 777L), (place.Server.Rows("grades")[^1].Id("subject"), place.Server.Rows("grades")[^1].Id("exam")));
    }, before: server => server.AddEarlierTerm());

    [Fact]
    public Task Of_two_questions_what_is_needed_the_last_one_is_answered() => Run("de", async (place, _, window) =>
    {
        window.Open(Place.Grades, () => new SubjectGradesPage(window, IdOf(window, place.Server, "Mathe"), () => { }));
        await HasAsync(window, "Wunschnote");
        var silence = new TaskCompletionSource();
        place.Server.Silence = silence.Task;
        (FormBox(window, "Wunschnote").Text, FormBox(window, "Gewicht").Text) = ("1", "0,1");
        await PressAsync(window, "Berechnen");
        place.Server.Silence = Task.CompletedTask;
        FormBox(window, "Wunschnote").Text = "6";
        await PressAsync(window, "Berechnen");
        await Says(window, "Jede Note reicht");
        silence.SetResult();
        await Until(() => place.Server.Asked.Any(call => call.Path.Contains("target=1", StringComparison.Ordinal)));
        await Shot(window, "65-need-two");
        await Says(window, "Jede Note reicht");
    });

    [Fact]
    public Task What_is_needed_is_answered_by_the_server() => Run("de", async (place, app, window) =>
    {
        var maths = IdOf(window, place.Server, "Mathe");
        window.Open(Place.Grades, () => new SubjectGradesPage(window, maths, () => window.Go(Place.Grades)));
        await HasAsync(window, "Wunschnote");
        FormBox(window, "Wunschnote").Text = "1";
        FormBox(window, "Gewicht").Text = "0,1";
        await PressAsync(window, "Berechnen");
        await Says(window, "Mit einer Note nicht zu schaffen");
        await Picture(window, "65-need-out-of-reach");
        FormBox(window, "Wunschnote").Text = "6";
        await PressAsync(window, "Berechnen");
        await Says(window, "Jede Note reicht");
        FormBox(window, "Gewicht").Text = "viel";
        await PressAsync(window, "Berechnen");
        await Until(() => FormField(window, "Gewicht").Error == "Bitte eine Zahl eingeben.");
        FormBox(window, "Gewicht").Text = "1";
        FormBox(window, "Wunschnote").Text = "gut";
        await PressAsync(window, "Berechnen");
        await Until(() => FormField(window, "Wunschnote").Error is not null);
        FormBox(window, "Wunschnote").Text = "";
        await PressAsync(window, "Berechnen");
        await Until(() => FormField(window, "Wunschnote").Error == "Bitte ausfüllen.");
        Assert.Contains(place.Server.Asked, call => call.Path.StartsWith($"subjects/{maths}/need", StringComparison.Ordinal) && call.Path.Contains("weight=0.1", StringComparison.Ordinal));
    });

    [Fact]
    public Task Weights_and_the_target_are_saved_together() => Run("de", async (place, app, window) =>
    {
        var subject = await app.Study.AskAsync(app.Study.Subject(IdOf(window, place.Server, "Mathe")));
        window.Open(Place.Grades, () => new WeightsPage(window, subject, () => window.Go(Place.Grades)));
        await PressAsync(window, "Bereich hinzufügen");
        List<TextBox> Named(string name) => [.. Boxes(window).Where(box => Name(box) == name)];
        await Until(() => Named("Bereich").Count == 3);
        Named("Gewicht")[2].Text = "0,5";
        await PressAsync(window, "Speichern");
        await Until(() => FormField(window, "Gewichte").Error is not null);
        Named("Bereich")[2].Text = "Projekt";
        FormBox(window, "Wunschnote").Text = "1";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is GradesPage);
        var saved = place.Server.Find("subjects", subject.Id)!;
        Assert.Equal(["Schriftlich", "Mündlich", "Projekt"], saved.Objects("categories").Select(part => part.Text("name")));
        Assert.Equal(("1", 0.5m, "Ma"), (saved.Text("target"), saved.Objects("categories")[2].Number("weight"), saved.Text("short")![..2]));
        Assert.Equal(subject.Categories.Select(part => (long?)part.Id), saved.Objects("categories").Take(2).Select(part => part.Id("id")));
    });

    [Fact]
    public Task Lena_sees_what_she_needs_for_her_degree() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Grades);
        await Says(window, "36", "von 180 ECTS", "33 laufen", "Bestanden");
        await PressAsync(window, "Ziel ändern");
        await HasAsync(window, "ECTS bis zum Abschluss");
        FormBox(window, "ECTS bis zum Abschluss").Text = "viele";
        await PressAsync(window, "Speichern");
        await Until(() => FormField(window, "ECTS bis zum Abschluss").Error == "Bitte eine Zahl eingeben.");
        FormBox(window, "ECTS bis zum Abschluss").Text = "210";
        await PressAsync(window, "Speichern");
        await Says(window, "von 210 ECTS");

        window.Current!.New();
        await HasAsync(window, "Note");
        FormBox(window, "Note").Text = "bestanden";
        window.GetVisualDescendants().OfType<Choice<long?>>().First().SelectedIndex = 1;
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is GradesPage);
        Assert.Equal(("passed", true), (place.Server.Rows("grades")[^1].Text("value"), place.Server.Rows("grades")[^1].Flag("isAttempt")));
    }, isStudent: true);

    [Fact]
    public Task Where_more_is_better_the_way_of_the_grades_is_drawn() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Grades, () => new SubjectGradesPage(window, IdOf(window, place.Server, "Mathe"), () => { }));
        await Until(() => window.GetVisualDescendants().OfType<MatChart>().Any());
        await Picture(window, "66-points");
    }, before: server =>
    {
        server.Rows("terms")[0]["scale"] = "points15";
        foreach (var subject in server.Rows("subjects")) subject["target"] = null;
        foreach (var (grade, points) in server.Rows("grades").Select((grade, at) => (grade, 6 + at * 3 % 9))) (grade["value"], grade["number"]) = (points.ToString(), points);
    });

    [Fact]
    public Task Without_grades_and_without_subjects_the_page_says_what_helps() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Grades);
        await Says(window, "Noch keine Noten");
        await Picture(window, "67-empty");
        place.Server.Rows("subjects").Clear();
        await window.Current!.LoadAsync();
        await Says(window, "Noch keine Fächer");
        await PressAsync(window, "Neues Fach");
        Assert.IsType<SubjectForm>(window.Current);
    }, before: server => server.Rows("grades").Clear());

    [Fact]
    public Task A_student_without_grades_sees_the_modules_and_the_degree() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Grades);
        await Says(window, "noch keine Note", "Ziel setzen");
        await Picture(window, "68-uni-empty");
    }, isStudent: true, before: server =>
    {
        server.Rows("grades").Clear();
        server.Degree = server.Degree!.With(new JsonObject { ["goal"] = null, ["target"] = null });
    });
}
