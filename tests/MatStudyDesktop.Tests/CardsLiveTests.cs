using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

/// <summary>Every call about cards against a real MatStudy, and above all: it works out the same next card as this program.</summary>
public sealed class CardsLiveTests : LiveTest
{
    /// <summary>A deck of its own that is gone afterwards.</summary>
    private static async Task With(Study study, DeckInput input, Func<Deck, Task> work)
    {
        var deck = await study.SaveDeckAsync(null, input);
        try { await work(deck); }
        finally { await study.DeleteDeckAsync(deck.Id); }
    }

    [LiveFact]
    public Task A_deck_and_its_cards_are_made_changed_found_and_deleted() => Run(async study =>
    {
        var (subject, exam) = ((await study.AskAsync(study.Subjects()))[0], (await study.AskAsync(study.Exams())).FirstOrDefault());
        var group = study.ShareGroups[0];
        await With(study, new DeckInput("Live", subject.Id, exam?.Id, group.Id), async deck =>
        {
            Assert.Equal(("Live", subject.Id, exam?.Id, exam?.Date, true, true, 0), (deck.Name, deck.Subject!.Id, deck.Exam, deck.ExamDate, deck.CanEdit, deck.Learning, deck.Cards));
            Assert.Equal((group.Id, true, true), (deck.Shared!.Group, deck.Shared.IsMe, deck.Shared.CanUnshare));
            await study.UnshareDeckAsync(deck.Id);
            deck = await study.SaveDeckAsync(deck.Id, new DeckInput("Live 2", null, null, null));
            Assert.Equal(("Live 2", null, null, null), (deck.Name, deck.Subject, deck.Exam, deck.Shared));
            Assert.Contains(await study.AskAsync(study.Decks()), one => one.Id == deck.Id);

            var card = await study.SaveCardAsync(deck.Id, null, "the dog", "der Hund");
            Assert.Equal(card with { Back = "der Hund, der Köter" }, await study.SaveCardAsync(deck.Id, card.Id, "the dog", "der Hund, der Köter"));
            var pasted = await study.PasteCardsAsync(deck.Id, "the cat; die Katze\nno card\n\nthe bird\tder Vogel; der Piepmatz\nthe mouse = die Maus\n" + new string('x', 1001) + "; zu lang");
            Assert.Equal((3, "2,6"), (pasted.Added, string.Join(',', pasted.BadLines)));
            Assert.Equal(["der Hund, der Köter", "die Katze", "der Vogel; der Piepmatz", "die Maus"], (await study.AskAsync(study.Cards(deck.Id))).Select(one => one.Back));
            Assert.Equal("the cat", Assert.Single(await study.AskAsync(study.Cards(deck.Id, "KATZE"))).Front);
            Assert.Empty(await study.AskAsync(study.Cards(deck.Id, page: 2)));
            await study.DeleteCardAsync(card.Id);
            Assert.Equal(3, (await study.AskAsync(study.Deck(deck.Id))).Cards);

            Assert.Equal("name", (await Assert.ThrowsAsync<StudyException>(() => study.SaveDeckAsync(deck.Id, new DeckInput(" ", null, null, null)))).Field);
            Assert.Equal("back", (await Assert.ThrowsAsync<StudyException>(() => study.SaveCardAsync(deck.Id, null, "front", ""))).Field);
            Assert.Equal("text", (await Assert.ThrowsAsync<StudyException>(() => study.PasteCardsAsync(deck.Id, " "))).Field);
            Assert.True((await Assert.ThrowsAsync<StudyException>(() => study.DeleteCardAsync(card.Id))).IsMissing);
        });
    });

