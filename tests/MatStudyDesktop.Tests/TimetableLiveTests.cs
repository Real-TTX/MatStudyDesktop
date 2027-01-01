using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

/// <summary>The timetable against a real MatStudy: every call of Study.Timetable.cs.</summary>
public sealed class TimetableLiveTests : LiveTest
{
    private static readonly DateOnly Now = DateOnly.FromDateTime(DateTime.Now);
    private static TimeOnly At(int hour, int minute = 0) => new(hour, minute);

    private static async Task<List<Slot>> On(Study study, DateOnly day) => [.. (await study.AskAsync(study.Timetable(day, day))).Single().Lessons];

    /// <summary>A lesson that is still to come and takes place as planned.</summary>
    private static async Task<Slot> NormalAsync(Study study) =>
        (await study.AskAsync(study.Timetable(Now.AddDays(7), Now.AddDays(40)))).SelectMany(day => day.Lessons).First(slot => slot is { State: SlotState.Normal, Lesson: not null, Subject.Id: not null });

    private static async Task<string?> RefusedAsync(Func<Task> work) => (await Assert.ThrowsAsync<StudyException>(work)).Field;

    /// <summary>The next Saturday in two weeks: nobody has lessons then.</summary>
    private static DateOnly Saturday { get; } = Now.AddDays(14 + ((int)DayOfWeek.Saturday - (int)Now.DayOfWeek + 7) % 7);

    [LiveFact]
    public Task The_week_has_seven_days_with_lessons_and_letters() => Run(async study =>
    {
        var days = await study.AskAsync(study.Timetable(Now, Now.AddDays(61)));
        Assert.Equal(62, days.Count);
        Assert.Contains(days, day => day.Lessons.Count > 0);
        Assert.Contains(days, day => day.Week is "A" or "B");
        Assert.NotEmpty(await study.AskAsync(study.Lessons()));
        Assert.NotEmpty(await study.AskAsync(study.Periods()));
        await Assert.ThrowsAsync<StudyException>(() => study.AskAsync(study.Timetable(Now, Now.AddDays(62))));
    });

    [LiveFact]
    public Task A_lesson_is_entered_changed_from_a_day_on_and_deleted() => Run(async study =>
    {
        var subject = (await study.AskAsync(study.Subjects()))[0];
        var input = new LessonInput(subject.Id, null, 6, null, null, At(18), At(18, 45), [], "L 1", null, LessonKind.Lesson, null, null);
        Assert.Equal("end", await RefusedAsync(() => study.SaveLessonAsync(null, input with { End = At(17) })));
        Assert.Equal("weeks", await RefusedAsync(() => study.SaveLessonAsync(null, input with { Weeks = [9] })));
        var lesson = await study.SaveLessonAsync(null, input);
        long? later = null;
        try
        {
            Assert.Equal((6, At(18), "L 1"), (lesson.Weekday, lesson.Start, lesson.Room));
            Assert.Contains(await On(study, Saturday), slot => slot.Lesson == lesson.Id && slot.Room == "L 1");
            var changed = await study.SaveLessonAsync(lesson.Id, input with { Room = "L 2", FromDay = Saturday });
            later = changed.Id;
            Assert.NotEqual(lesson.Id, changed.Id);
            Assert.Contains(await On(study, Saturday), slot => slot.Lesson == changed.Id && slot.Room == "L 2");
            Assert.Contains(await On(study, Saturday.AddDays(-7)), slot => slot.Lesson == lesson.Id && slot.Room == "L 1");
            // From a day on: the days before stay.
            await study.DeleteLessonAsync(changed.Id, Saturday.AddDays(7));
            Assert.Contains(await On(study, Saturday), slot => slot.Lesson == changed.Id);
            Assert.DoesNotContain(await On(study, Saturday.AddDays(7)), slot => slot.Lesson == changed.Id);
        }
        finally
        {
            await study.DeleteLessonAsync(lesson.Id, null);
            if (later is { } id && id != lesson.Id) await study.DeleteLessonAsync(id, null);
        }
        Assert.DoesNotContain(await study.AskAsync(study.Lessons()), one => one.Id == lesson.Id || one.Id == later);
    });

    [LiveFact]
    public Task A_new_subject_comes_with_its_lesson() => Run(async study =>
    {
        var input = new LessonInput(null, "Probefach", 6, null, null, At(18), At(18, 45), [], null, null, LessonKind.Lesson, null, null);
        Assert.Equal("newSubject", await RefusedAsync(() => study.SaveLessonAsync(null, input with { NewSubject = " " })));
        var lesson = await study.SaveLessonAsync(null, input);
        try { Assert.Contains(await study.AskAsync(study.Subjects()), subject => subject.Id == lesson.Subject && subject.Name == "Probefach"); }
        finally
        {
            await study.DeleteLessonAsync(lesson.Id, null);
            await study.DeleteSubjectAsync(lesson.Subject);
        }
    });

