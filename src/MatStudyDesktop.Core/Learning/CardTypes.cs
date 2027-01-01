// Copied from MatStudy/src/MatStudy.Domain/Cards/CardTypes.cs, only the namespace is another one: change it there first.
namespace MatStudyDesktop.Core.Learning;

/// <summary>How well a card is known. <paramref name="State"/>: 1 = learning, 2 = review, 3 = relearning.</summary>
public sealed record CardMemory(int State, int Step, double Stability, double Difficulty, int Reps, int Lapses);

/// <summary>What an answer leads to: the card comes again after <paramref name="Days"/> days, or (0 days) after <paramref name="Wait"/>.</summary>
public sealed record Answer(CardMemory Memory, int Days, TimeSpan? Wait);

public enum QueueKind
{
    New = 1,
    Learning = 2,
    Due = 3,
}

/// <summary>A card as the queue sees it. <paramref name="Memory"/> null = never answered; <paramref name="Exam"/> = the exam of its deck.</summary>
/// <param name="LastGood">The last day it was answered with Good or Easy.</param>
/// <param name="FirstReview">The day of the first answer: that day it was one of the new cards.</param>
public sealed record QueueCard(long Id, CardMemory? Memory, DateOnly? Due, DateTime? DueMoment, DateOnly? LastReview, DateOnly? LastGood, DateOnly? Exam, DateOnly? FirstReview = null);

public sealed record QueueCounts(int New, int Learning, int Due)
{
    public static QueueCounts None { get; } = new(0, 0, 0);

    public int All => New + Learning + Due;
}

public sealed record QueuedCard(long Id, QueueKind Kind);

/// <summary>The cards of today in their order.</summary>
public sealed record CardQueue(IReadOnlyList<QueuedCard> Cards, QueueCounts Counts);
