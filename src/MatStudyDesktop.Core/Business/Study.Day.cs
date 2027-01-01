using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Core.Business;

public enum CalendarShow { All, Exams, Homework, Events }

/// <summary>The start page, the calendar and the events of the person.</summary>
public sealed partial class Study
{
    public Question<Home> Home() => new("home");
    public Question<List<CalendarEntry>> Calendar(DateOnly from, DateOnly to, CalendarShow show = CalendarShow.All) => new(Path("calendar", ("from", Text(from)), ("to", Text(to)), ("show", show == CalendarShow.All ? null : Text(show))));

    public Question<List<Occurrence>> Events(DateOnly from, DateOnly to) => new(Path("events", ("from", Text(from)), ("to", Text(to))));
    public Question<EventDetail> Event(long id) => new("events/" + Text(id));
    public Task<EventDetail> AddEventAsync(EventInput input, CancellationToken cancellationToken = default) => SendAsync<EventDetail>(HttpMethod.Post, "events", input, cancellationToken);
    /// <param name="date">The time of the series that was opened (<see cref="Occurrence.Date"/>).</param>
    public Task<EventDetail> SaveEventAsync(long id, EventInput input, DateOnly date, SeriesScope scope, CancellationToken cancellationToken = default) => SendAsync<EventDetail>(HttpMethod.Put, "events/" + Text(id), new
    {
        input.Title, input.Start, input.StartTime, input.End, input.EndTime, input.Location, input.Notes, input.Rule, input.Subject, input.Group, input.Reminder, Date = date, Scope = scope
    }, cancellationToken);
    public Task DeleteEventAsync(long id, DateOnly date, SeriesScope scope, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Path("events/" + Text(id), ("date", Text(date)), ("scope", Text(scope))), null, cancellationToken);
    public Task UnshareEventAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Post, $"events/{Text(id)}/unshare", null, cancellationToken);

    /// <summary>The address under which another calendar reads events, exams and homework.</summary>
    /// <param name="lessons">With the timetable; null leaves it as the person has chosen.</param>
    /// <param name="renew">The old address ends.</param>
    public async Task<string> FeedAsync(bool? lessons = null, bool renew = false, CancellationToken cancellationToken = default) => (await SendAsync<Feed>(HttpMethod.Post, "feed", new { lessons, renew }, cancellationToken)).Url;
    public Task EndFeedAsync(CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, "feed", null, cancellationToken);
    private sealed record Feed(string Url);
}