    /// <summary>The same answers here and there: each state the server sends back is the one worked out before it was asked.</summary>
    [LiveFact]
    public Task The_server_works_out_the_same_as_this_program() => Run(async study =>
    {
        var settings = study.Me!.Cards;
        await study.SaveCardSettingsAsync(new CardSettings(200, 0.85m));
        try
        {
            Assert.Equal(new CardSettings(200, 0.85m), study.Me!.Cards);
            Assert.Equal("retention", (await Assert.ThrowsAsync<StudyException>(() => study.SaveCardSettingsAsync(new CardSettings(20, 0.5m)))).Field);
            await With(study, new DeckInput("Live", null, null, null), async deck =>
            {
                await study.PasteCardsAsync(deck.Id, string.Join('\n', Enumerable.Range(1, 8).Select(number => $"front {number}; back {number}")));
                var queue = await study.AskAsync(study.Learn(deck.Id));
                Assert.Equal(new LearnCounts(8, 0, 0), queue.Counts);
                var round = study.Round(queue.Cards);
                int[] ratings = [1, 2, 3, 4, 3, 2, 1, 3, 3, 4, 3, 2, 3];
                List<CardAnswer> answers = [.. ratings.Select((rating, index) => round.Answer(rating, DateTimeOffset.UtcNow.AddSeconds(index - 20), Guid.NewGuid())!)];
                var said = await study.AnswerAsync(answers);
                foreach (var state in said.States)
                {
                    var here = round.Cards.First(card => card.Card == state.Card);
                    Assert.Equal((here.State, here.Step, here.Due, here.LastGood, here.Reps, here.Lapses), (state.State, state.Step, (DateOnly?)state.Due, state.LastGood, state.Reps, state.Lapses));
                    Assert.Equal(here.Stability!.Value, state.Stability, 1e-9);
                    Assert.Equal(here.Difficulty!.Value, state.Difficulty, 1e-9);
                    Assert.True(here.DueAt is null == state.DueAt is null && (here.DueAt - state.DueAt)?.Duration() is null or { TotalMilliseconds: < 5 });
                }
                // Sent twice they count once, and what is left is the same in the same order.
                Assert.Equal(said.States.OrderBy(state => state.Card).Select(state => (state.Card, state.Reps, state.Stability)), (await study.AnswerAsync(answers)).States.OrderBy(state => state.Card).Select(state => (state.Card, state.Reps, state.Stability)));
                var left = await study.AskAsync(study.Learn(deck.Id));
                Assert.Equal(round.Counts, left.Counts);
                round.Look(DateTimeOffset.UtcNow);
                Assert.Equal(study.Round(left.Cards).Step?.Card.Card, round.Step?.Card.Card);
                Assert.Equal(round.Counts.Due + round.Counts.Learning, (await study.AskAsync(study.Deck(deck.Id))).Due);

                var undone = await study.UndoAnswerAsync();
                Assert.Equal(answers[^1].Card, undone.Card);
                Assert.Equal(answers.Count(answer => answer.Card == undone.Card) - 1, undone.State?.Reps ?? 0);
            });
        }
        finally { await study.SaveCardSettingsAsync(settings); }
    });

    /// <summary>The way the window goes: an answer waits in the box, is sent, and is taken back.</summary>
    [LiveFact]
    public Task An_answer_goes_through_the_box_and_back() => Run(study => With(study, new DeckInput("Live", null, null, null), async deck =>
    {
        foreach (var number in Enumerable.Range(1, 2)) await study.SaveCardAsync(deck.Id, null, $"front {number}", $"back {number}");
        await study.AskAsync(study.Learn());
        var round = study.Round((await study.AskAsync(study.Learn(deck.Id))).Cards);
        var first = round.Step!.Card;
        study.Answer(round, 4);
        Assert.Null(await study.SendAnswersAsync());
        Assert.DoesNotContain((await study.AskAsync(study.Learn(deck.Id))).Cards, card => card.Card == first.Card);
        await study.TakeBackAsync(round);
        Assert.Equal(first.Card, round.Step!.Card.Card);
        Assert.Equal(2, (await study.AskAsync(study.Learn(deck.Id))).Counts.New);
    }), "MATSTUDY_STUDENT_TOKEN");

    /// <summary>Ben shares a deck with the class of Anna.</summary>
    [LiveFact]
    public Task A_shared_deck_is_learned_and_kept() => Run(async study =>
    {
        var theirs = (await study.AskAsync(study.Decks())).First(deck => deck.Shared is { IsMe: false });
        Assert.False(theirs.CanEdit);
        Assert.Equal(!theirs.Learning, (await study.LearnDeckAsync(theirs.Id, !theirs.Learning)).Learning);
        Assert.Equal(theirs.Learning, (await study.LearnDeckAsync(theirs.Id, theirs.Learning)).Learning);
        var copy = await study.KeepDeckAsync(theirs.Id);
        try { Assert.Equal((theirs.Name, theirs.Cards, true, null), (copy.Name, copy.Cards, copy.CanEdit, copy.Shared)); }
        finally { await study.DeleteDeckAsync(copy.Id); }
        await Assert.ThrowsAsync<StudyException>(() => study.SaveCardAsync(theirs.Id, null, "front", "back"));
    });
}