    [LiveFact]
    public Task A_lesson_is_cancelled_changed_moved_and_planned_again() => Run(async study =>
    {
        var slot = await NormalAsync(study);
        var (lesson, day) = (slot.Lesson!.Value, slot.PlannedDate);
        var homework = await study.SaveHomeworkAsync(null, new HomeworkInput("Probe", slot.Subject.Id, false, day, null, null, null), [], []);
        long? change = null;
        async Task<Slot> NowAsync(SlotState state) => (await On(study, day)).Single(one => one.Lesson == lesson && one.State == state);
        try
        {
            var result = await study.ChangeLessonAsync(lesson, day, new ChangeInput(ChangeKind.Cancelled, null, null, null, null, null, null, null));
            change = result.Change.Id;
            Assert.True(result.HomeworkDue >= 1);
            Assert.Equal(change, (await NowAsync(SlotState.Cancelled)).Change);

            change = (await study.ChangeLessonAsync(lesson, day, new ChangeInput(ChangeKind.Changed, null, slot.Start, slot.End, null, "L 3", "Frau Probe", "Notiz"))).Change.Id;
            var changed = await NowAsync(SlotState.Changed);
            Assert.Equal(("L 3", "Frau Probe", "Notiz", true, true), (changed.Room, changed.Teacher, changed.Note, changed.RoomChanged, changed.TeacherChanged));

            change = (await study.ChangeLessonAsync(lesson, day, new ChangeInput(ChangeKind.Moved, Saturday, At(18), At(18, 45), null, null, null, null))).Change.Id;
            Assert.Equal(Saturday, (await NowAsync(SlotState.MovedAway)).OtherDate);
            var there = (await On(study, Saturday)).Single(one => one.Lesson == lesson);
            Assert.Equal((SlotState.MovedHere, day, At(18)), (there.State, there.PlannedDate, there.Start));
            Assert.Equal("newDate", await RefusedAsync(() => study.ChangeLessonAsync(lesson, day, new ChangeInput(ChangeKind.Moved, null, null, null, null, null, null, null))));
        }
        finally
        {
            if (change is { } id) await study.UndoChangeAsync(id);
            await study.DeleteHomeworkAsync(homework.Id);
        }
        Assert.Equal(slot.Room, (await NowAsync(SlotState.Normal)).Room);
    });

    [LiveFact]
    public Task An_extra_lesson_comes_changes_and_goes() => Run(async study =>
    {
        var subject = (await study.AskAsync(study.Subjects()))[0].Id;
        var input = new ExtraInput(Saturday, At(18), At(18, 45), subject, LessonKind.Lesson, "L 4", null, "Probe");
        Assert.Equal("end", await RefusedAsync(() => study.SaveExtraAsync(null, input with { End = At(17) })));
        var id = (await study.SaveExtraAsync(null, input)).Change.Id;
        try
        {
            Assert.Equal((SlotState.Extra, "L 4", "Probe"), (await On(study, Saturday)).Where(slot => slot.Change == id).Select(slot => (slot.State, slot.Room, slot.Note)).Single());
            Assert.Equal(id, (await study.SaveExtraAsync(id, input with { Date = Saturday.AddDays(1), Note = null })).Change.Id);
            Assert.DoesNotContain(await On(study, Saturday), slot => slot.Change == id);
            Assert.Null((await On(study, Saturday.AddDays(1))).Single(slot => slot.Change == id).Note);
        }
        finally { await study.UndoChangeAsync(id); }
        Assert.Empty(await On(study, Saturday.AddDays(1)));
    });

    [LiveFact]
    public Task The_times_are_saved_together_and_put_back() => Run(async study =>
    {
        var before = await study.AskAsync(study.Periods());
        Assert.Equal("periods", await RefusedAsync(() => study.SavePeriodsAsync([new Period(1, At(9), At(8))])));
        var next = new Period(before[^1].Number + 1, At(20), At(20, 45));
        try { Assert.Equal([.. before, next], await study.SavePeriodsAsync([.. before, next])); }
        finally { await study.SavePeriodsAsync(before); }
        Assert.Equal(before, await study.AskAsync(study.Periods()));
    });

    [LiveFact]
    public Task A_student_has_kinds_and_lectures() => Run(async study =>
    {
        Assert.Contains(await study.AskAsync(study.Lessons()), lesson => lesson.Kind == LessonKind.Lecture);
        Assert.NotEmpty(await study.AskAsync(study.Periods()));
        var subject = (await study.AskAsync(study.Subjects()))[0].Id;
        var lesson = await study.SaveLessonAsync(null, new LessonInput(subject, null, 6, null, null, At(18), At(19, 30), [], null, null, LessonKind.Seminar, Saturday, Saturday.AddDays(7)));
        try
        {
            Assert.Equal((LessonKind.Seminar, Saturday, Saturday.AddDays(7)), (lesson.Kind, lesson.From, lesson.To));
            Assert.DoesNotContain(await On(study, Saturday.AddDays(14)), slot => slot.Lesson == lesson.Id);
        }
        finally { await study.DeleteLessonAsync(lesson.Id, null); }
    }, "MATSTUDY_STUDENT_TOKEN");
}
