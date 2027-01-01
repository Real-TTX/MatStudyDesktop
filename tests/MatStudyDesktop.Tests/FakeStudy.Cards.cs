using System.Text.Json;
using System.Text.Json.Nodes;
using MatStudyDesktop.Core.Learning;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

/// <summary>Decks, cards and learning. The table "queue" holds the cards of today with what the person knows of them, "states" those that were answered here.</summary>
internal sealed partial class FakeStudy
{
    private readonly HashSet<string> _keys = [];
    private readonly Stack<(long Card, JsonObject? Before, int Place)> _answers = [];

    partial void AddCards()
    {
        On("GET", "decks", _ => Json(Rows("decks").Select(DeckOf).OrderBy(deck => deck.Text("name"), StringComparer.CurrentCulture)));
        On("GET", "decks/*", call => Find("decks", call.Id(1)) is { } deck ? Json(DeckOf(deck)) : Missing);
        On("POST", "decks", call => SaveDeck(call.Json, null));
        On("PUT", "decks/*", call => Find("decks", call.Id(1)) is not { } deck ? Missing : deck.Flag("canEdit") ? SaveDeck(call.Json, deck) : Forbidden);
        On("DELETE", "decks/*", call =>
        {
            if (Find("decks", call.Id(1)) is not { } deck) return Missing;
            if (!deck.Flag("canEdit")) return Forbidden;
            Rows("decks").Remove(deck);
            foreach (var table in new[] { "cards", "queue" }) Rows(table).RemoveAll(card => card.Id("deck") == call.Id(1));
            return Nothing;
        });
        On("POST", "decks/*/learn", call =>
        {
            if (Find("decks", call.Id(1)) is not { } deck) return Missing;
            deck["learning"] = call.Json.Flag("on");
            Rows("queue").RemoveAll(card => card.Id("deck") == call.Id(1));
            if (call.Json.Flag("on")) Rows("queue").AddRange(CardsOf(call.Id(1)).Select(Fresh));
            return Json(DeckOf(deck));
        });
        On("POST", "decks/*/keep", call =>
        {
            if (Find("decks", call.Id(1)) is not { } deck) return Missing;
            var copy = deck.DeepClone().AsObject().With(new JsonObject { ["id"] = New(), ["shared"] = null, ["canEdit"] = true, ["learning"] = true });
            Rows("decks").Add(copy);
            foreach (var card in CardsOf(call.Id(1)).ToList())
            {
                Rows("cards").Add(card.DeepClone().AsObject().With(new JsonObject { ["id"] = New(), ["deck"] = copy.Id("id") }));
                Rows("queue").Add(Fresh(Rows("cards")[^1]));
            }
            return Json(DeckOf(copy));
        });
        On("POST", "decks/*/unshare", call => Unshare("decks", call.Id(1)));

        On("GET", "decks/*/cards", call => Find("decks", call.Id(1)) is null ? Missing
            : PageOf(CardsOf(call.Id(1)).Where(card => call.Word("search") is not { } text || $"{card.Text("front")}\n{card.Text("back")}".Contains(text, StringComparison.CurrentCultureIgnoreCase)), call));
        On("POST", "decks/*/cards", call => SaveCard(call, null));
        On("PUT", "cards/*", call => Find("cards", call.Id(1)) is { } card ? SaveCard(call, card) : Missing);
        On("DELETE", "cards/*", call =>
        {
            if (Find("cards", call.Id(1)) is not { } card) return Missing;
            if (Find("decks", card.Id("deck"))?.Flag("canEdit") != true) return Forbidden;
            Rows("cards").Remove(card);
            Rows("queue").RemoveAll(one => one.Id("card") == call.Id(1));
            return Nothing;
        });
        On("POST", "decks/*/paste", call =>
        {
            if (Find("decks", call.Id(1))?.Flag("canEdit") != true) return Missing;
            var read = CardText.Read(call.Json.Text("text"), 1000, 2000);
            if (read.Cards.Count + read.BadLines.Count == 0) return Invalid("text");
            foreach (var (front, back) in read.Cards) AddCard(call.Id(1), front, back);
            return Json(new Pasted(read.Cards.Count, read.BadLines));
        });

        On("PUT", "me/cards", call =>
        {
            if (call.Json.Int("perDay") is not (>= 0 and <= 200)) return Invalid("perDay", "Bitte 0 bis 200.");
            if (call.Json.Number("retention") is not (>= 0.8m and <= 0.95m)) return Invalid("retention", "Bitte 80 bis 95 %.");
            Me["cards"] = call.Json.Fields("perDay", "retention");
            return Nothing;
        });
        On("GET", "learn", call => call.Number("deck") is { } deck && Find("decks", deck) is null ? Missing
            : Json((JsonNode)new JsonObject { ["counts"] = CountsOf(call.Number("deck")), ["cards"] = new JsonArray([.. Queue(call.Number("deck")).Select(card => card.DeepClone())]) }));
        On("POST", "learn/answers", call =>
        {
            var answers = call.Json.Objects("answers");
            if (answers.Count > AnswerBox.Most) return Invalid("answers", "Höchstens 200 Antworten auf einmal.");
            if (answers.Any(answer => answer.Int("rating") is not (>= 1 and <= 4))) return Invalid("answers", "Die Antwort muss zwischen 1 und 4 liegen.");
            foreach (var answer in answers) Answer(answer);
            var states = answers.Select(answer => Find("states", answer.Id("card"))?["state"]).OfType<JsonObject>().DistinctBy(state => state.Id("card"));
            return Json((JsonNode)new JsonObject { ["states"] = new JsonArray([.. states.Select(state => state.DeepClone())]), ["counts"] = CountsOf(null) });
        });
        On("POST", "learn/undo", _ =>
        {
            if (!_answers.TryPop(out var last)) return Missing;
            Rows("queue").RemoveAll(card => card.Id("card") == last.Card);
            Rows("states").RemoveAll(state => state.Id("id") == last.Card);
            var before = last.Before?.Int("state") > 0 ? StateOf(last.Before) : null;
            if (last.Before is not null) Rows("queue").Insert(Math.Min(last.Place, Rows("queue").Count), last.Before);
            if (before is not null) Rows("states").Add(new JsonObject { ["id"] = last.Card, ["state"] = before.DeepClone() });
            return Json((JsonNode)new JsonObject { ["card"] = last.Card, ["state"] = before });
        });
    }

