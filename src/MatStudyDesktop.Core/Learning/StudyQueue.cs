// Copied from MatStudy/src/MatStudy.Domain/Cards/StudyQueue.cs, only the namespace is another one: change it there first.
namespace MatStudyDesktop.Core.Learning;

/// <summary>
/// Which cards come today, and in which order: learning steps whose minute has come, the reviews that are due (the one most likely forgotten first), new cards, and last the
/// learning steps that would have to wait, because nothing else is left.
/// <para>Before an exam: the new cards are spread over the days that are left; and in its last two days every card comes once more, until it was answered with Good. The
/// memory of a card does not know of the exam, and from the day of the exam on it has no effect.</para>
/// </summary>
public static class StudyQueue
{
    /// <summary>So many days before the exam every card comes once more.</summary>
    public const int LastDays = 2;

    /// <param name="cards">The cards the person learns, new ones in the order they are to come.</param>
    /// <param name="now">UTC, as <see cref="QueueCard.DueMoment"/>.</param>
    /// <param name="newPerDay">The setting of the person.</param>
    /// <param name="newToday">How many cards were new today already, in all their decks.</param>
    public static CardQueue Build(IReadOnlyList<QueueCard> cards, DateTime now, DateOnly today, int newPerDay, int newToday)
    {
        var steps = cards.Where(c => c.Memory is not null && c.DueMoment is not null).OrderBy(c => c.DueMoment).ToList();
        var due = cards.Where(c => c.Memory is not null && c.DueMoment is null && IsDue(c, today))
            .OrderBy(c => Fsrs.Recall(c.Memory!.Stability, today.DayNumber - (c.LastReview ?? today).DayNumber)).ToList();
        var fresh = New(cards, today, newPerDay, newToday);

        return new CardQueue(
            [
                .. steps.Where(c => c.DueMoment <= now).Select(c => new QueuedCard(c.Id, QueueKind.Learning)),
                .. due.Select(c => new QueuedCard(c.Id, QueueKind.Due)),
                .. fresh.Select(c => new QueuedCard(c.Id, QueueKind.New)),
                .. steps.Where(c => c.DueMoment > now).Select(c => new QueuedCard(c.Id, QueueKind.Learning)),
            ],
            new QueueCounts(fresh.Count, steps.Count, due.Count));
    }

    /// <summary>The days until a card really comes again after this answer: an exam brings it back earlier.</summary>
    public static int DaysUntil(int days, int rating, DateOnly today, DateOnly? exam)
    {
        if (exam is not { } day || day <= today || days == 0)
        {
            return days;
        }

        var left = day.DayNumber - today.DayNumber;
        return left > LastDays ? Math.Min(days, left - LastDays) // on the first of the last days
            : rating >= Fsrs.Good || left == 1 ? days // done, or there is no day left before the exam
            : Math.Min(days, 1);
    }

    private static bool IsDue(QueueCard card, DateOnly today)
        => card.Due <= today
           // a card of today is not asked again before tomorrow: else it would come back for ever
           || (card.Exam is { } exam && today < exam && exam <= today.AddDays(LastDays) && card.LastReview < today && !(card.LastGood >= exam.AddDays(-LastDays)));

    private static List<QueueCard> New(IReadOnlyList<QueueCard> cards, DateOnly today, int newPerDay, int newToday)
    {
        var fresh = cards.Where(c => c.Memory is null).ToList();
        var first = new List<QueueCard>();
        foreach (var exam in fresh.Where(c => c.Exam > today).GroupBy(c => c.Exam!.Value).OrderBy(g => g.Key))
        {
            // those of today count, so the share stays the same while the person learns
            var done = cards.Count(c => c.Exam == exam.Key && c.FirstReview == today);
            var left = exam.Key.DayNumber - today.DayNumber;
            first.AddRange(exam.Take(Math.Max(0, ((exam.Count() + done + left - 1) / left) - done)));
        }

        var picked = first.Select(c => c.Id).ToHashSet();
        return [.. first, .. fresh.Where(c => !picked.Contains(c.Id)).Take(Math.Max(0, newPerDay - newToday - first.Count))];
    }
}
