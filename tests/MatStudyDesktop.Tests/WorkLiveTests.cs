using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

/// <summary>Every call about homework and exams against a real server. The day is the real one; what a test makes it deletes.</summary>
public sealed class WorkLiveTests : LiveTest
{
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    /// <summary>A subject with a lesson in the next weeks, and the days of its lessons.</summary>
    private static async Task<(long Subject, List<DateOnly> Days)> LessonsAsync(Study study)
    {
        var days = await study.AskAsync(study.Timetable(Today.AddDays(1), Today.AddDays(60)));
        var lessons = days.SelectMany(day => day.Lessons).Where(slot => slot is { TakesPlace: true, Subject.Id: not null }).GroupBy(slot => slot.Subject.Id!.Value).MaxBy(group => group.Count())!;
        return (lessons.Key, [.. lessons.Select(slot => slot.Date).Distinct().Order()]);
    }

    [LiveFact]
    public Task Homework_is_made_with_photos_found_checked_changed_and_deleted() => Run(async study =>
    {
        var (subject, days) = await LessonsAsync(study);
        var mark = "Live " + Guid.NewGuid().ToString("N")[..8];
        var input = new HomeworkInput(mark, subject, NextLesson: true, null, null, "zwei Seiten", null, ClientKey: Guid.NewGuid());
        var made = await study.SaveHomeworkAsync(null, input, [new Picture("a.jpg", TestPictures.Make(1)), new Picture("b.jpg", TestPictures.Make(2))], []);
        try
        {
            Assert.Equal((mark, subject, true, "zwei Seiten", 2, true, Today), (made.Text, made.Subject!.Id, made.ForLesson, made.Notes, made.Photos.Count, made.CanEdit, made.Given));
            // The day of the lesson is later than today; the next one the timetable knows, unless there is one today that the server has passed.
            Assert.Equal(days[0], made.Due);
            Assert.Equal((900, 1200), (made.Photos[0].Width, made.Photos[0].Height));
            Assert.NotEmpty(await study.PhotoAsync(made.Photos[0].Id));
            // Sent twice it is still one.
            Assert.Equal(made.Id, (await study.SaveHomeworkAsync(null, input, [], [])).Id);
            Assert.Equal(made.Id, Assert.Single(await study.AskAsync(study.Homework(HomeworkShow.Open, subject, mark.ToLowerInvariant()))).Id);
            Assert.Contains(await study.AskAsync(study.Homework(days[0], days[0])), item => item.Id == made.Id);

            var done = await study.CheckHomeworkAsync(made.Id, true);
            Assert.True(done is { Done: true, DoneAt: not null });
            Assert.Empty(await study.AskAsync(study.Homework(HomeworkShow.Open, null, mark)));
            Assert.Single(await study.AskAsync(study.Homework(HomeworkShow.Done, null, mark)));
            Assert.Single(await study.AskAsync(study.Homework(HomeworkShow.All, null, mark)));
            Assert.Empty(await study.AskAsync(study.Homework(HomeworkShow.All, null, mark, 2)));
            Assert.False((await study.CheckHomeworkAsync(made.Id, false)).Done);

            // One photo less and one more, a date of its own with a time.
            var changed = await study.SaveHomeworkAsync(made.Id, input with { Text = mark + "!", NextLesson = false, Due = Today.AddDays(9), DueTime = new TimeOnly(18, 30), Notes = null }, [new Picture("c.jpg", TestPictures.Make(3))], [made.Photos[0].Id]);
            Assert.Equal((mark + "!", false, Today.AddDays(9), new TimeOnly(18, 30), null, 2), (changed.Text, changed.ForLesson, changed.Due, changed.DueTime, changed.Notes, changed.Photos.Count));
            Assert.DoesNotContain(changed.Photos, photo => photo.Id == made.Photos[0].Id);
            // Without photos it goes as JSON.
            Assert.Null((await study.SaveHomeworkAsync(made.Id, new HomeworkInput(mark, null, false, null, null, null, null), [], [.. changed.Photos.Select(photo => photo.Id)])).Due);
            Assert.Empty((await study.AskAsync(study.OneHomework(made.Id))).Photos);

            // What is wrong is said at its field.
            Assert.Equal("text", (await Assert.ThrowsAsync<StudyException>(() => study.SaveHomeworkAsync(null, input with { Text = " ", ClientKey = Guid.NewGuid() }, [], []))).Field);
            Assert.Equal("subject", (await Assert.ThrowsAsync<StudyException>(() => study.SaveHomeworkAsync(null, input with { Subject = null, ClientKey = Guid.NewGuid() }, [], []))).Field);
            Assert.Equal("photos", (await Assert.ThrowsAsync<StudyException>(() => study.SaveHomeworkAsync(made.Id, input, [new Picture("x.jpg", [1, 2, 3])], []))).Field);
            Assert.Equal("photos", (await Assert.ThrowsAsync<StudyException>(() => study.SaveHomeworkAsync(made.Id, input, [.. Enumerable.Range(1, 6).Select(at => new Picture(at + ".jpg", TestPictures.Make(at, 90, 120)))], []))).Field);
            // One's own is not hidden.
            await Assert.ThrowsAsync<StudyException>(() => study.HideHomeworkAsync(made.Id));
        }
        finally { await study.DeleteHomeworkAsync(made.Id); }
        Assert.True((await Assert.ThrowsAsync<StudyException>(() => study.AskAsync(study.OneHomework(made.Id)))).IsMissing);
    });

