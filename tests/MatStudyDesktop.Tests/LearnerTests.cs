using System.Globalization;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Learning;
using MatStudyDesktop.Core.Models;
using LearnCard = MatStudyDesktop.Core.Models.QueueCard;
using LearnKind = MatStudyDesktop.Core.Models.QueueKind;

namespace MatStudyDesktop.Tests;

/// <summary>Learning goes on here as at the server: the numbers in Data/learning.txt were worked out by MatStudy.Domain, and the iPhone is held to the same ones. No answer is lost or counts twice.</summary>
public sealed class LearnerTests
{
    private const string Zone = "Europe/Berlin";
    /// <summary>Monday, 16:00 in Berlin.</summary>
    private static readonly DateTimeOffset Now = new(2027, 3, 1, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2027, 3, 1);

    // ---------------------------------------------------------------------------------------- the rule, against the reference and the server

    [Fact]
    public void The_memory_and_the_days_are_those_of_the_reference()
    {
        CardMemory? memory = null;
        foreach (var (rating, gap) in new[] { (1, 0), (3, 0), (3, 1), (3, 3), (3, 8), (3, 21) }) memory = Fsrs.Review(memory, rating, gap, 0.9, 0).Memory;
        Assert.Equal(53.62691, memory!.Stability, 1e-4);
        Assert.Equal(6.3574867, memory.Difficulty, 1e-4);

        memory = null;
        List<int> days = [];
        foreach (var rating in new[] { 3, 3, 3, 3, 3, 3, 1, 1, 3, 3, 3, 3, 3 })
        {
            var answer = Fsrs.Review(memory, rating, days.LastOrDefault(), 0.9, 0);
            memory = answer.Memory;
            days.Add(answer.Days);
        }
        Assert.Equal([0, 2, 11, 46, 163, 498, 0, 0, 2, 4, 7, 12, 21], days);
        Assert.Equal(1, memory!.Lapses);
    }

    [Fact]
    public void Random_histories_come_out_as_at_the_server()
    {
        var lines = Lines('H');
        Assert.Equal(400, lines.Count);
        foreach (var line in lines)
        {
            var head = line[0].Split(' ');
            var (card, retention) = (long.Parse(head[0]), Number(head[1]));
            CardMemory? memory = null;
            foreach (var parts in line[1].Split(',').Select(step => step.Split(' ')))
            {
                var answer = Fsrs.Review(memory, int.Parse(parts[1]), int.Parse(parts[0]), retention, Fsrs.Seed(card, memory?.Reps ?? 0));
                Assert.Equal(parts[2], Wait(answer.Days, answer.Wait));
                memory = answer.Memory;
            }
            var end = line[2].Split(' ').Select(Number).ToList();
            Assert.Equal([end[0], end[1], end[4], end[5]], [memory!.State, memory.Step, memory.Reps, memory.Lapses]);
            // Two processors may differ in the last digits of pow and exp.
            Assert.Equal(end[2], memory.Stability, end[2] * 1e-11);
            Assert.Equal(end[3], memory.Difficulty, 1e-11);
            var more = line[3].Split(' ');
            Assert.Equal(Number(more[0]), Fsrs.Recall(memory.Stability, 30), 1e-11);
            Assert.Equal(int.Parse(more[1]), Fsrs.Interval(memory.Stability, retention));
        }
    }

