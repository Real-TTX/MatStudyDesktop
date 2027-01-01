using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Pages;
using static MatStudyDesktop.Core.Infrastructure.CoreLanguage;

namespace MatStudyDesktop.Tests;

/// <summary>Flashcards in the window: the decks, their cards, and learning them.</summary>
public sealed class CardsTests : WindowTest
{
    private const string Anna = "Englisch Unit 4";

    private static Deck DeckOf(MatStudyApp app, long id) => app.Study.Kept(app.Study.Decks())!.First(deck => deck.Id == id);
    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers = RawInputModifiers.None) => window.KeyPress(key, modifiers, PhysicalKey.None, null);
    private static List<string> Pressable(Window window) => [.. window.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible).Select(Name).OfType<string>()];
    private static IEnumerable<(string Method, string Path, string Body)> Changes(TestPlace place) => place.Server.Asked.Where(one => one.Method != "GET" && !one.Path.StartsWith("device", StringComparison.Ordinal));
    private static Choice<long?> Choice(Window window, string name) => window.GetVisualDescendants().OfType<Choice<long?>>().First(choice => Name(choice) == name);

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Every_page_opens_wide_and_narrow(string language) => Run(language, async (_, app, window) =>
    {
        window.Go(Place.Cards);
        await Says(window, Anna, "Biologie: Die Zelle", "Weimarer Republik");
        await Shot(window, "50-decks");
        var english = DeckOf(app, 1);
        void Back() => window.Go(Place.Cards);
        (string Name, Func<Page> Make, string Word)[] pages =
        [
            ("51-deck", () => new DeckPage(window, 1, Back), "drought"), ("52-deck-of-ben", () => new DeckPage(window, 3, Back), "Weimarer Republik"), ("53-new-deck", () => new DeckForm(window, null, Back), "Name"),
            ("54-edit-deck", () => new DeckForm(window, english, Back), "Name"), ("55-new-card", () => new CardForm(window, english, null, Back), Anna),
            ("56-edit-card", () => new CardForm(window, english, new Card(4, 1, "to protect", "schützen"), Back), Anna), ("57-paste", () => new PastePage(window, english, Back), Anna),
            ("58-settings", () => new CardSettingsPage(window, Back), T("Neue Karten am Tag", "New cards a day")), ("59-learn", () => new LearnPage(window, null, Back), T("Antwort zeigen", "Show the answer"))
        ];
        foreach (var (name, make, word) in pages)
        {
            window.Open(Place.Cards, make);
            await Says(window, word);
            await Shot(window, name);
            if (name != "59-learn") continue;
            Press(window, Key.Space);
            await Shot(window, "60-learn-open");
        }
        Narrow(window);
        window.Go(Place.Cards);
        await Says(window, Anna);
        await Shot(window, "50-narrow-decks");
        foreach (var (name, make, word) in pages)
        {
            window.Open(Place.Cards, make);
            await Says(window, word);
            await Shot(window, name.Insert(3, "narrow-"));
            if (name != "59-learn") continue;
            Press(window, Key.Space);
            await Shot(window, "60-narrow-learn-open");
        }
    });

    // ---------------------------------------------------------------------------------------- learning

    [Fact]
    public Task Learning_goes_with_the_keys_until_it_is_done() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Cards);
        await PressAsync(window, "Alle lernen");
        // The learning steps whose minute has come are first.
        await Says(window, "to protect", "Noch 11", Anna, "2 fällig");
        Assert.DoesNotContain("schützen", Texts(window));
        Press(window, Key.D3);
        Assert.Contains("to protect", Texts(window));
        Press(window, Key.Space);
        await Says(window, "schützen", "Nochmal", "1 Min.", "10 Min.");
        Press(window, Key.D4);
        await Says(window, "drought", "Noch 10");
        await Until(() => Changes(place).Any(one => one.Path == "learn/answers"));
        Assert.Contains("\"rating\":4", Changes(place).Single().Body);

        Press(window, Key.Z, Command);
        await Says(window, "to protect", "Noch 11");
        await Until(() => Changes(place).Any(one => one.Path == "learn/undo"));
        // Only what was answered here comes "again".
        Press(window, Key.Space);
        Press(window, Key.D1);
        await Says(window, "drought", "1 gleich noch mal", "1 fällig");

        for (var round = 0; round < 60 && !Texts(window).Contains("Für heute fertig"); round++)
        {
            Press(window, Key.Space);
            Press(window, Key.D3);
            await Task.Delay(5);
        }
        await Says(window, "Für heute fertig");
        Assert.Contains(Texts(window), text => text?.StartsWith("11 Karten gelernt. Die erste davon kommt", StringComparison.Ordinal) == true);
        await Shot(window, "61-done");
        Assert.Null(await app.Study.SendAnswersAsync());
        Assert.Empty(app.Answers.Answers);
        await PressAsync(window, "Zu den Stapeln");
        await Until(() => window.Current is DecksPage);
        await Says(window, "Heute ist nichts mehr fällig.");
        await Shot(window, "62-decks-done");
    });

    [Fact]
    public Task Learning_goes_on_without_a_connection() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Cards);
        await Says(window, "11 Karten für heute");
        await Until(() => app.Study.KeptRound() is not null);
        place.Server.IsAway = true;
        await PressAsync(window, "Lernen: " + Anna);
        await Says(window, "to protect", "Noch 7");
        Press(window, Key.Space);
        Press(window, Key.D4);
        await Says(window, "drought", "Keine Verbindung. Deine Antworten werden gesendet, sobald sie wieder da ist.");
        await Shot(window, "63-learn-away");
        Assert.Single(app.Answers.Answers);
        // The decks count with what waits.
        await PressAsync(window, "Zurück");
        await Says(window, "10 Karten für heute");
        Assert.Equal(1, app.Study.AfterAnswers([DeckOf(app, 1)])[0].Due);
        Assert.Equal(1, app.Study.KeptRound()!.Counts is var left ? left.Due + left.Learning : 0);
        place.Server.IsAway = false;
        await app.Study.RefreshAsync();
        await Until(() => app.Answers.Answers.Count == 0);
        Assert.Single(place.Server.Rows("states"));
    });

    [Fact]
    public Task A_card_is_mended_while_learning_and_comes_again() => Run("de", async (place, _, window) =>
    {
        window.Go(Place.Cards);
        await PressAsync(window, "Lernen: " + Anna);
        await Says(window, "to protect");
        await PressAsync(window, "Karte bearbeiten");
        await Until(() => Boxes(window).Count(box => box.Text == "schützen") == 1);
        Boxes(window).First(box => box.Text == "schützen").Text = "beschützen";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is LearnPage);
        await Until(() => !place.Server.Asked[^1].Path.StartsWith("cards", StringComparison.Ordinal));
        Press(window, Key.Space);
        await Says(window, "beschützen");
        Assert.Equal("cards/4", Changes(place).Single().Path);
    });

    [Fact]
    public Task Nothing_to_learn_says_so_and_a_deck_with_nothing_leads_to_the_others() => Run("de", async (_, app, window) =>
    {
        window.Go(Place.Cards);
        await Says(window, "Weimarer Republik");
        window.Open(Place.Cards, () => new LearnPage(window, DeckOf(app, 3), () => window.Go(Place.Cards)));
        await Says(window, "Heute ist nichts fällig.");
        await PressAsync(window, "Alle lernen");
        await Says(window, "to protect");
    });

    [Fact]
    public Task Formulas_and_long_texts_are_shown_as_they_are() => Run("de", async (_, _, window) =>
    {
        window.Open(Place.Cards, () => new LearnPage(window, null, () => window.Go(Place.Cards)));
        await Says(window, "Mitternachtsformel: $x = \\frac{-b}{2a}$");
        Press(window, Key.Space);
        await Shot(window, "64-learn-long");
        Narrow(window);
        await Shot(window, "64-narrow-learn-long");
    }, before: server => MakeLong(server, 1, 12));

    [Fact]
    public Task A_long_card_opens_at_its_back_and_the_keys_scroll_it() => Run("de", async (_, _, window) =>
    {
        Narrow(window);
        window.Open(Place.Cards, () => new LearnPage(window, null, () => window.Go(Place.Cards)));
        await Until(() => Texts(window).Exists(text => text?.StartsWith("Mitternachtsformel", StringComparison.Ordinal) == true));
        ScrollViewer Text() => window.GetVisualDescendants().OfType<ScrollViewer>().Single(one => one.Content is StackPanel { Spacing: 26 });
        Assert.Equal(0, Text().Offset.Y);
        Press(window, Key.Space);
        await Shot(window, "64-narrow-learn-back");
        var back = Text().GetVisualDescendants().OfType<TextBlock>().Last();
        Assert.InRange(back.TranslatePoint(default, Text())!.Value.Y, 0, 60);
        var at = Text().Offset.Y;
        Press(window, Key.Down);
        var line = Text().Offset.Y;
        Press(window, Key.PageDown);
        var read = Text().Offset.Y;
        Assert.True(at < line && line < read);
        // An answer of the server draws the page anew.
        await window.Current!.LoadAsync();
        Assert.Equal(read, Text().Offset.Y);
        Press(window, Key.PageUp);
        Press(window, Key.Up);
        Assert.True(Text().Offset.Y < line);
        Press(window, Key.D3);
        await Says(window, "drought");
    }, before: server => MakeLong(server, 8, 12));

    private static void MakeLong(FakeStudy server, int front, int back)
    {
        var card = server.Rows("queue")[0];
        (card["front"], card["back"]) = (string.Join(' ', Enumerable.Repeat("Mitternachtsformel: $x = \\frac{-b}{2a}$", front)), string.Join(' ', Enumerable.Repeat("Sie löst jede quadratische Gleichung, sobald alles auf einer Seite steht.", back)));
    }

    // ---------------------------------------------------------------------------------------- decks

    [Fact]
    public Task A_deck_is_made_for_an_exam_and_shared_and_deleted() => Run("de", async (place, _, window) =>
    {
        window.Go(Place.Cards);
        await Says(window, Anna);
        window.Current!.New();
        await Says(window, "Name");
        await Until(() => FormBox(window, "Name").IsFocused);
        await PressAsync(window, "Speichern");
        await Says(window, "Bitte dieses Feld ausfüllen.");
        await Shot(window, "65-deck-refused");
        Boxes(window).First().Text = "Vokabeln";
        var exams = Choice(window, "Für die Arbeit");
        exams.SelectedIndex = 1;
        // The subject follows from the exam.
        Assert.NotNull(Choice(window, "Fach").Chosen);
        Choice(window, "Teilen mit").Choose(1);
        await PressAsync(window, "Speichern");
        await Says(window, "Vokabeln", "Noch keine Karten");
        await Shot(window, "66-empty-deck");
        var made = place.Server.Rows("decks")[^1];
        Assert.Equal("Klasse 9b", made["shared"]!.AsObject().Text("groupName"));
        Assert.Equal(exams.Chosen, made.Id("exam"));
        window.Open(Place.Cards, () => new DeckForm(window, new Deck(made.Id("id")!.Value, "Vokabeln", null, null, null, 0, 0, 0, true, null, true), () => { }));
        await PressAsync(window, "Stapel löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is DecksPage);
        Assert.DoesNotContain(made, place.Server.Rows("decks"));
    });

    /// <summary>Saved is only a form that is there.</summary>
    [Fact]
    public Task A_deck_cannot_be_saved_before_the_subjects_are_known() => Run("de", async (place, _, window) =>
    {
        var silence = new TaskCompletionSource();
        place.Server.Silence = silence.Task;
        window.Open(Place.Cards, () => new DeckForm(window, null, () => window.Go(Place.Cards)));
        await Says(window, "Zurück");
        Assert.DoesNotContain("Speichern", Pressable(window));
        place.Server.IsAway = true;
        silence.SetResult();
        await Until(() => Texts(window).Exists(text => text?.StartsWith("Keine Verbindung zu MatStudy.", StringComparison.Ordinal) == true));
        Assert.DoesNotContain("Speichern", Pressable(window));
    });

    /// <summary>The subject of another term and an exam that is over are in no list of the form, and saving does not take them away.</summary>
    [Fact]
    public Task Changing_the_name_loses_nothing() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Cards);
        await Says(window, Anna);
        window.Open(Place.Cards, () => new DeckForm(window, DeckOf(app, 1), () => window.Go(Place.Cards)));
        await Says(window, "Name");
        Boxes(window).First().Text = "Unit 4";
        await PressAsync(window, "Speichern");
        await Says(window, "Unit 4");
        Assert.Contains("\"subject\":3,\"exam\":2,\"group\":null", Changes(place).Single().Body);
    }, before: server =>
    {
        server.On("GET", "subjects", _ => FakeStudy.Json(Array.Empty<Subject>()));
        server.On("GET", "exams", _ => FakeStudy.Json(Array.Empty<Exam>()));
    });

    /// <summary>Ben has shared a deck: Anna learns it, keeps a copy, and as the one who runs the group takes it out. She changes nothing in it.</summary>
    [Fact]
    public Task The_deck_of_somebody_else_is_learned_and_kept_but_not_changed() => Run("de", async (place, _, window) =>
    {
        window.Go(Place.Cards);
        await PressAsync(window, "Mitlernen: Weimarer Republik");
        await PressAsync(window, "Lernen: Weimarer Republik");
        await Until(() => window.Current is LearnPage);
        Assert.DoesNotContain("Karte bearbeiten", Pressable(window));
        window.Go(Place.Cards);
        await PressAsync(window, "Weimarer Republik");
        await Says(window, "Geschichte · 4 Karten · Geteilt von Ben");
        Assert.Empty(Pressable(window).Intersect(["Neue Karte", "Liste einfügen", "Bearbeiten"]));
        window.Current!.New();
        Assert.IsType<DeckPage>(window.Current);
        await PressAsync(window, "Nicht mehr lernen");
        await PressAsync(window, "Mitlernen");
        await PressAsync(window, "Eigene Kopie");
        await AnswerAsync(window, "Kopie anlegen");
        await PressAsync(window, "Bearbeiten");
        window.Open(Place.Cards, () => new DeckPage(window, 3, () => { }));
        await PressAsync(window, "Aus der Gruppe nehmen");
        await AnswerAsync(window, "Herausnehmen");
        await Until(() => window.Current is DecksPage);
        Assert.Null(place.Server.Find("decks", 3));
        Assert.Equal(["decks/3/learn", "decks/3/learn", "decks/3/learn", "decks/3/keep", "decks/3/unshare"], Changes(place).Select(one => one.Path));
    });

    // ---------------------------------------------------------------------------------------- cards

    [Fact]
    public Task Cards_are_added_one_after_the_other_changed_and_deleted() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Cards);
        await PressAsync(window, Anna);
        await Says(window, "drought");
        window.Current!.New();
        await Says(window, "Neue Karte");
        List<TextBox> Sides() => [.. Boxes(window).Where(box => box.AcceptsReturn)];
        await Until(() => Sides()[0].IsFocused);
        Sides()[0].Text = "flood";
        await PressAsync(window, "Speichern und weiter");
        await Says(window, "Bitte dieses Feld ausfüllen.");
        Assert.Equal("flood", Sides()[0].Text);
        Sides()[1].Text = "Flut";
        Press(window, Key.Enter, Command);
        await Says(window, "1 Karte hinzugefügt.");
        await Shot(window, "67-card-added");
        (Sides()[0].Text, Sides()[1].Text) = ("storm", "Sturm");
        // Pressed twice while the server takes its time, and already at the next card.
        var silence = new TaskCompletionSource();
        place.Server.Silence = silence.Task;
        Press(window, Key.Enter, Command);
        Press(window, Key.Enter, Command);
        Sides()[0].Text = "drizzle";
        silence.SetResult();
        await Says(window, "2 Karten hinzugefügt.");
        Assert.Equal(("drizzle", ""), (Sides()[0].Text, Sides()[1].Text));
        Assert.Single(place.Server.Rows("cards"), card => card.Text("front") == "storm");
        Sides()[1].Text = "Nieselregen";
        await PressAsync(window, "Speichern");
        await Says(window, "flood", "storm", "drizzle", "Englisch · 17 Karten · Arbeit: Mo, 18. Januar");

        await PressAsync(window, "flood: Flut");
        await PressAsync(window, "Karte löschen");
        await AnswerAsync(window, "Löschen");
        await Says(window, "storm");
        Assert.Equal(16, place.Server.Rows("cards").Count(card => card.Id("deck") == 1));
    });

    [Fact]
    public Task A_list_is_pasted_and_what_was_no_card_stays() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Cards);
        await PressAsync(window, Anna);
        await PressAsync(window, "Liste einfügen");
        await Until(() => Boxes(window).Any(box => box.AcceptsReturn));
        var text = Boxes(window).First(box => box.AcceptsReturn);
        await Until(() => text.IsFocused);
        text.Text = "der Hund; the dog\ndie Katze\tthe cat\n\nkein Trenner\nder Vogel - the bird\nnoch einer";
        await Says(window, "3 Karten", "In 2 Zeilen fehlt ein Semikolon.");
        await Shot(window, "68-paste");
        // The line numbers of the answer are those of what was sent, whatever stands in the field by then.
        var silence = new TaskCompletionSource();
        place.Server.Silence = silence.Task;
        await PressAsync(window, "Hinzufügen");
        text.Text = "";
        silence.SetResult();
        await Says(window, "3 Karten hinzugefügt. Die Zeilen 4 und 6 stehen noch hier: Es fehlt das Semikolon.");
        Assert.Equal("kein Trenner\nnoch einer", text.Text);
        await Shot(window, "69-paste-bad-lines");
        text.Text = "kein Trenner; no separator";
        await PressAsync(window, "Hinzufügen");
        await Says(window, "no separator");
        Assert.Equal(18, place.Server.Rows("cards").Count(card => card.Id("deck") == 1));
    });

    [Fact]
    public Task A_long_deck_has_pages_and_a_search() => Run("de", async (_, app, window) =>
    {
        window.Go(Place.Cards);
        await PressAsync(window, Anna);
        await Says(window, "Wort 1", "1–50 von 134");
        await Shot(window, "70-long-deck");
        window.GetVisualDescendants().OfType<MatDesktop.MatPager>().Single().NextButton.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        await Says(window, "Wort 100", "51–100 von 134");
        var search = Boxes(window).First(box => !box.AcceptsReturn);
        search.Text = "wort";
        await Says(window, "Wort 1", "Mehr als 50 Treffer. Suche genauer.");
        search.Text = "drought";
        await Until(() => Texts(window).Contains("drought") && !Texts(window).Contains("Wort 1"));
        search.Text = "gibt es nicht";
        await Says(window, "Nichts gefunden");
        await Shot(window, "71-no-match");
        await PressAsync(window, "Zurücksetzen");
        await Says(window, "Wort 1");
        Assert.Equal("", search.Text);
    }, before: server => server.Rows("cards").InsertRange(0, Enumerable.Range(1, 120).Select(number => new System.Text.Json.Nodes.JsonObject { ["id"] = 5000 + number, ["deck"] = 1, ["front"] = $"Wort {number}", ["back"] = $"word {number}" })));

    // ---------------------------------------------------------------------------------------- the rest

    [Fact]
    public Task The_settings_are_saved_and_a_refusal_stands_at_its_field() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Cards);
        await PressAsync(window, "Lernen einstellen");
        await Until(() => window.GetVisualDescendants().OfType<NumericUpDown>().Any());
        window.GetVisualDescendants().OfType<NumericUpDown>().Single().Value = 30;
        place.Server.Refuses = ("retention", "Bitte 80 bis 95 %.");
        await PressAsync(window, "Speichern");
        await Says(window, "Bitte 80 bis 95 %.");
        window.GetVisualDescendants().OfType<Choice<decimal>>().Single().Choose(0.95m);
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is DecksPage);
        Assert.Equal(new CardSettings(30, 0.95m), app.Study.Me!.Cards);
    });

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Who_has_no_decks_begins_with_one(string language) => Run(language, async (_, _, window) =>
    {
        window.Go(Place.Cards);
        await Says(window, T("Noch keine Stapel", "No decks yet"));
        await Shot(window, "72-no-decks");
        await PressAsync(window, T("Neuer Stapel", "New deck"));
        await Until(() => window.Current is DeckForm);
    }, before: server => { server.Empty(); });

    [Fact]
    public Task Lena_learns_for_an_exam() => Run("de", async (_, app, window) =>
    {
        window.Go(Place.Cards);
        await Says(window, "Statistik: Begriffe", "7 Karten · Prüfung: Di, 2. März", "Geteilt mit Lerngruppe Statistik");
        await Shot(window, "73-decks-of-lena");
        await PressAsync(window, "Statistik: Begriffe");
        await Says(window, "p-Wert");
        await PressAsync(window, "Bearbeiten");
        await Says(window, "Modul", "Für die Prüfung");
        await Shot(window, "74-edit-deck-of-lena");
    }, isStudent: true);
}
