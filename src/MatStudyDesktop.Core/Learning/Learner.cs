using MatStudyDesktop.Core.Models;
using LearnCard = MatStudyDesktop.Core.Models.QueueCard;
using LearnKind = MatStudyDesktop.Core.Models.QueueKind;

namespace MatStudyDesktop.Core.Learning;

/// <summary>When a card comes again after one of the four answers: in so many days (an exam that comes earlier is counted in), or after <paramref name="Wait"/>.</summary>
public sealed record NextTime(int Days, TimeSpan? Wait);

/// <summary>The card to answer, why it comes, and what again, hard, good and easy lead to, in this order.</summary>
public sealed record LearnStep(LearnCard Card, LearnKind Kind, IReadOnlyList<NextTime> Choices);

/// <summary>
/// One round of learning, with and without a connection: which card comes, what the four answers lead to, taking back. It works out what LearnService of the server works out; once the server has the
/// answers, its states win (<see cref="Sent"/>). It knows no clock and no server: every change takes the moment. The card that is shown stays until it is answered.
/// </summary>
public sealed class Learner
{
    /// <summary>A card with what the person knows of it; null: it was never answered.</summary>
    private sealed record Known(LearnCard Card, CardState? State);

    /// <summary>An answer with the card before it.</summary>
    private sealed record Given(CardAnswer Answer, CardState? Before, bool IsSent);

    /// <summary>The server keeps the moment of an answer to the millisecond.</summary>
    private static readonly TimeSpan Same = TimeSpan.FromMilliseconds(5);
    private readonly double _retention;
    private readonly TimeZoneInfo _zone;
    private readonly DateTimeOffset _begun;
    private List<Known> _cards = [];
    private List<Given> _given;