    [Fact]
    public void Random_piles_come_in_the_order_of_the_server()
    {
        var lines = Lines('Q');
        Assert.Equal(120, lines.Count);
        foreach (var line in lines)
        {
            var head = line[0].Split(' ');
            var (today, now) = (DateOnly.Parse(head[0], CultureInfo.InvariantCulture), DateTimeOffset.UnixEpoch.AddSeconds(Number(head[1])));
            var queue = StudyQueue.Build([.. line[1].Split(',').Select(text =>
            {
                var (card, first) = CardOf(text, today, now);
                return new Core.Learning.QueueCard(card.Card, card.State == 0 ? null : new CardMemory(card.State, card.Step, card.Stability!.Value, card.Difficulty!.Value, card.Reps, card.Lapses), card.Due, card.DueAt?.UtcDateTime,
                    card.LastReview is { } last ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(last, Zone).DateTime) : null, card.LastGood, card.Exam, first);
            })], now.UtcDateTime, today, int.Parse(head[2]), int.Parse(head[3]));
            Assert.Equal(line[2], string.Join(' ', queue.Cards.Select(card => card.Id)));
            Assert.Equal(line[3], $"{queue.Counts.New} {queue.Counts.Learning} {queue.Counts.Due}");
        }
    }

    [Theory]
    [InlineData(12, 3, null, 12)]
    [InlineData(12, 3, 0, 12)]  // the day of the exam
    [InlineData(12, 3, 30, 12)]
    [InlineData(12, 3, 10, 8)]  // the first of the last two days
    [InlineData(2, 3, 10, 2)]
    [InlineData(12, 3, 2, 12)]  // good in the last days: done
    [InlineData(12, 2, 2, 1)]
    [InlineData(12, 2, 1, 12)]
    [InlineData(0, 1, 5, 0)]
    public void The_days_on_a_button_know_of_the_exam(int days, int rating, int? exam, int expected) =>
        Assert.Equal(expected, StudyQueue.DaysUntil(days, rating, Today, exam is { } left ? Today.AddDays(left) : null));

    /// <summary>A hundred random days: with the cards the server hands out the same ones come in the same order, with the same times on the buttons and the same counts.</summary>
    [Fact]
    public void A_whole_day_goes_as_at_the_server()
    {
        var lines = Lines('L');
        Assert.Equal(100, lines.Count);
        var answers = 0;
        foreach (var line in lines)
        {
            var head = line[0].Split(' ');
            var (today, moment) = (DateOnly.Parse(head[0], CultureInfo.InvariantCulture), DateTimeOffset.UnixEpoch.AddSeconds(Number(head[1])));
            var cards = line[1].Split(',', StringSplitOptions.RemoveEmptyEntries).Select(text => CardOf(text, today, moment).Card).ToList();
            var learner = new Learner(cards, Number(head[2]), Zone, [], moment);
            Assert.Equal(today, learner.Today);
            List<CardAnswer> given = [];
            foreach (var parts in line[2].Split(',').Select(text => text.Split(' ')))
            {
                Assert.Equal(parts[2..6], new[] { learner.Counts.New, learner.Counts.Learning, learner.Counts.Due, learner.Done }.Select(count => count.ToString()));
                if (parts[0] == "-")
                {
                    Assert.Null(learner.Step);
                    break;
                }
                var step = learner.Step!;
                Assert.Equal((parts[0], parts[1]), ($"{step.Card.Card}", $"{(int)step.Kind + 1}"));
                Assert.Equal(parts[6..10], step.Choices.Select(choice => Wait(choice.Days, choice.Wait)));
                if (!int.TryParse(parts.ElementAtOrDefault(10), out var rating)) break;
                moment = moment.AddSeconds(Number(parts[11]));
                given.Add(learner.Answer(rating, moment, Guid.NewGuid())!);
                answers++;
            }
            // Laid over the same cards once more: the start after the program was closed. And then all taken back.
            var again = new Learner(cards, Number(head[2]), Zone, given, moment);
            Assert.Equal(learner.Step?.Card, again.Step?.Card);
            Assert.Equal(learner.Cards, again.Cards);
            while (again.Last is not null) again.TakeBack(moment);
            Assert.Equal(new Learner(cards, 0.9, Zone, [], moment).Cards, again.Cards);
        }
        Assert.True(answers > 1000);
    }

    // ---------------------------------------------------------------------------------------- a round

    [Fact]
    public void The_card_that_is_shown_stays_until_it_is_answered()
    {
        var learner = Round(Fresh(1), Fresh(2), Fresh(3));
        learner.Answer(1, Now, Guid.NewGuid());
        Assert.Equal(new LearnCounts(2, 1, 0), learner.Counts);
        // The minute of card 1 comes while card 2 is on the screen.
        learner.Look(After(3));
        Assert.Equal(2, learner.Step!.Card.Card);
        learner.Answer(3, After(3), Guid.NewGuid());
        Assert.Equal((1, LearnKind.Learning), (learner.Step!.Card.Card, learner.Step.Kind));
    }

    [Fact]
    public void Nobody_waits_ten_minutes_for_the_last_card()
    {
        var learner = Round(Fresh(1));
        learner.Answer(3, Now, Guid.NewGuid());
        Assert.Equal([TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(10), null, null], learner.Step!.Choices.Select(choice => choice.Wait));
        Assert.Equal(0, learner.Done);
        learner.Answer(3, After(1), Guid.NewGuid());
        Assert.Null(learner.Step);
        Assert.Equal((1, new LearnCounts(0, 0, 0)), (learner.Done, learner.Counts));
        Assert.Null(learner.Answer(3, After(2), Guid.NewGuid()));
    }

    [Fact]
    public void The_next_day_goes_on_with_what_is_there()
    {
        var learner = Round(Fresh(1), Fresh(2), InReview(3));
        learner.Answer(2, Now, Guid.NewGuid()); // 3, the review
        learner.Answer(1, Now, Guid.NewGuid()); // 1
        Assert.NotNull(learner.Last);
        // 0:30 in Berlin, still Monday in UTC.
        learner.Look(After(8 * 60 + 30));
        Assert.Equal(Today.AddDays(1), learner.Today);
        Assert.Null(learner.Last);
        Assert.Equal((0, new LearnCounts(1, 1, 0)), (learner.Done, learner.Counts));
        learner.Answer(4, After(8 * 60 + 31), Guid.NewGuid()); // 2, which was still shown
        learner.Answer(4, After(8 * 60 + 32), Guid.NewGuid()); // 1
        Assert.Null(learner.Step);
        Assert.Equal(Today.AddDays(1), learner.Cards[1].LastGood);
        Assert.InRange(learner.Cards[1].Due!.Value.DayNumber - Today.DayNumber - 1, 6, 10);
        // Weeks later all of them are due again.
        learner.Look(After(60 * 24 * 60));
        Assert.Equal(new LearnCounts(0, 0, 3), learner.Counts);
    }

    [Fact]
    public void The_states_of_the_server_win_and_what_came_later_is_laid_over_them()
    {
        var learner = Round(Fresh(1), Fresh(2), Fresh(3));
        var first = learner.Answer(1, Now, Guid.NewGuid())!;
        List<CardAnswer> later = [learner.Answer(3, After(2), Guid.NewGuid())!, learner.Answer(3, After(3), Guid.NewGuid())!]; // 2, and 1 again
        Assert.Equal(3, learner.Step!.Card.Card);

        // Another device had answered card 1 as well.
        var there = new CardState(1, 1, 0, 0.5, 7, Today, After(1), Now, null, 2, 0);
        learner.Sent([first], [there], After(4));
        Assert.Equal((3, 1), (learner.Cards[0].Reps, learner.Cards[0].Step));
        Assert.Equal(3, learner.Step!.Card.Card);

        // The card nobody knows any more goes.
        learner.Sent(later, [there with { Reps = 9 }], After(5));
        Assert.Equal([1, 3], learner.Cards.Select(card => card.Card));
        Assert.Equal(9, learner.Cards[0].Reps);
    }

    [Fact]
    public void The_cards_of_the_server_keep_what_it_cannot_know()
    {
        var learner = Round(InReview(1), InReview(2), Fresh(3), Fresh(4));
        List<CardAnswer> sent = [learner.Answer(3, Now, Guid.NewGuid())!, learner.Answer(3, After(1), Guid.NewGuid())!];
        learner.Sent(sent, [.. learner.Cards.Take(2).Select(StateOf)], After(1));
        var waits = learner.Answer(3, After(2), Guid.NewGuid())!; // 3
        Assert.Equal(4, learner.Step!.Card.Card);

        // The server was asked before that; card 4 was deleted and 5 is new.
        learner.Take([Fresh(3), Fresh(5)], After(1.5), After(3));
        Assert.Equal((2, 5L, new LearnCounts(1, 1, 0)), (learner.Done, learner.Step!.Card.Card, learner.Counts));
        // An answer that arrived while the question was on its way does not come back as new.
        learner.Sent([waits], [StateOf(learner.Cards.First(card => card.Card == 3))], After(3));
        learner.Take([Fresh(3), Fresh(5)], After(1.5), After(4));
        Assert.Equal(new LearnCounts(1, 1, 0), learner.Counts);
        // What another device took back does.
        learner.Take([Fresh(3), Fresh(5)], After(5), After(6));
        Assert.Equal(new LearnCounts(2, 0, 0), learner.Counts);
    }

    [Fact]
    public void An_answer_the_server_has_already_does_not_count_twice()
    {
        var learner = Round(Fresh(1), Fresh(2));
        var answer = learner.Answer(1, Now.AddTicks(1234567), Guid.NewGuid())!;
        // It arrived, the reply was lost and the program was closed; the server keeps the moment to the millisecond.
        var there = learner.Cards[0] with { LastReview = Now.AddMilliseconds(123) };
        Assert.Equal(there, new Learner([there, Fresh(2)], 0.9, Zone, [answer], After(5)).Cards[0]);
    }

    // ---------------------------------------------------------------------------------------- the answers that wait

    [Fact]
    public void The_box_knows_what_may_have_arrived()
    {
        using var folder = new Folder();
        var box = new AnswerBox(folder.File);
        var answers = Enumerable.Range(1, 250).Select(card => new CardAnswer(card, 3, Now, Guid.NewGuid())).ToList();
        foreach (var answer in answers) box.Add(answer);
        Assert.Equal(answers, new AnswerBox(folder.File).Answers);

        var first = box.Send();
        Assert.Equal(answers.Take(AnswerBox.Most), first);
        Assert.False(box.TakeBack(answers[0]));
        box.NeverLeft();
        Assert.True(box.TakeBack(answers[0]));
        // The next one may have arrived, and that a later request did not leave says nothing about it.
        box.Send();
        box = new AnswerBox(folder.File);
        box.Send();
        box.NeverLeft();
        Assert.False(box.TakeBack(answers[1]));
        Assert.True(box.TakeBack(answers[249]));
        box.Remove(box.Send());
        Assert.Equal(answers.Skip(201).Take(48), box.Answers);
        box.Clear();
        Assert.Empty(new AnswerBox(folder.File).Answers);
    }

    // ---------------------------------------------------------------------------------------- with a server

    /// <summary>A whole round without a connection, over a closed program, until it is done; then the server has every answer once and says the same.</summary>
    [Fact]
    public async Task Without_a_connection_learning_goes_on_and_the_server_hears_of_it_later()
    {
        using var place = new TestPlace();
        LearnCounts counts;
        var answers = 3;
        using (var app = await place.ConnectAsync())
        {
            await app.Study.AskAsync(app.Study.Learn());
            place.Server.IsAway = true;
            var round = app.Study.KeptRound(1)!;
            Assert.Equal(new LearnCounts(5, 2, 0), round.Counts);
            for (var index = 0; index < answers; index++) app.Study.Answer(round, 1);
            counts = round.Counts;
            Assert.NotNull(await app.Study.SendAnswersAsync());
            await app.Study.StopAsync();
        }
        using var next = place.Start();
        next.Study.Start();
        await TestPlace.Until(() => next.Study.State == StudyState.Away);
        var learner = next.Study.KeptRound(1)!;
        Assert.Equal(counts, learner.Counts);
        for (; learner.Step is not null && answers < 100; answers++) next.Study.Answer(learner, 3);
        Assert.Equal(7, learner.Done);
        Assert.Equal(answers, next.Answers.Answers.Count);

        // The same start tries again by itself when there is a connection.
        place.Server.IsAway = false;
        await next.Study.RefreshAsync();
        await TestPlace.Until(() => next.Answers.Answers.Count == 0);
        Assert.Equal(0, next.Study.KeptRound(1)!.Counts is var left ? left.New + left.Learning + left.Due : 1);
        Assert.Equal(0, (await next.Study.AskAsync(next.Study.Deck(1))).Due);
        // Two of the cards had been answered twice before.
        Assert.Equal(answers + 4, place.Server.Rows("states").Sum(state => state["state"]!.AsObject().Int("reps")));
        await next.Study.StopAsync();
    }

    [Fact]
    public async Task An_answer_is_taken_back_here_or_at_the_server()
    {
        using var place = new TestPlace();
        using var app = await place.ConnectAsync();
        var queue = await app.Study.AskAsync(app.Study.Learn());
        var round = app.Study.KeptRound()!;
        var (card, counts) = (round.Step!.Card, round.Counts);
        place.Server.IsAway = true;
        app.Study.Answer(round, 4);
        Assert.NotNull(await app.Study.SendAnswersAsync());
        await app.Study.TakeBackAsync(round);
        Assert.Equal((card, counts), (round.Step!.Card, round.Counts));
        Assert.Empty(app.Answers.Answers);

        place.Server.IsAway = false;
        app.Study.Answer(round, 4);
        await app.Study.SendAnswersAsync();
        Assert.Equal(queue.Cards.Count - 1, app.Study.KeptRound()!.Counts is var left ? left.New + left.Learning + left.Due : 0);
        await app.Study.TakeBackAsync(round);
        Assert.Contains(place.Server.Asked, one => one is ("POST", "learn/undo", _));
        Assert.Equal((card.Card, counts), (round.Step!.Card.Card, round.Counts));
        Assert.Equal(counts, app.Study.KeptRound()!.Counts);
        await app.Study.StopAsync();
    }

    /// <summary>The server took the answer and the reply was lost: taken back only here it would count all the same.</summary>
    [Fact]
    public async Task An_answer_that_may_have_arrived_is_not_taken_back_here()
    {
        using var place = new TestPlace();
        using var app = await place.ConnectAsync();
        await app.Study.AskAsync(app.Study.Learn());
        var isLost = true;
        HttpResponseMessage Count(int cards) => FakeStudy.Json(new Answered([], new LearnCounts(cards, 0, 0)));
        place.Server.On("POST", "learn/answers", _ => isLost ? throw new HttpRequestException("lost") : Count(1));
        var round = app.Study.KeptRound()!;
        app.Study.Answer(round, 4);
        await app.Study.SendAnswersAsync();
        await Assert.ThrowsAsync<HttpRequestException>(() => app.Study.TakeBackAsync(round));
        Assert.Single(app.Answers.Answers);
        isLost = false;
        place.Server.On("POST", "learn/undo", _ => FakeStudy.Json(new Undone(round.Last!.Card, null)));
        await app.Study.TakeBackAsync(round);
        Assert.Empty(app.Answers.Answers);
        Assert.Null(round.Last);
        await app.Study.StopAsync();
    }

    /// <summary>An error is no lost connection: what waits goes with the next line to the server.</summary>
    [Fact]
    public async Task After_an_error_of_the_server_the_answers_go_with_the_next_line()
    {
        using var place = new TestPlace();
        using var app = await place.ConnectAsync();
        await app.Study.AskAsync(app.Study.Learn());
        await TestPlace.Until(() => place.Server.Asked.Any(item => item.Path == "live"));
        var isBroken = true;
        place.Server.On("POST", "learn/answers", _ => isBroken ? FakeStudy.Problem(System.Net.HttpStatusCode.InternalServerError, "error", "") : FakeStudy.Json(new Answered([], new LearnCounts(0, 0, 0))));
        app.Study.Answer(app.Study.KeptRound()!, 3);
        Assert.NotNull(await app.Study.SendAnswersAsync());
        Assert.Equal((1, StudyState.Connected), (app.Study.AnswersWaiting, app.Study.State));
        isBroken = false;
        place.Server.HangUp();
        await TestPlace.Until(() => app.Study.AnswersWaiting == 0);
        await app.Study.StopAsync();
    }

    [Fact]
    public async Task What_the_server_refuses_waits_and_goes_with_the_connection()
    {
        using var place = new TestPlace();
        using var app = await place.ConnectAsync();
        await app.Study.AskAsync(app.Study.Learn());
        place.Server.On("POST", "learn/answers", _ => FakeStudy.Invalid("answers", "Heute nicht."));
        app.Study.Answer(app.Study.KeptRound()!, 3);
        Assert.NotNull(await app.Study.SendAnswersAsync());
        Assert.Single(app.Answers.Answers);
        await app.DisconnectAsync(default);
        Assert.Empty(app.Answers.Answers);
        Assert.Null(app.Study.KeptRound());
    }

    // ---------------------------------------------------------------------------------------- helpers

    private static DateTimeOffset After(double minutes) => Now.AddMinutes(minutes);
    private static Learner Round(params LearnCard[] cards) => new(cards, 0.9, Zone, [], Now);
    private static LearnCard Fresh(long id) => new(id, 1, "front", "back", LearnKind.New, 0, 0, null, null, null, null, null, null, null, 0, 0);
    private static LearnCard InReview(long id) => Fresh(id) with { Kind = LearnKind.Due, State = 2, Stability = 10, Difficulty = 5, Due = Today, LastReview = Now.AddDays(-10), LastGood = Today.AddDays(-10), Reps = 3 };
    private static CardState StateOf(LearnCard card) => new(card.Card, card.State, card.Step, card.Stability!.Value, card.Difficulty!.Value, card.Due!.Value, card.DueAt, card.LastReview!.Value, card.LastGood, card.Reps, card.Lapses);

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
    /// <summary>"4" days or "600s".</summary>
    private static string Wait(int days, TimeSpan? wait) => wait is { } time ? $"{time.TotalSeconds}s" : $"{days}";

    /// <summary>Random histories (H), piles (Q) and days of learning (L): a letter, then parts between "|".</summary>
    private static List<string[]> Lines(char letter) => [.. File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Data", "learning.txt")).Where(line => line.StartsWith(letter)).Select(line => line[2..].Split('|'))];

    /// <summary>id deck exam, and when it was answered: state step stability difficulty reps lapses due dueAt lastReview lastGood firstReview; days from today, seconds from now.</summary>
    private static (LearnCard Card, DateOnly? First) CardOf(string text, DateOnly today, DateTimeOffset now)
    {
        var parts = text.Split(' ');
        DateOnly? Day(int index) => int.TryParse(parts[index], out var days) ? today.AddDays(days) : null;
        DateTimeOffset? Moment(int index) => double.TryParse(parts[index], CultureInfo.InvariantCulture, out var seconds) ? now.AddSeconds(seconds) : null;
        var card = Fresh(long.Parse(parts[0])) with { Deck = long.Parse(parts[1]), Exam = Day(2) };
        return parts.Length == 3 ? (card, null) : (card with
        {
            Kind = Moment(10) is null ? LearnKind.Due : LearnKind.Learning, State = int.Parse(parts[3]), Step = int.Parse(parts[4]), Stability = Number(parts[5]), Difficulty = Number(parts[6]), Reps = int.Parse(parts[7]),
            Lapses = int.Parse(parts[8]), Due = Day(9), DueAt = Moment(10), LastReview = Moment(11), LastGood = Day(12)
        }, Day(13));
    }

    private sealed class Folder : IDisposable
    {
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("matstudy-box-");
        public string File => Path.Combine(_folder.FullName, "answers.json");
        public void Dispose() => _folder.Delete(recursive: true);
    }
}
