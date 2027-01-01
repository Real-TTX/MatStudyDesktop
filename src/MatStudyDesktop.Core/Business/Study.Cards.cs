using System.Text.Json;
using MatStudyDesktop.Core.Learning;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Core.Business;

/// <summary>Flashcards: the decks, their cards, and learning them.</summary>
public sealed partial class Study
{
    public Question<List<Deck>> Decks() => new("decks");
    public Question<Deck> Deck(long id) => new("decks/" + Text(id));
    public Task<Deck> SaveDeckAsync(long? id, DeckInput input, CancellationToken cancellationToken = default) => SaveAsync<Deck>("decks", id, input, cancellationToken);
    public Task DeleteDeckAsync(long id, CancellationToken cancellationToken = default) => DeleteAsync("decks", id, cancellationToken);
    /// <summary>A shared deck is learned only after this.</summary>
    public Task<Deck> LearnDeckAsync(long id, bool on, CancellationToken cancellationToken = default) => SendAsync<Deck>(HttpMethod.Post, $"decks/{Text(id)}/learn", new { on }, cancellationToken);
    /// <summary>A copy of one's own of a shared deck, with what the person has learned.</summary>
    public Task<Deck> KeepDeckAsync(long id, CancellationToken cancellationToken = default) => SendAsync<Deck>(HttpMethod.Post, $"decks/{Text(id)}/keep", null, cancellationToken);
    public Task UnshareDeckAsync(long id, CancellationToken cancellationToken = default) => SendAsync(HttpMethod.Post, $"decks/{Text(id)}/unshare", null, cancellationToken);

    public Question<List<Card>> Cards(long deck, string? search = null, int page = 1) => new(Path($"decks/{Text(deck)}/cards", ("search", search?.Trim()), ("page", page > 1 ? Text(page) : null)));
    /// <param name="deck">Where a new one goes.</param>
    public Task<Card> SaveCardAsync(long deck, long? id, string front, string back, CancellationToken cancellationToken = default) =>
        id is { } known ? SendAsync<Card>(HttpMethod.Put, "cards/" + Text(known), new { front, back }, cancellationToken) : SendAsync<Card>(HttpMethod.Post, $"decks/{Text(deck)}/cards", new { front, back }, cancellationToken);
    public Task DeleteCardAsync(long id, CancellationToken cancellationToken = default) => DeleteAsync("cards", id, cancellationToken);
    /// <param name="text">One card a line, front and back with a tab, ";", " = " or a dash between them.</param>
    public Task<Pasted> PasteCardsAsync(long deck, string text, CancellationToken cancellationToken = default) => SendAsync<Pasted>(HttpMethod.Post, $"decks/{Text(deck)}/paste", new { text }, cancellationToken);

    /// <param name="deck">null: everything the person learns.</param>
    public Question<LearnQueue> Learn(long? deck = null) => new(Path("learn", ("deck", deck is { } id ? Text(id) : null)));
    /// <summary>At most 200; the order does not matter, and one that is sent twice counts once.</summary>
    public Task<Answered> AnswerAsync(IReadOnlyList<CardAnswer> answers, CancellationToken cancellationToken = default) =>
        SendAsync<Answered>(HttpMethod.Post, "learn/answers", new { answers = answers.Select(answer => new { answer.Card, answer.Rating, At = answer.At.UtcDateTime, answer.Key }) }, cancellationToken);
    /// <summary>Takes back the last answer of today, also one of another device.</summary>
    public Task<Undone> UndoAnswerAsync(CancellationToken cancellationToken = default) => SendAsync<Undone>(HttpMethod.Post, "learn/undo", null, cancellationToken);
    public Task SaveCardSettingsAsync(CardSettings input, CancellationToken cancellationToken = default) => AnewAsync(SendAsync(HttpMethod.Put, "me/cards", input, cancellationToken), cancellationToken);

    // ---------------------------------------------------------------------------------------- learning, also without a connection

    private readonly Lock _sendingGate = new();
    private Task<Exception?>? _sending;
    /// <summary>Somebody asked while a request was on its way: if that one fails, there is one more.</summary>
    private bool _sendAgain;

    /// <summary>The server has these answers, and the cards are now as it says. Comes on any thread.</summary>
    public event Action<IReadOnlyList<CardAnswer>, IReadOnlyList<CardState>>? AnswersTaken;