    /// <param name="cards">Those of the server, in its order.</param>
    /// <param name="zone">That of the person: the day begins there, not where the computer is.</param>
    /// <param name="waiting">The answers the server does not have yet, also those to other decks.</param>
    public Learner(IReadOnlyList<LearnCard> cards, double retention, string zone, IReadOnlyList<CardAnswer> waiting, DateTimeOffset now)
    {
        (_retention, _begun) = (retention, now);
        // The server falls back to the same zone.
        _zone = TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var found) || TimeZoneInfo.TryFindSystemTimeZoneById("Europe/Berlin", out found) ? found : TimeZoneInfo.Utc;
        _given = [.. waiting.Select(answer => new Given(answer, null, false))];
        Lay(cards.Select(FromServer), _ => true);
        Look(now);
    }

    /// <summary>Null: done for today.</summary>
    public LearnStep? Step { get; private set; }
    /// <summary>What is left of today, the card that is shown included.</summary>
    public LearnCounts Counts { get; private set; } = new(0, 0, 0);
    /// <summary>Of those that <see cref="Counts"/> has in learning: answered in this round, and they come again soon.</summary>
    public int Again { get; private set; }
    /// <summary>So many of these cards were answered today and do not come again.</summary>
    public int Done { get; private set; }
    public DateOnly Today { get; private set; }
    /// <summary>The last answer, if it is one of today.</summary>
    public CardAnswer? Last => _given.LastOrDefault()?.Answer is { } last && DayOf(last.At) == Today && Place(last.Card) >= 0 ? last : null;
    /// <summary>The cards with what is known of them.</summary>
    public IReadOnlyList<LearnCard> Cards => [.. _cards.Select(known => With(known.Card, known.State))];

    /// <summary>The answer to the card that is shown; the next one is in <see cref="Step"/>.</summary>
    public CardAnswer? Answer(int rating, DateTimeOffset now, Guid key)
    {
        if (Step is null) return null;
        // Their moments tell the order of the answers.
        if (_given.LastOrDefault() is { } last && now <= last.Answer.At) now = last.Answer.At.AddMilliseconds(10);
        var (place, answer) = (Place(Step.Card.Card), new CardAnswer(Step.Card.Card, rating, now, key));
        _given.Add(new Given(answer, _cards[place].State, false));
        _cards[place] = _cards[place] with { State = After(answer, _cards[place]) };
        Show(null, now);
        return answer;
    }

    /// <summary>The last answer never left this computer: its card is as it was and is shown again.</summary>
    public void TakeBack(DateTimeOffset now)
    {
        if (Last is not { } last) return;
        var place = Place(last.Card);
        _cards[place] = _cards[place] with { State = _given[^1].Before };
        _given.RemoveAt(_given.Count - 1);
        Show(last.Card, now);
    }

    /// <summary>The server has taken back an answer, maybe one of another device. Without a state the card is new again.</summary>
    public void TookBack(long card, CardState? state, DateTimeOffset now)
    {
        if (_given.FindLastIndex(given => given.Answer.Card == card) is >= 0 and var last) _given.RemoveAt(last);
        if (Place(card) is >= 0 and var place) _cards[place] = _cards[place] with { State = state };
        Show(card, now);
    }

    /// <summary>A minute or a day has gone by: the card that is shown stays if it is still one of today.</summary>
    public void Look(DateTimeOffset now) => Show(Step?.Card.Card, now);

    /// <summary>The server has these answers. Its states win, and what was answered in the meantime is laid over them; a card without a state is gone.</summary>
    public void Sent(IReadOnlyList<CardAnswer> answers, IReadOnlyList<CardState> states, DateTimeOffset now)
    {
        var keys = answers.Select(answer => answer.Key).ToHashSet();
        // One that was taken back while this was on its way says nothing any more.
        var cards = _given.Where(given => keys.Contains(given.Answer.Key)).Select(given => given.Answer.Card).ToHashSet();
        _given = [.. _given.Select(given => keys.Contains(given.Answer.Key) ? given with { IsSent = true } : given)];
        Lay(_cards.Select(known => !cards.Contains(known.Card.Card) ? known : states.FirstOrDefault(state => state.Card == known.Card.Card) is { } state ? known with { State = state } : null).OfType<Known>(),
            given => !given.IsSent && cards.Contains(given.Answer.Card));
        Look(now);
    }

    /// <summary>The cards as the server has them now. The answers it cannot know of, those that wait and those given after <paramref name="asked"/>, are laid over them; what was finished today still counts.</summary>
    public void Take(IReadOnlyList<LearnCard> cards, DateTimeOffset asked, DateTimeOffset now)
    {
        Look(now);
        var there = cards.Select(card => card.Card).ToHashSet();
        var waiting = Order(now).Cards.Select(card => card.Id).ToHashSet();
        var finished = _cards.Where(known => !there.Contains(known.Card.Card) && !waiting.Contains(known.Card.Card) && IsOfToday(known)).ToList();
        Lay([.. cards.Select(FromServer), .. finished], given => there.Contains(given.Answer.Card) && (!given.IsSent || given.Answer.At >= asked));
        Look(now);
    }

    /// <summary>Kept cards once the server has taken answers to them: with its states, without those that are gone.</summary>
    public static IReadOnlyList<LearnCard> Merge(IReadOnlyList<LearnCard> cards, IEnumerable<long> answered, IReadOnlyList<CardState> states)
    {
        var gone = answered.Except(states.Select(state => state.Card)).ToHashSet();
        return [.. cards.Where(card => !gone.Contains(card.Card)).Select(card => states.FirstOrDefault(state => state.Card == card.Card) is { } state ? With(card, state) : card)];
    }

    /// <summary>The card with this knowledge; null: it is new again.</summary>
    public static LearnCard With(LearnCard card, CardState? state) => card with
    {
        Kind = state is null ? LearnKind.New : state.DueAt is null ? LearnKind.Due : LearnKind.Learning,
        State = state?.State ?? 0, Step = state?.Step ?? 0, Stability = state?.Stability, Difficulty = state?.Difficulty, Due = state?.Due, DueAt = state?.DueAt, LastReview = state?.LastReview,
        LastGood = state?.LastGood, Reps = state?.Reps ?? 0, Lapses = state?.Lapses ?? 0
    };

    private static Known FromServer(LearnCard card) => new(card, card is { State: > 0, Stability: { } stability, Difficulty: { } difficulty, Due: { } due, LastReview: { } last }
        ? new CardState(card.Card, card.State, card.Step, stability, difficulty, due, card.DueAt, last, card.LastGood, card.Reps, card.Lapses) : null);

    private int Place(long card) => _cards.FindIndex(known => known.Card.Card == card);
    private DateOnly DayOf(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, _zone).DateTime);
    private bool IsOfToday(Known known) => known.State is { } state && DayOf(state.LastReview) == Today;

    /// <summary>Puts the cards there and lays over them the answers that count and that their states do not contain yet.</summary>
    private void Lay(IEnumerable<Known> cards, Func<Given, bool> counts)
    {
        _cards = [.. cards];
        var known = _cards.ToDictionary(one => one.Card.Card, one => one.State?.LastReview + Same);
        for (var index = 0; index < _given.Count; index++)
        {
            var (answer, place) = (_given[index].Answer, Place(_given[index].Answer.Card));
            if (place < 0 || !counts(_given[index])) continue;
            _given[index] = _given[index] with { Before = _cards[place].State };
            if (!(answer.At <= known[answer.Card])) _cards[place] = _cards[place] with { State = After(answer, _cards[place]) };
        }
    }

    private Answer Review(int rating, Known known, DateOnly day)
    {
        var memory = Memory(known.State);
        return Fsrs.Review(memory, rating, known.State is { } state ? day.DayNumber - DayOf(state.LastReview).DayNumber : 0, _retention, Fsrs.Seed(known.Card.Card, memory?.Reps ?? 0));
    }

    private CardState After(CardAnswer answer, Known known)
    {
        var day = DayOf(answer.At);
        var (memory, days, wait) = Review(answer.Rating, known, day);
        return new CardState(answer.Card, memory.State, memory.Step, memory.Stability, memory.Difficulty, day.AddDays(days), answer.At + wait, answer.At, answer.Rating >= Fsrs.Good ? day : known.State?.LastGood, memory.Reps, memory.Lapses);
    }

    private static CardMemory? Memory(CardState? state) => state is null ? null : new CardMemory(state.State, state.Step, state.Stability, state.Difficulty, state.Reps, state.Lapses);

    /// <summary>How many new cards come was decided by the server: all that are here, in their order. So the queue does not hear of their exam, for which it would spread them once more.</summary>
    private CardQueue Order(DateTimeOffset now) => StudyQueue.Build(
        [.. _cards.Select(known => new QueueCard(known.Card.Card, Memory(known.State), known.State?.Due, known.State?.DueAt?.UtcDateTime, known.State is { } state ? DayOf(state.LastReview) : null, known.State?.LastGood,
            known.State is null ? null : known.Card.Exam))],
        now.UtcDateTime, DayOf(now), _cards.Count, 0);

    /// <param name="first">This card first, if it is one of today.</param>
    private void Show(long? first, DateTimeOffset now)
    {
        Today = DayOf(now);
        var (cards, counts) = Order(now);
        var waiting = cards.Select(card => card.Id).ToHashSet();
        Counts = new LearnCounts(counts.New, counts.Learning, counts.Due);
        Again = cards.Count(card => card.Kind == QueueKind.Learning && _cards[Place(card.Id)].State!.LastReview >= _begun);
        Done = _cards.Count(known => !waiting.Contains(known.Card.Card) && IsOfToday(known));
        Step = (cards.FirstOrDefault(card => card.Id == first) ?? (cards.Count > 0 ? cards[0] : null)) is { } next ? Ask(_cards[Place(next.Id)]) : null;
    }

    private LearnStep Ask(Known known)
    {
        var card = With(known.Card, known.State);
        return new LearnStep(card, card.Kind, [.. Enumerable.Range(Fsrs.Again, Fsrs.Easy).Select(rating =>
        {
            var answer = Review(rating, known, Today);
            return new NextTime(StudyQueue.DaysUntil(answer.Days, rating, Today, known.Card.Exam), answer.Wait);
        })]);
    }
}
