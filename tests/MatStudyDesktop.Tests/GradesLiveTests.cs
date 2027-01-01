using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

/// <summary>Every call of grades, averages and the degree against a real MatStudy; the grades belong to a subject that is made for them.</summary>
public sealed class GradesLiveTests : LiveTest
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    private static async Task WithSubjectAsync(Study study, string? target, Func<Subject, Task> work)
    {
        var subject = await study.SaveSubjectAsync(null, new SubjectInput(study.Term!.Id, "Noten (Test)", null, study.Colors[0], null, null, null, null, 1, true, target, study.IsUniversity ? 5 : null, study.IsUniversity ? 3 : null));
        try { await work(subject); }
        finally { await study.DeleteSubjectAsync(subject.Id); }
    }

    private static GradeInput Input(Subject subject, string value, long? category, decimal weight = 1) => new(subject.Id, category, value, weight, true, false, "Test", Today, null, null);

    [LiveFact]
    public Task Grades_of_a_school_are_saved_and_averaged() => Run(study => WithSubjectAsync(study, "2", async subject =>
    {
        var categories = await study.SaveCategoriesAsync(subject.Id, [new CategoryInput(subject.Categories[0].Id, "Schriftlich", 2), new CategoryInput(subject.Categories[1].Id, "Mündlich", 1)]);
        Assert.Equal([2m, 1m], categories.Select(category => category.Weight));
        var made = await study.SaveGradeAsync(null, Input(subject, "2+", categories[0].Id, 2));
        Assert.Equal(("2+", 1.75m, 2m), (made.Value, made.Number, made.Weight));
        await study.SaveGradeAsync(null, Input(subject, "3", categories[1].Id));
        var all = await study.AskAsync(study.SubjectGrades(subject.Id));
        Assert.Equal((2, "2", 2), (all.Summary.Count, all.Summary.Target, all.Grades.Count));
        Assert.NotNull(all.Summary.Average);
        Assert.Equal(["Schriftlich", "Mündlich"], all.Categories.Select(category => category.Name));
        Assert.Contains((await study.AskAsync(study.Grades())).Subjects, one => one.Subject.Id == subject.Id && one.Average == all.Summary.Average);

        var need = await study.AskAsync(study.Need(subject.Id, 1, categories[0].Id));
        Assert.True(need is { Kind: NeedKind.Need, Value: not null } or { Kind: NeedKind.AlreadySafe });
        Assert.Equal(NeedKind.OutOfReach, (await study.AskAsync(study.Need(subject.Id, 0.1m, categories[1].Id, "1"))).Kind);
        Assert.Equal(NeedKind.AlreadySafe, (await study.AskAsync(study.Need(subject.Id, 1, categories[1].Id, "6"))).Kind);
        var refused = await Assert.ThrowsAsync<StudyException>(() => study.AskAsync(study.Need(subject.Id, 1, categories[0].Id, "gut")));
        Assert.Equal("target", refused.Field);

        refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveGradeAsync(made.Id, Input(subject, "sehr gut", categories[0].Id)));
        Assert.Equal("value", refused.Field);
        refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveGradeAsync(made.Id, Input(subject, "2", categories[0].Id, 5000)));
        Assert.Equal("weight", refused.Field);
        var changed = await study.SaveGradeAsync(made.Id, Input(subject, "2-3", categories[0].Id) with { Notes = "knapp", Counts = false });
        Assert.Equal(("knapp", false), (changed.Notes, changed.Counts));
        await study.DeleteGradeAsync(made.Id);
        Assert.Single((await study.AskAsync(study.SubjectGrades(subject.Id))).Grades);

        // The grades of a part that is gone lose it.
        await study.SaveCategoriesAsync(subject.Id, [new CategoryInput(categories[0].Id, "Schriftlich", 1)]);
        Assert.Null((await study.AskAsync(study.SubjectGrades(subject.Id))).Grades[0].Category);
        refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveCategoriesAsync(subject.Id, [new CategoryInput(null, "", 1)]));
        Assert.Equal("categories", refused.Field);
    }));

    [LiveFact]
    public Task A_grade_belongs_to_an_exam_of_the_term() => Run(async study =>
    {
        // What the form of a grade asks for, from the first day of the term until today.
        var exams = await study.AskAsync(study.Exams(study.Term!.Start, Today));
        Assert.All(exams, exam => Assert.InRange(exam.Date, study.Term.Start, Today));
        if (exams.Find(exam => exam.Subject?.Id is not null) is not { } exam) return;
        var subject = await study.AskAsync(study.Subject(exam.Subject!.Id!.Value));
        var made = await study.SaveGradeAsync(null, Input(subject, "2", subject.Categories.FirstOrDefault()?.Id) with { Exam = exam.Id });
        await study.DeleteGradeAsync(made.Id);
        Assert.Equal(exam.Id, made.Exam);
    });

    [LiveFact]
    public Task A_module_is_passed_or_failed() => Run(study => WithSubjectAsync(study, "1,7", async subject =>
    {
        Assert.Empty(subject.Categories);
        var failed = await study.SaveGradeAsync(null, Input(subject, "nicht bestanden", null) with { IsAttempt = true });
        Assert.Equal(("failed", null, true), (failed.Value, failed.Number, failed.IsAttempt));
        var summary = (await study.AskAsync(study.SubjectGrades(subject.Id))).Summary;
        Assert.Equal((ModuleState.Failed, 1, 3), (summary.State, summary.Attempts, summary.MaxAttempts));
        Assert.Equal(NeedKind.Need, (await study.AskAsync(study.Need(subject.Id))).Kind);
        await study.SaveGradeAsync(null, Input(subject, "1.7", null) with { IsAttempt = true });
        summary = (await study.AskAsync(study.SubjectGrades(subject.Id))).Summary;
        Assert.Equal((ModuleState.Passed, "1,7", true), (summary.State, summary.Final?.Replace('.', ','), summary.Reached));
    }), "MATSTUDY_STUDENT_TOKEN");

    [LiveFact]
    public Task The_goal_of_the_degree_is_changed_and_put_back() => Run(async study =>
    {
        var before = await study.AskAsync(study.Degree());
        Assert.True(before.Earned > 0);
        var changed = await study.SaveDegreeAsync(new DegreeInput(210, "1,5", 2, true));
        try { Assert.Equal((210, "1,5", 2, true), (changed.Goal, changed.Target?.Replace('.', ','), changed.Decimals, changed.Rounds)); }
        finally { await study.SaveDegreeAsync(new DegreeInput(before.Goal, before.Target, before.Decimals, before.Rounds)); }
        var refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveDegreeAsync(new DegreeInput(0, null, 1, false)));
        Assert.Equal("goal", refused.Field);
        Assert.Equal(before, await study.AskAsync(study.Degree()));
    }, "MATSTUDY_STUDENT_TOKEN");

    [LiveFact]
    public Task A_pupil_has_no_degree() => Run(async study => Assert.True((await Assert.ThrowsAsync<StudyException>(() => study.AskAsync(study.Degree()))).IsMissing));
}