    /// <summary>A round with the cards that are kept, without waiting for the server; null when none are.</summary>
    /// <param name="deck">null: everything the person learns.</param>
    public Learner? KeptRound(long? deck = null) => Kept(Learn()) is { } queue ? Round(queue.Cards.Where(card => deck is null || card.Deck == deck)) : null;
    public Learner Round(IEnumerable<Models.QueueCard> cards) => new([.. cards], (double)(Me?.Cards.Retention ?? 0.9m), Me?.Person.TimeZone ?? "", app.Answers.Answers, Now);

    /// <summary>For the menu: so many cards are due today, without the new ones; null as long as nobody has asked.</summary>
    public int? CardsDue => KeptRound()?.Counts is { } left ? left.Due + left.Learning : Kept(Home())?.CardsDue;

    /// <summary>It counts here at once, and the server hears of it in the background.</summary>
    public void Answer(Learner round, int rating)
    {
        if (round.Answer(rating, Now, Guid.NewGuid()) is not { } answer) return;
        app.Answers.Add(answer);
        _ = SendAnswersAsync();
    }

    /// <summary>Takes back the last answer of this round: here when it never left this computer, else at the server.</summary>
    public async Task TakeBackAsync(Learner round, CancellationToken cancellationToken = default)
    {
        if (round.Last is not { } last) return;
        if (app.Answers.TakeBack(last))
        {
            round.TakeBack(Now);
            return;
        }
        // It is on its way or may have arrived: once it is there for sure the server can take it back.
        if (app.Answers.Answers.Contains(last) && await SendAnswersAsync() is { } problem) throw problem;
        var undone = await UndoAnswerAsync(cancellationToken);
        KeepLearned(cards => [.. cards.Select(card => card.Card == undone.Card ? Learner.With(card, undone.State) : card)]);
        round.TookBack(undone.Card, undone.State, Now);
    }

    /// <summary>The decks after the answers that still wait here.</summary>
    public IReadOnlyList<Deck> AfterAnswers(IReadOnlyList<Deck> decks)
    {
        if (app.Answers.Answers.Count == 0 || Kept(Learn()) is not { } queue) return decks;
        return [.. decks.Select(deck =>
        {
            var cards = queue.Cards.Where(card => card.Deck == deck.Id).ToList();
            var (before, after) = (new Learner(cards, 0.9, Me?.Person.TimeZone ?? "", [], Now).Counts, Round(cards).Counts);
            return deck with { Due = Math.Max(0, deck.Due + after.Due + after.Learning - before.Due - before.Learning), New = Math.Max(0, deck.New + after.New - before.New) };
        })];
    }

    /// <summary>Sends the answers that wait, one request after the other. Null: the server has them all. Else they are kept, and sent again with the next answer or the next connection.</summary>
    public Task<Exception?> SendAnswersAsync()
    {
        lock (_sendingGate)
        {
            if (_sending is not null)
            {
                _sendAgain = true;
                return _sending;
            }
            if (_listening is not { } listening || app.Answers.Answers.Count == 0) return Task.FromResult<Exception?>(null);
            var stop = listening.Token;
            return _sending = Task.Run(() => SendAllAsync(stop), CancellationToken.None);
        }
    }

    private async Task<Exception?> SendAllAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            IReadOnlyList<CardAnswer> answers;
            lock (_sendingGate)
            {
                _sendAgain = false;
                answers = app.Answers.Send();
                if (answers.Count == 0)
                {
                    _sending = null;
                    return null;
                }
            }
            try
            {
                var states = (await AnswerAsync(answers, cancellationToken)).States;
                KeepLearned(cards => Learner.Merge(cards, answers.Select(answer => answer.Card), states));
                app.Answers.Remove(answers);
                AnswersTaken?.Invoke(answers, states);
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException or StudyException or NotConnectedException or OperationCanceledException)
            {
                if (exception is NotConnectedException or HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError }) app.Answers.NeverLeft();
                app.LogFor<Study>().LogInformation("The answers to cards wait: {Reason}", exception.Message);
                lock (_sendingGate)
                {
                    if (_sendAgain && !cancellationToken.IsCancellationRequested) continue;
                    _sending = null;
                    return exception;
                }
            }
        }
    }

    /// <summary>The next start without a connection does not ask the same cards again.</summary>
    private void KeepLearned(Func<IReadOnlyList<Models.QueueCard>, IReadOnlyList<Models.QueueCard>> change)
    {
        if (Kept(Learn()) is { } queue) app.Kept.Save(Learn().Path, JsonSerializer.SerializeToUtf8Bytes(queue with { Cards = change(queue.Cards) }, StudyClient.Json));
    }

    internal DateTimeOffset Now => app.Time.GetUtcNow();
}