    private IEnumerable<JsonObject> CardsOf(long deck) => Rows("cards").Where(card => card.Id("deck") == deck);

    /// <summary>What is due first, then the new ones; a learning step that has to wait is last.</summary>
    private List<JsonObject> Queue(long? deck) => [.. Rows("queue").Where(card => deck is null || card.Id("deck") == deck).OrderBy(card => card.Text("kind") switch
    {
        "learning" => DateTimeOffset.Parse(card.Text("dueAt")!) <= Moment ? 0 : 3,
        "due" => 1,
        _ => 2
    })];

    private JsonObject CountsOf(long? deck)
    {
        var kinds = Queue(deck).ToLookup(card => card.Text("kind"));
        return new JsonObject { ["new"] = kinds["new"].Count(), ["learning"] = kinds["learning"].Count(), ["due"] = kinds["due"].Count() };
    }

    private JsonObject DeckOf(JsonObject row)
    {
        var counts = CountsOf(row.Id("id"));
        return row.DeepClone().AsObject().With(new JsonObject
        {
            ["cards"] = CardsOf(row.Id("id")!.Value).Count(), ["due"] = counts.Int("due") + counts.Int("learning"), ["new"] = counts.Int("new"), ["examDate"] = Find("exams", row.Id("exam"))?.Text("date")
        });
    }