    [LiveFact]
    public Task A_day_is_entered_and_homework_goes_to_the_next_lesson() => Run(async study =>
    {
        var (subject, days) = await LessonsAsync(study);
        var mark = "Live " + Guid.NewGuid().ToString("N")[..8];
        List<long> made = [];
        try
        {
            var entries = await study.AddDayAsync(Today, [new DayEntry(subject, mark, null), new DayEntry(subject, " ", null)]);
            made.AddRange(entries.Select(item => item.Id));
            Assert.Equal((mark, days[0], true), (Assert.Single(entries).Text, entries[0].Due, entries[0].ForLesson));
            // A day on which nothing else of the subject is due: only what the test has made moves.
            var others = (await study.AskAsync(study.Homework(Today, Today.AddDays(60)))).Where(item => item.Subject?.Id == subject).Select(item => item.Due).ToHashSet();
            var at = Enumerable.Range(0, days.Count - 1).First(index => !others.Contains(days[index].AddDays(1)) && days[index + 1] > days[index].AddDays(1));
            made.Add((await study.SaveHomeworkAsync(null, new HomeworkInput(mark + " 2", subject, false, days[at].AddDays(1), null, null, null), [], [])).Id);
            Assert.Equal(1, await study.MoveHomeworkAsync(subject, days[at].AddDays(1)));
            Assert.Equal(days[at + 1], (await study.AskAsync(study.OneHomework(made[1]))).Due);
        }
        finally { foreach (var id in made) await study.DeleteHomeworkAsync(id); }
    });

    [LiveFact]
    public Task An_exam_is_made_learned_changed_and_deleted() => Run(async study =>
    {
        var (subject, _) = await LessonsAsync(study);
        var day = Today.AddDays(40);
        var made = await study.SaveExamAsync(null, new ExamInput(null, subject, ExamKind.Written, day, new TimeOnly(8, 0), new TimeOnly(9, 30), "204", ["Eins", "Zwei"], "Rechner", null, null, 7, null));
        try
        {
            // The server makes the title.
            Assert.StartsWith(made.Subject!.Name + ": ", made.Title);
            Assert.Equal((day, new TimeOnly(8, 0), new TimeOnly(9, 30), "204", "Rechner", 7, true), (made.Date, made.Start, made.End, made.Room, made.Notes, made.ReminderDays, made.CanEdit));
            var learned = await study.CheckTopicAsync(made.Topics[0].Id, true);
            Assert.Equal([true, false], learned.Topics.Select(topic => topic.Done));
            Assert.False((await study.CheckTopicAsync(made.Topics[0].Id, false)).Topics[0].Done);
            await study.CheckTopicAsync(made.Topics[0].Id, true);

            var changed = await study.SaveExamAsync(made.Id, new ExamInput("Live", subject, ExamKind.Oral, day, null, null, null, ["Eins", "Drei"], null, Today.AddDays(3), Today.AddDays(5), null, null));
            Assert.Equal(("Live", ExamKind.Oral, null, null, null, Today.AddDays(3), Today.AddDays(5)), (changed.Title, changed.Kind, changed.Start, changed.Room, changed.ReminderDays, changed.RegisterBy, changed.WithdrawBy));
            // What is learned stays learned.
            Assert.Equal([("Eins", true), ("Drei", false)], changed.Topics.Select(topic => (topic.Text, topic.Done)));
            Assert.True((await study.RegisterAsync(made.Id, true)).Registered);
            Assert.False((await study.RegisterAsync(made.Id, false)).Registered);

            Assert.Contains(await study.AskAsync(study.Exams(false, subject)), item => item.Id == made.Id);
            Assert.DoesNotContain(await study.AskAsync(study.Exams(true, subject)), item => item.Id == made.Id);
            Assert.Empty(await study.AskAsync(study.Exams(true, subject, 9)));
            Assert.Contains(await study.AskAsync(study.Exams(day, day)), item => item.Id == made.Id);
            Assert.Equal("Live", (await study.AskAsync(study.Exam(made.Id))).Title);

            async Task<string?> RefusedAsync(ExamInput input) => (await Assert.ThrowsAsync<StudyException>(() => study.SaveExamAsync(made.Id, input))).Field?.ToLowerInvariant();
            var wrong = new ExamInput("Live", subject, ExamKind.Written, day, null, null, null, [], null, null, null, null, null);
            Assert.Equal("title", await RefusedAsync(wrong with { Title = new string('x', 201) }));
            Assert.Equal("end", await RefusedAsync(wrong with { Start = new TimeOnly(10, 0), End = new TimeOnly(9, 0) }));
            Assert.Equal("registerby", await RefusedAsync(wrong with { RegisterBy = day.AddDays(1) }));
            Assert.Equal("withdrawby", await RefusedAsync(wrong with { WithdrawBy = day.AddDays(1) }));
            Assert.Equal("topics", await RefusedAsync(wrong with { Topics = [new string('x', 201)] }));
            await Assert.ThrowsAsync<StudyException>(() => study.HideExamAsync(made.Id));
        }
        finally { await study.DeleteExamAsync(made.Id); }
        Assert.True((await Assert.ThrowsAsync<StudyException>(() => study.AskAsync(study.Exam(made.Id)))).IsMissing);
    });

