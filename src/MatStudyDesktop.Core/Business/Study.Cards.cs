using MatStudyDesktop.Core.Models;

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
}
