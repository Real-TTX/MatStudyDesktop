// Copied from MatStudy/src/MatStudy.Domain/Cards/Fsrs.cs, only the namespace is another one: change it there first.
namespace MatStudyDesktop.Core.Learning;

/// <summary>
/// FSRS-6, the rule for when a card comes again (docs/THIRD-PARTY.md). The memory of a card is its stability (after so many days it is still known with 90 %) and its
/// difficulty (1 to 10). A new card is learned in steps of minutes first; then the days between two reviews follow from the stability and from how sure the person wants
/// to be. Days are days of the calendar where the person is.
/// </summary>
public static class Fsrs
{
    public const int Learning = 1;
    public const int InReview = 2;
    public const int Relearning = 3;

    public const int Again = 1;
    public const int Hard = 2;
    public const int Good = 3;
    public const int Easy = 4;

    /// <summary>A hundred years: no card comes later.</summary>
    public const int MaxDays = 36500;

    private const double MinStability = 0.001;

    private static readonly double[] W =
    [
        0.212, 1.2931, 2.3065, 8.2956, 6.4133, 0.8334, 3.0194, 0.001, 1.8722, 0.1666, 0.796,
        1.4835, 0.0614, 0.2629, 1.6483, 0.6014, 1.8729, 0.5425, 0.0912, 0.0658, 0.1542,
    ];

    private static readonly double Decay = -W[20];
    private static readonly double Factor = Math.Pow(0.9, 1 / Decay) - 1;

    private static readonly TimeSpan[] LearningSteps = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10)];
    private static readonly TimeSpan[] RelearningSteps = [TimeSpan.FromMinutes(10)];

    /// <param name="before">Null = the first answer to a new card.</param>
    /// <param name="rating">1 = again, 2 = hard, 3 = good, 4 = easy.</param>
    /// <param name="elapsedDays">Days since the last answer.</param>
    /// <param name="retention">How sure the person wants to be, 0.9 = nine of ten cards.</param>
    /// <param name="fuzzSeed">Cards that were learned together do not all come back on the same day (<see cref="Seed"/>); 0 = exactly the calculated day.</param>
    public static Answer Review(CardMemory? before, int rating, int elapsedDays, double retention, int fuzzSeed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rating, Again);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rating, Easy);

        var (stability, difficulty) = Remember(before, rating, Math.Max(0, elapsedDays));
        var (state, step, wait) = Step(before?.State ?? Learning, before?.Step ?? 0, rating);
        var memory = new CardMemory(state, step, stability, difficulty, (before?.Reps ?? 0) + 1, (before?.Lapses ?? 0) + (before?.State == InReview && rating == Again ? 1 : 0));
        return new Answer(memory, wait is null ? Fuzz(Interval(stability, retention), fuzzSeed) : 0, wait);
    }

    /// <summary>How likely a card is still known after so many days, 0 to 1.</summary>
    public static double Recall(double stability, int days) => Math.Pow(1 + (Factor * Math.Max(0, days) / Math.Max(stability, MinStability)), Decay);

    /// <summary>The days until a card is known with just this certainty.</summary>
    public static int Interval(double stability, double retention)
        => (int)Math.Clamp(Math.Round(stability / Factor * (Math.Pow(retention, 1 / Decay) - 1), MidpointRounding.ToEven), 1, MaxDays);

    /// <summary>The memory after all these answers, the oldest first; null without any. It does not depend on how sure the person wants to be.</summary>
    public static CardMemory? Replay(IEnumerable<(DateOnly Day, int Rating)> log)
    {
        CardMemory? memory = null;
        DateOnly? last = null;
        foreach (var (day, rating) in log)
        {
            memory = Review(memory, rating, last is { } l ? day.DayNumber - l.DayNumber : 0, 0.9, 0).Memory;
            last = day;
        }

        return memory;
    }

    /// <summary>The seed for the next answer to a card: the preview on the button and the answer itself agree.</summary>
    public static int Seed(long card, int reps) => unchecked((int)((card * 1009) + reps)) is var seed and not 0 ? seed : 1;

    private static (double Stability, double Difficulty) Remember(CardMemory? before, int rating, int days)
        => before is null
            ? (W[rating - 1], Math.Clamp(FirstDifficulty(rating), 1, 10))
            : (Math.Max(MinStability, days == 0 ? SameDay(before.Stability, rating) : Later(before, rating, days)), NextDifficulty(before.Difficulty, rating));

    private static double FirstDifficulty(int rating) => W[4] - Math.Exp(W[5] * (rating - 1)) + 1;

    private static double NextDifficulty(double difficulty, int rating)
    {
        var change = -W[6] * (rating - 3);
        return Math.Clamp((W[7] * FirstDifficulty(Easy)) + ((1 - W[7]) * (difficulty + (change * (10 - difficulty) / 9))), 1, 10);
    }

    private static double SameDay(double stability, int rating)
    {
        var growth = Math.Exp(W[17] * (rating - 3 + W[18])) * Math.Pow(stability, -W[19]);
        return stability * (rating >= Hard ? Math.Max(1, growth) : growth);
    }

    private static double Later(CardMemory before, int rating, int days)
    {
        var (s, d) = (before.Stability, before.Difficulty);
        var forgotten = 1 - Recall(s, days);
        return rating == Again
            ? Math.Min(W[11] * Math.Pow(d, -W[12]) * (Math.Pow(s + 1, W[13]) - 1) * Math.Exp(forgotten * W[14]), s / Math.Exp(W[17] * W[18]))
            : s * (1 + (Math.Exp(W[8]) * (11 - d) * Math.Pow(s, -W[9]) * (Math.Exp(forgotten * W[10]) - 1) * (rating == Hard ? W[15] : 1) * (rating == Easy ? W[16] : 1)));
    }

    /// <summary>The steps in minutes; without a wait the card goes into the reviews that come after days.</summary>
    private static (int State, int Step, TimeSpan? Wait) Step(int state, int step, int rating)
    {
        if (state == InReview)
        {
            return rating == Again ? (Relearning, 0, RelearningSteps[0]) : (InReview, 0, null);
        }

        var steps = state == Relearning ? RelearningSteps : LearningSteps;
        step = Math.Clamp(step, 0, steps.Length - 1);
        return rating switch
        {
            Again => (state, 0, steps[0]),
            Hard when step == 0 => (state, 0, steps.Length == 1 ? steps[0] * 1.5 : (steps[0] + steps[1]) / 2),
            Hard => (state, step, steps[step]),
            Good when step + 1 < steps.Length => (state, step + 1, steps[step + 1]),
            _ => (InReview, 0, null),
        };
    }

    private static int Fuzz(int days, int seed)
    {
        if (seed == 0 || days < 2.5)
        {
            return days;
        }

        var delta = 1 + (0.15 * Part(2.5, 7)) + (0.1 * Part(7, 20)) + (0.05 * Part(20, double.MaxValue));
        var from = Math.Max(2, (int)Math.Round(days - delta, MidpointRounding.ToEven));
        var to = Math.Min(MaxDays, (int)Math.Round(days + delta, MidpointRounding.ToEven));
        return from + (int)(Fraction(seed) * (to - from + 1));

        double Part(double start, double end) => Math.Max(0, Math.Min(days, end) - start);
    }

    /// <summary>0 up to 1, always the same for a seed (SplitMix64): System.Random promises that only within one version of .NET.</summary>
    private static double Fraction(int seed)
    {
        unchecked
        {
            var x = (ulong)seed + 0x9E3779B97F4A7C15;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EB;
            return ((x ^ (x >> 31)) >> 11) * (1.0 / (1UL << 53));
        }
    }
}
