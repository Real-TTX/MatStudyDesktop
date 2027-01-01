using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Core.Business;

public enum HomeworkShow { Open, Done, All }

/// <summary>Homework and exams.</summary>
public sealed partial class Study
{
    /// <summary>So many entries are on a page of a list.</summary>
    public const int PageSize = 50;

    public Question<List<Homework>> Homework(HomeworkShow show, long? subject = null, string? search = null, int page = 1) =>
        new(Path("homework", ("show", Text(show)), ("subject", subject is { } id ? Text(id) : null), ("search", search?.Trim()), ("page", page > 1 ? Text(page) : null)));
    /// <summary>Everything that is due in these days.</summary>
    public Question<List<Homework>> Homework(DateOnly from, DateOnly to) => new(Path("homework", ("from", Text(from)), ("to", Text(to))));
    public Question<Homework> OneHomework(long id) => new("homework/" + Text(id));
    public Task<Homework> SaveHomeworkAsync(long? id, HomeworkInput input, IReadOnlyList<Picture> photos, IReadOnlyList<long> removePhotos, CancellationToken cancellationToken = default)
    {
        if (photos.Count == 0) return SaveAsync<Homework>("homework", id, new { input.Text, input.Subject, input.NextLesson, input.Due, input.DueTime, input.Notes, input.Group, input.Given, input.ClientKey, removePhotos }, cancellationToken);
        List<KeyValuePair<string, string>> fields =
        [
            new("text", input.Text), new("subject", input.Subject is { } subject ? Text(subject) : ""), new("nextLesson", input.NextLesson ? "true" : "false"), new("due", input.Due is { } due ? Text(due) : ""),
            new("dueTime", input.DueTime is { } time ? time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) : ""), new("notes", input.Notes ?? ""), new("group", input.Group is { } group ? Text(group) : ""),
            new("given", input.Given is { } given ? Text(given) : ""), new("clientKey", input.ClientKey?.ToString("D") ?? ""), .. removePhotos.Select(photo => new KeyValuePair<string, string>("removePhotos", Text(photo)))
        ];
        return SaveAsync<Homework>("homework", id, StudyClient.Form(fields, photos.Select(photo => new KeyValuePair<string, Picture>("photos", photo))), cancellationToken);
    }
    public Task DeleteHomeworkAsync(long id, CancellationToken cancellationToken = default) => DeleteAsync("homework", id, cancellationToken);
    public Task<Homework> CheckHomeworkAsync(long id, bool done, CancellationToken cancellationToken = default) => SendAsync<Homework>(HttpMethod.Post, $"homework/{Text(id)}/check", new { done }, cancellationToken);
    /// <summary>A shared entry the person does not want to see.</summary>
    public Task HideHomeworkAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Post, $"homework/{Text(id)}/hide", null, cancellationToken);
    /// <summary>Takes it out of its group; the author keeps it.</summary>
    public Task UnshareHomeworkAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Post, $"homework/{Text(id)}/unshare", null, cancellationToken);
    /// <summary>What was given on a day, each due with the next lesson of its subject; empty texts are left out.</summary>
    public Task<List<Homework>> AddDayAsync(DateOnly date, IReadOnlyList<DayEntry> entries, CancellationToken cancellationToken = default) => SendAsync<List<Homework>>(HttpMethod.Post, "homework/day", new { date, entries }, cancellationToken);
    /// <summary>Open homework due with a lesson that does not take place goes to the next one.</summary>
    public async Task<int> MoveHomeworkAsync(long subject, DateOnly date, CancellationToken cancellationToken = default) => (await SendAsync<Moves>(HttpMethod.Post, "homework/move", new { subject, date }, cancellationToken)).Moved;
    private sealed record Moves(int Moved);

    /// <summary>Those that come, the next first; or those that are over, the latest first.</summary>
    public Question<List<Exam>> Exams(bool past = false, long? subject = null, int page = 1) => new(Path("exams", ("past", past ? "true" : null), ("subject", subject is { } id ? Text(id) : null), ("page", page > 1 ? Text(page) : null)));
    public Question<List<Exam>> Exams(DateOnly from, DateOnly to) => new(Path("exams", ("from", Text(from)), ("to", Text(to))));
    public Question<Exam> Exam(long id) => new("exams/" + Text(id));
    public Task<Exam> SaveExamAsync(long? id, ExamInput input, CancellationToken cancellationToken = default) => SaveAsync<Exam>("exams", id, input, cancellationToken);
    public Task DeleteExamAsync(long id, CancellationToken cancellationToken = default) => DeleteAsync("exams", id, cancellationToken);
    public Task<Exam> RegisterAsync(long exam, bool done, CancellationToken cancellationToken = default) => SendAsync<Exam>(HttpMethod.Post, $"exams/{Text(exam)}/register", new { done }, cancellationToken);
    public Task HideExamAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Post, $"exams/{Text(id)}/hide", null, cancellationToken);
    public Task UnshareExamAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Post, $"exams/{Text(id)}/unshare", null, cancellationToken);
    public Task<Exam> CheckTopicAsync(long topic, bool done, CancellationToken cancellationToken = default) => SendAsync<Exam>(HttpMethod.Post, $"topics/{Text(topic)}/check", new { done }, cancellationToken);

    /// <summary>A picture never changes: once it is here nobody is asked again.</summary>
    public async Task<byte[]> PhotoAsync(long id, CancellationToken cancellationToken = default)
    {
        var path = "photos/" + Text(id);
        if (app.Kept.Read(path) is { } known) return known;
        var data = await RunAsync(client => client.GetAsync(path, cancellationToken));
        app.Kept.Save(path, data);
        return data;
    }
}