    private HttpResponseMessage SaveDeck(JsonObject json, JsonObject? old)
    {
        if (json.Text("name") is not { } name) return Invalid("name");
        var fields = new JsonObject { ["name"] = name, ["subject"] = SubjectName(json.Id("subject")), ["exam"] = json.Id("exam"), ["shared"] = Shared(json.Id("group")) };
        if (old is null) Rows("decks").Add(old = new JsonObject { ["id"] = New(), ["learning"] = true, ["canEdit"] = true });
        return Json(DeckOf(old.With(fields)));
    }

    private HttpResponseMessage SaveCard(Call call, JsonObject? old)
    {
        var deck = old?.Id("deck") ?? call.Id(1);
        if (Find("decks", deck) is not { } mine) return Missing;
        if (!mine.Flag("canEdit")) return Forbidden;
        if (call.Json.Text("front") is not { } front) return Invalid("front");
        if (call.Json.Text("back") is not { } back) return Invalid("back");
        if (old is null) return Json((JsonNode)AddCard(deck, front, back).DeepClone());
        foreach (var row in Rows("queue").Where(card => card.Id("card") == old.Id("id")).Append(old)) (row["front"], row["back"]) = (front, back);
        return Json((JsonNode)old.DeepClone());
    }

    /// <summary>A new card comes today, as long as the day has room for new ones.</summary>
    private JsonObject AddCard(long deck, string front, string back)
    {
        var card = new JsonObject { ["id"] = New(), ["deck"] = deck, ["front"] = front, ["back"] = back };
        Rows("cards").Add(card);
        if (Find("decks", deck)!.Flag("learning") && CountsOf(null).Int("new") < Me["cards"]!.AsObject().Int("perDay")) Rows("queue").Add(Fresh(card));
        return card;
    }

    private JsonObject Fresh(JsonObject card) => new()
    {
        ["card"] = card.Id("id"), ["deck"] = card.Id("deck"), ["front"] = card.Text("front"), ["back"] = card.Text("back"), ["kind"] = "new", ["state"] = 0, ["step"] = 0, ["stability"] = null, ["difficulty"] = null,
        ["due"] = null, ["dueAt"] = null, ["lastReview"] = null, ["lastGood"] = null, ["exam"] = Find("exams", Find("decks", card.Id("deck"))?.Id("exam"))?.Text("date"), ["reps"] = 0, ["lapses"] = 0
    };

    private void Answer(JsonObject json)
    {
        // A card that is gone is left out, an answer that comes twice counts once.
        if (Find("cards", json.Id("card")) is not { } card || (json.Text("key") is { } key && !_keys.Add(key))) return;
        var (id, place) = (card.Id("id")!.Value, Rows("queue").FindIndex(one => one.Id("card") == card.Id("id")));
        var before = place < 0 ? null : Rows("queue")[place];
        _answers.Push((id, before, Math.Max(0, place)));
        // The rules are those of the server (LearnerTests).
        var answer = new CardAnswer(id, json.Int("rating")!.Value, DateTimeOffset.Parse(json.Text("at")!, System.Globalization.CultureInfo.InvariantCulture), Guid.NewGuid());
        var learned = new Learner([(before ?? Fresh(card)).Deserialize<Core.Models.QueueCard>(StudyClient.Json)!], (double)Me["cards"]!.AsObject().Number("retention")!.Value, Me["person"]!.AsObject().Text("timeZone") ?? "", [answer], answer.At);
        var after = JsonSerializer.SerializeToNode(learned.Cards[0], StudyClient.Json)!.AsObject();
        if (before is not null) Rows("queue").RemoveAt(place);
        if (after.Text("dueAt") is not null) Rows("queue").Insert(Math.Max(0, place), after);
        Rows("states").RemoveAll(state => state.Id("id") == id);
        Rows("states").Add(new JsonObject { ["id"] = id, ["state"] = StateOf(after) });
    }

    private static JsonObject StateOf(JsonObject card) => card.Fields("card", "state", "step", "stability", "difficulty", "due", "dueAt", "lastReview", "lastGood", "reps", "lapses");
}