    [LiveFact]
    public Task What_is_shared_is_seen_by_the_others_hidden_and_taken_out_again() => Run(anna => Run(async lena =>
    {
        // A group of their own, so nobody else sees what the test shares; deleting it takes the members out.
        var group = (await anna.SaveGroupAsync(null, "Live " + Guid.NewGuid().ToString("N")[..8], anna.Me!.Colors[0])).Group.Id;
        List<Func<Task>> cleanups = [];
        try
        {
            var invitation = await anna.InviteAsync(group, Role.Member, 1);
            await lena.JoinAsync(Study.KeyOf(invitation.Url)!.Value);
            var homework = await lena.SaveHomeworkAsync(null, new HomeworkInput("Live", null, false, Today.AddDays(2), null, null, group), [], []);
            cleanups.Add(() => lena.DeleteHomeworkAsync(homework.Id));
            var exam = await lena.SaveExamAsync(null, new ExamInput("Live", null, ExamKind.Other, Today.AddDays(2), null, null, null, ["Eins"], null, null, null, null, group));
            cleanups.Add(() => lena.DeleteExamAsync(exam.Id));
            Assert.Equal((true, true, true), (homework.Shared!.IsMe, homework.Shared.CanUnshare, exam.CanEdit));

            var (seenHomework, seenExam) = (await anna.AskAsync(anna.OneHomework(homework.Id)), await anna.AskAsync(anna.Exam(exam.Id)));
            Assert.Equal((false, false, group), (seenHomework.CanEdit, seenHomework.Shared!.IsMe, seenHomework.Shared.Group));
            Assert.Equal((false, false), (seenExam.CanEdit, seenExam.Shared!.IsMe));
            // Each checks it off alone.
            Assert.True((await anna.CheckHomeworkAsync(homework.Id, true)).Done);
            Assert.True((await anna.CheckTopicAsync(seenExam.Topics[0].Id, true)).Topics[0].Done);
            Assert.False((await lena.AskAsync(lena.OneHomework(homework.Id))).Done);
            Assert.False((await lena.AskAsync(lena.Exam(exam.Id))).Topics[0].Done);
            await Assert.ThrowsAsync<StudyException>(() => anna.DeleteHomeworkAsync(homework.Id));
            await Assert.ThrowsAsync<StudyException>(() => anna.DeleteExamAsync(exam.Id));

            await anna.HideHomeworkAsync(homework.Id);
            await anna.HideExamAsync(exam.Id);
            Assert.DoesNotContain(await anna.AskAsync(anna.Homework(HomeworkShow.All, null, "Live")), item => item.Id == homework.Id);
            Assert.DoesNotContain(await anna.AskAsync(anna.Exams(Today, Today.AddDays(5))), item => item.Id == exam.Id);

            await lena.UnshareHomeworkAsync(homework.Id);
            await lena.UnshareExamAsync(exam.Id);
            Assert.Null((await lena.AskAsync(lena.OneHomework(homework.Id))).Shared);
            Assert.Null((await lena.AskAsync(lena.Exam(exam.Id))).Shared);
        }
        finally
        {
            foreach (var cleanup in cleanups) await cleanup();
            await anna.DeleteGroupAsync(group);
        }
    }, "MATSTUDY_STUDENT_TOKEN"));
}
