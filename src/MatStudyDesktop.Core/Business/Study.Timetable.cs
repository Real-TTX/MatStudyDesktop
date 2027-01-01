using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Core.Business;

/// <summary>The timetable: its days as they really are, the lessons of the plan, what is different on one day, the times of the lessons.</summary>
public sealed partial class Study
{
    /// <summary>At most 62 days.</summary>
    public Question<List<PlanDay>> Timetable(DateOnly from, DateOnly to) => new(Path("timetable", ("from", Text(from)), ("to", Text(to))));
    // The server answers for the term the person looks at. It does not read "term" here: it keeps the answers of two terms apart.
    public Question<List<Lesson>> Lessons() => new(Path("lessons", ("term", Term is { } term ? Text(term.Id) : null)));
    public Question<List<Period>> Periods() => new(Path("periods", ("term", Term is { } term ? Text(term.Id) : null)));

    /// <returns>With <see cref="LessonInput.FromDay"/> it may have another id.</returns>
    public Task<Lesson> SaveLessonAsync(long? id, LessonInput input, CancellationToken cancellationToken = default) => SaveAsync<Lesson>("lessons", id, input, cancellationToken);
    /// <param name="from">From this day on; null = with everything before.</param>
    public Task DeleteLessonAsync(long id, DateOnly? from, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Delete, Path("lessons/" + Text(id), ("fromDay", from is { } day ? Text(day) : null)), null, cancellationToken);
    /// <param name="date">The planned day of this one time (<see cref="Slot.PlannedDate"/>).</param>
    public Task<ChangeResult> ChangeLessonAsync(long lesson, DateOnly date, ChangeInput input, CancellationToken cancellationToken = default) => SendAsync<ChangeResult>(HttpMethod.Put, $"lessons/{Text(lesson)}/changes/{Text(date)}", input, cancellationToken);
    /// <summary>A lesson that takes place only once.</summary>
    public Task<ChangeResult> SaveExtraAsync(long? id, ExtraInput input, CancellationToken cancellationToken = default) => SaveAsync<ChangeResult>("changes", id, input, cancellationToken);
    /// <summary>The lesson takes place as planned again; an extra one is gone.</summary>
    public Task UndoChangeAsync(long change, CancellationToken cancellationToken = default) => DeleteAsync("changes", change, cancellationToken);
    /// <summary>All of them; lessons with an old time follow.</summary>
    public Task<List<Period>> SavePeriodsAsync(IReadOnlyList<Period> periods, CancellationToken cancellationToken = default) => SendAsync<List<Period>>(HttpMethod.Put, "periods", new { periods }, cancellationToken);
}
