using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

/// <summary>The start page, the calendar, events and the address of the calendar against a real MatStudy.</summary>
public sealed class DayLiveTests : LiveTest
{
    private static EventInput Input(string title, DateOnly start, string? rule = null, long? group = null, int? reminder = 60) =>
        new(title, start, new TimeOnly(16, 0), start, new TimeOnly(17, 30), "Aula", "Noten mitbringen", rule, null, group, reminder);

    /// <summary>A Monday of a month nobody else uses.</summary>
    private static DateOnly Monday => Words.Monday(DateOnly.FromDateTime(DateTime.Now).AddDays(200));

    [LiveFact]
    public Task The_start_page_is_answered() => Run(async study =>
    {
        var home = await study.AskAsync(study.Home());
        Assert.InRange(home.Today.DayNumber - DateOnly.FromDateTime(DateTime.Now).DayNumber, -1, 1);
        Assert.True(home.HasLessons);
        Assert.Equal(home.IsToday, home.Day?.Date == home.Today);
        Assert.All(home.Exams, exam => Assert.NotEmpty(exam.Title));
        Assert.True(home.CardsDue >= 0);
    });

    [LiveFact]
    public Task The_start_page_of_a_student_is_answered() => Run(async study =>
    {
        Assert.True(study.IsUniversity);
        Assert.All((await study.AskAsync(study.Home())).Deadlines, deadline => Assert.NotEmpty(deadline.Title));
    }, "MATSTUDY_STUDENT_TOKEN");

    [LiveFact]
    public Task The_calendar_shows_everything_or_one_kind() => Run(async study =>
    {
        var (from, to) = (DateOnly.FromDateTime(DateTime.Now).AddDays(-30), DateOnly.FromDateTime(DateTime.Now).AddDays(60));
        var all = await study.AskAsync(study.Calendar(from, to));
        Assert.Contains(all, entry => entry.Kind == EntryKind.Free);
        Assert.All(all, entry => Assert.True(entry.Date <= to && entry.End >= from));
        foreach (var (show, kinds) in new[] { (CalendarShow.Exams, new[] { EntryKind.Exam, EntryKind.Deadline }), (CalendarShow.Homework, [EntryKind.Homework]), (CalendarShow.Events, [EntryKind.Event]) })
        {
            var some = await study.AskAsync(study.Calendar(from, to, show));
            Assert.NotEmpty(some);
            Assert.All(some, entry => Assert.Contains(entry.Kind, kinds));
        }
    });

    [LiveFact]
    public Task A_series_is_made_and_changed_for_one_the_following_and_all_times() => Run(async study =>
    {
        var (first, title) = (Monday, "Livetest " + Guid.NewGuid().ToString("N")[..8]);
        async Task<List<Occurrence>> TimesAsync() => [.. (await study.AskAsync(study.Events(first, first.AddDays(34)))).Where(item => item.Title.StartsWith(title, StringComparison.Ordinal))];
        var made = await study.AddEventAsync(Input(title, first, "FREQ=WEEKLY;BYDAY=MO"));
        try
        {
            var read = await study.AskAsync(study.Event(made.Id));
            Assert.Equal((title, first, new TimeOnly(16, 0), "Aula", 60, true), (read.Title, read.Start, read.StartTime, read.Location, read.Reminder, read.CanEdit));
            Assert.NotEmpty(read.RuleText!);
            Assert.Equal(5, (await TimesAsync()).Count);

            // One time moves to Tuesday and is an event of its own.
            await study.SaveEventAsync(made.Id, Input(title + " einmal", first.AddDays(8)), first.AddDays(7), SeriesScope.One);
            var times = await TimesAsync();
            Assert.Equal(first.AddDays(8), Assert.Single(times, item => !item.Repeats).Start);
            Assert.Equal(4, times.Count(item => item.Repeats));
            // From the third on with another name.
            await study.SaveEventAsync(made.Id, Input(title + " neu", first.AddDays(14), "FREQ=WEEKLY;BYDAY=MO"), first.AddDays(14), SeriesScope.Following);
            times = await TimesAsync();
            Assert.Equal(3, times.Count(item => item.Title == title + " neu"));
            var next = times.First(item => item.Title == title + " neu").EventId;
            // All of the rest on Wednesday: the form shows the time that was opened.
            await study.SaveEventAsync(next, Input(title + " neu", first.AddDays(23), "FREQ=WEEKLY;BYDAY=WE"), first.AddDays(21), SeriesScope.All);
            Assert.All((await TimesAsync()).Where(item => item.EventId == next), item => Assert.Equal(DayOfWeek.Wednesday, item.Start.DayOfWeek));

            times = [.. (await TimesAsync()).Where(item => item.EventId == next)];
            await study.DeleteEventAsync(next, times[1].Date, SeriesScope.One);
            Assert.Equal(times.Count - 1, (await TimesAsync()).Count(item => item.EventId == next));
            await study.DeleteEventAsync(next, times[1].Date.AddDays(7), SeriesScope.Following);
            Assert.DoesNotContain(await TimesAsync(), item => item.EventId == next && item.Start > times[1].Date);
        }
        finally
        {
            foreach (var time in await TimesAsync()) if ((await TimesAsync()).Exists(item => item.EventId == time.EventId)) await study.DeleteEventAsync(time.EventId, time.Date, SeriesScope.All);
        }
        Assert.Empty(await TimesAsync());
    });

    [LiveFact]
    public Task What_cannot_be_is_refused_at_its_field() => Run(async study =>
    {
        Assert.Equal("title", (await Assert.ThrowsAsync<StudyException>(() => study.AddEventAsync(Input("", Monday)))).Field);
        var backwards = await Assert.ThrowsAsync<StudyException>(() => study.AddEventAsync(Input("Livetest", Monday) with { End = Monday.AddDays(-1) }));
        Assert.Equal("end", backwards.Field);
        Assert.NotEmpty(backwards.Message);
        Assert.True((await Assert.ThrowsAsync<StudyException>(() => study.AskAsync(study.Event(999_999_999)))).IsMissing);
    });

    [LiveFact]
    public Task The_address_of_the_calendar_is_made_renewed_and_ended() => Run(async study =>
    {
        var first = await study.FeedAsync();
        Assert.EndsWith(".ics", first);
        Assert.Equal(first, await study.FeedAsync(lessons: true));
        var second = await study.FeedAsync(renew: true);
        Assert.NotEqual(first, second);
        using var client = new HttpClient();
        Assert.Contains("BEGIN:VCALENDAR", await client.GetStringAsync(second));
        Assert.False((await client.GetAsync(first)).IsSuccessStatusCode);
        Assert.Equal(second, await study.FeedAsync(lessons: false));
        await study.EndFeedAsync();
        Assert.False((await client.GetAsync(second)).IsSuccessStatusCode);
    });
}
