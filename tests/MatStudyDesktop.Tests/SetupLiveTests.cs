using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

/// <summary>Every call of the first start, terms, subjects and days off against a real MatStudy.</summary>
public sealed class SetupLiveTests : LiveTest
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);
    private static TermInput As(Term term) => new(term.Name, term.Start, term.End, term.LecturesFrom, term.LecturesTo, term.Scale, term.Tendency, term.Weeks, term.SkipFree, null);

    [LiveFact]
    public Task Who_has_started_does_not_start_again() => Run(async study =>
    {
        var usual = UsualTerm.Of(StudyKind.School, Today);
        var refused = await Assert.ThrowsAsync<StudyException>(() => study.StartAsync(StudyKind.School, new TermInput(usual.Name, usual.Start, usual.End, null, null, "de16", 0.25m, 1, true, null), ["Mathe"]));
        Assert.NotEmpty(refused.Message);
        Assert.False(refused.IsSignedOut);
    });

    [LiveFact]
    public Task The_kind_and_the_notifications_are_changed_and_put_back() => Run(async study =>
    {
        Assert.Equal(StudyKind.School, study.Me!.Kind);
        await study.SaveKindAsync(StudyKind.University);
        try { Assert.True(study.IsUniversity); }
        finally { await study.SaveKindAsync(StudyKind.School); }
        Assert.False(study.IsUniversity);
        var before = study.Me.Notifications;
        await study.SaveNotificationsAsync(new Notifications(new TimeOnly(18, 30), !before.Reminders, before.Groups, before.Cards));
        try { Assert.Equal((new TimeOnly(18, 30), !before.Reminders), (study.Me.Notifications.Evening, study.Me.Notifications.Reminders)); }
        finally { await study.SaveNotificationsAsync(before); }
        Assert.Equal(before, study.Me.Notifications);
    });

    [LiveFact]
    public Task A_term_is_made_changed_shown_and_deleted() => Run(async study =>
    {
        var before = study.Term!;
        var terms = await study.AskAsync(study.Terms());
        Assert.Equal(study.Me!.Terms.Select(term => term.Id), terms.Select(term => term.Id));
        var usual = UsualTerm.Next(StudyKind.School, terms.Max(term => term.End), Today);
        var made = await study.SaveTermAsync(null, new TermInput(usual.Name, usual.Start, usual.End, null, null, "de16", 0.25m, 2, true, 2, before.Id));
        try
        {
            Assert.Equal((usual.Name, usual.Start, usual.End, 2), (made.Name, made.Start, made.End, made.Weeks));
            Assert.Contains(study.Me.Terms, term => term.Id == made.Id);
            // Its subjects came along, its grades did not.
            var copied = await study.AskAsync(study.Subjects(made.Id));
            Assert.Equal((await study.AskAsync(study.Subjects(before.Id))).Select(subject => subject.Name), copied.Select(subject => subject.Name));
            Assert.All((await study.AskAsync(study.Grades(made.Id))).Subjects, subject => Assert.Equal(0, subject.Count));

            var refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveTermAsync(made.Id, As(made) with { End = made.Start.AddDays(-1) }));
            Assert.Equal("end", refused.Field);
            refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveTermAsync(made.Id, As(made) with { Name = "" }));
            Assert.Equal("name", refused.Field);
            Assert.Equal("ch61", (await study.SaveTermAsync(made.Id, As(made) with { Scale = "ch61", Weeks = 3 })).Scale);
            // With grades the scale stays.
            refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveTermAsync(before.Id, As(before) with { Scale = "points15" }));
            Assert.Equal("scale", refused.Field);

            await study.ChooseTermAsync(made.Id);
            Assert.Equal(made.Id, study.Term!.Id);
            // While the last one has not begun there is no next one.
            await Assert.ThrowsAsync<StudyException>(() => study.NextTermAsync());
        }
        finally { await study.DeleteTermAsync(made.Id); }
        if (study.Term!.Id != before.Id) await study.ChooseTermAsync(before.Id);
        Assert.Equal(before.Id, study.Term.Id);
    });

    [LiveFact]
    public Task The_letter_of_the_week_is_set_and_put_back() => Run(async study =>
    {
        var before = study.Term!;
        var other = before.Weeks > 1 && before.ThisWeek == 1 ? 2 : 1;
        var changed = await study.SaveTermAsync(before.Id, As(before) with { Weeks = Math.Max(2, before.Weeks), ThisWeek = other });
        try { Assert.Equal(other, changed.ThisWeek); }
        finally { await study.SaveTermAsync(before.Id, As(before) with { ThisWeek = before.ThisWeek }); }
        Assert.Equal((before.Weeks, before.ThisWeek), (study.Term!.Weeks, study.Term.ThisWeek));
    });

    [LiveFact]
    public Task The_next_term_follows_the_last_one() => Run(async study =>
    {
        var before = study.Term!;
        var last = study.Me!.Terms[^1];
        Assert.True(last.Start <= Today);
        var made = await study.NextTermAsync();
        try
        {
            Assert.True(made.Start > last.Start);
            // The form proposes the same.
            var usual = UsualTerm.Next(study.Me.Kind!.Value, last.End, Today);
            Assert.Equal((usual.Start, usual.End), (made.Start, made.End));
        }
        finally { await study.DeleteTermAsync(made.Id); }
        if (study.Term!.Id != before.Id) await study.ChooseTermAsync(before.Id);
    });

    [LiveFact]
    public Task A_subject_is_made_changed_and_deleted() => Run(async study =>
    {
        var input = new SubjectInput(study.Term!.Id, "Astronomie (Test)", null, study.Colors[2], "Frau Stern", "Dach", "Fernglas", study.ShareGroups.FirstOrDefault()?.Id, 1.5m, true, "2+", null, null);
        var made = await study.SaveSubjectAsync(null, input);
        try
        {
            Assert.Equal((input.Name, input.Teacher, input.Room, input.Factor, input.Target, input.Group), (made.Name, made.Teacher, made.Room, made.Factor, made.Target, made.Group));
            Assert.NotEmpty(made.Short);
            Assert.Equal(2, made.Categories.Count);
            var refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveSubjectAsync(made.Id, input with { Name = "" }));
            Assert.Equal("name", refused.Field);
            refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveSubjectAsync(made.Id, input with { Target = "sehr gut" }));
            Assert.Equal("target", refused.Field);
            refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveSubjectAsync(made.Id, input with { Factor = 1000 }));
            Assert.Equal("factor", refused.Field);
            await study.SaveSubjectAsync(made.Id, input with { Short = "As", Target = null, Counts = false });
            var now = await study.AskAsync(study.Subject(made.Id));
            Assert.Equal(("As", null, false), (now.Short, now.Target, now.Counts));
            Assert.Contains(await study.AskAsync(study.Subjects()), subject => subject.Id == made.Id);
        }
        finally { await study.DeleteSubjectAsync(made.Id); }
        Assert.True((await Assert.ThrowsAsync<StudyException>(() => study.AskAsync(study.Subject(made.Id)))).IsMissing);
    });

    [LiveFact]
    public Task Days_off_are_added_changed_and_deleted() => Run(async study =>
    {
        var day = Today.AddDays(200);
        var made = await study.SaveFreeAsync(null, new FreeInput("Testtag", day, null));
        try
        {
            Assert.Equal((day, day), (made.Start, made.End));
            Assert.Contains(await study.AskAsync(study.Free()), free => free.Id == made.Id);
            Assert.DoesNotContain(await study.AskAsync(study.Free(past: true)), free => free.Id == made.Id);
            var refused = await Assert.ThrowsAsync<StudyException>(() => study.SaveFreeAsync(made.Id, new FreeInput("Testtag", day, day.AddDays(-1))));
            Assert.Equal("end", refused.Field);
            var changed = await study.SaveFreeAsync(made.Id, new FreeInput("Testtage", Today.AddDays(-30), Today.AddDays(-29)));
            Assert.Equal("Testtage", changed.Name);
            Assert.Contains(await study.AskAsync(study.Free(past: true)), free => free.Id == made.Id);
        }
        finally { await study.DeleteFreeAsync(made.Id); }
        Assert.DoesNotContain(await study.AskAsync(study.Free(past: true)), free => free.Id == made.Id);
    });
}
