using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Learning;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Dialogs;

namespace MatStudyDesktop.Pages;

/// <summary>The words about cards, the same ones as in the browser.</summary>
internal static class CardWords
{
    public static string Count(int cards) => cards == 1 ? T("1 Karte", "1 card") : F("{0} Karten", "{0} cards", cards);
    public static string Done => T("Für heute fertig", "Done for today");
    public static string Exam(DateOnly day) => Words.Pick(F("Arbeit: {0}", "Test: {0}", Words.Day(day)), F("Prüfung: {0}", "Exam: {0}", Words.Day(day)));
    public static string SharedBy(SharedBy shared) => shared.IsMe ? F("Geteilt mit {0}", "Shared with {0}", shared.GroupName) : F("Geteilt von {0}", "Shared by {0}", shared.Name);

    /// <summary>What there is to learn: "2 due", "5 new", or that it is done.</summary>
    public static IEnumerable<Control> Left(int due, int fresh)
    {
        if (due > 0) yield return new MatStatePill(F("{0} fällig", "{0} due", due), "clock", MatTone.Warning);
        if (fresh > 0) yield return new MatStatePill(F("{0} neu", "{0} new", fresh), "sparkles", MatTone.Info);
        if (due + fresh == 0) yield return new MatStatePill(Done, "check", MatTone.Success);
    }

    /// <summary>"10 min", "4 days", "3 months".</summary>
    public static string In(NextTime next) => next switch
    {
        { Wait: { } wait } => F("{0} Min.", "{0} min", Math.Ceiling(wait.TotalMinutes)),
        { Days: 1 } => T("1 Tag", "1 day"),
        { Days: < 60 } => F("{0} Tage", "{0} days", next.Days),
        { Days: < 730 } => F("{0} Monate", "{0} months", Math.Round(next.Days / 30.44)),
        _ => F("{0} Jahre", "{0} years", Math.Round(next.Days / 365.25))
    };
}

/// <summary>The decks and what is due today.</summary>
internal sealed class DecksPage : Page
{
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private (IReadOnlyList<Deck> Decks, LearnCounts? Left)? _shown;

    public DecksPage(MainWindow window) : base(window, T("Karteikarten", "Flashcards"))
    {
        Frame.AddHeaderButton(Ui.Icon("sliders", T("Lernen einstellen", "Learning settings"), () => Window.Open(Place.Cards, () => new CardSettingsPage(Window, ToDecks))));
        Frame.AddHeaderButton(Ui.Button("plus", T("Neuer Stapel", "New deck"), New));
        Frame.Body = _scroll;
        Show();
    }

    public override void New() => Window.Open(Place.Cards, () => new DeckForm(Window, null, ToDecks));
    private void ToDecks() => Window.Go(Place.Cards);

    public override async Task LoadAsync()
    {
        await TryAsync(async () =>
        {
            // What is answered here counts before the server says what is left. The cards themselves are kept for learning without a connection.
            await Study.SendAnswersAsync();
            await Task.WhenAll(Study.AskAsync(Study.Decks(), Left), Study.AskAsync(Study.Learn(), Left));
        }, isAsking: true);
        if (!Left.IsCancellationRequested) Show();
    }

    private void Show()
    {
        if (Study.Kept(Study.Decks()) is not { } known) return;
        var (decks, left) = (Study.AfterAnswers(known), Study.KeptRound()?.Counts);
        if (_shown is { } shown && shown.Left == left && shown.Decks.SequenceEqual(decks)) return;
        _shown = (decks, left);
        Frame.ShowTools(decks.Count > 0);
        if (decks.Count == 0)
        {
            _scroll.Content = new MatEmptyState("layers", T("Noch keine Stapel", "No decks yet"), Words.Pick(
                T("Vokabeln, Formeln, Jahreszahlen: MatStudy fragt dich ab, kurz bevor du sie vergisst.", "Vocabulary, formulas, dates: MatStudy asks you just before you forget them."),
                T("Begriffe, Formeln, Definitionen: MatStudy fragt dich ab, kurz bevor du sie vergisst.", "Terms, formulas, definitions: MatStudy asks you just before you forget them.")), Ui.Button("plus", T("Neuer Stapel", "New deck"), New, isPrimary: true));
            return;
        }
        var all = new StackPanel { Spacing = 16, Margin = new Thickness(0, 0, 16, 8) };
        var (learned, others) = (decks.Where(deck => deck.Learning).ToList(), decks.Where(deck => !deck.Learning).ToList());
        if (learned.Count > 0)
        {
            if (left is not null) all.Children.Add(Today(left));
            all.Children.Add(Grid(learned));
        }
        if (others.Count > 0)
        {
            var heading = Ui.Text(T("Lernst du noch nicht", "Not learning yet"), "MatText.SectionTitle");
            heading.Margin = new Thickness(2, learned.Count > 0 ? 8 : 0, 0, -4);
            Avalonia.Automation.AutomationProperties.SetHeadingLevel(heading, 2);
            all.Children.AddRange([heading, Grid(others)]);
        }
        _scroll.Content = all;
    }

    /// <summary>Everything of today, with the one large button.</summary>
    private Border Today(LearnCounts left)
    {
        var count = left.New + left.Learning + left.Due;
        var title = Ui.Text(count == 0 ? CardWords.Done : F("{0} für heute", "{0} for today", CardWords.Count(count))).Use(TextBlock.ForegroundProperty, "Mat.Text").Use(TextBlock.FontSizeProperty, "Mat.FontSize2xl");
        title.FontWeight = FontWeight.SemiBold;
        var words = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 64, Children = { words } };
        if (count == 0) words.Children.Add(Ui.Text(T("Heute ist nichts mehr fällig.", "Nothing more is due today."), "MatText.Muted"));
        else
        {
            var pills = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            pills.Children.AddRange(CardWords.Left(left.Due + left.Learning, left.New));
            words.Children.Add(pills);
            var learn = Ui.Button("play", T("Lernen", "Learn"), () => Window.Open(Place.Cards, () => new LearnPage(Window, null, ToDecks)), isPrimary: true).Named(T("Alle lernen", "Learn all"));
            (learn.MinHeight, learn.Padding, learn.FontSize) = (52, new Thickness(36, 0), MatTokens.Type.FsLg);
            row.Children.Add(learn.Cell(0, 1));
        }
        return new Border { Child = row, Padding = new Thickness(24, 18) }.Use(Border.BackgroundProperty, count == 0 ? "Mat.SuccessBg" : "Mat.AccentSoft").Use(Border.CornerRadiusProperty, "Mat.RadiusLg");
    }

    private CardGrid Grid(IEnumerable<Deck> decks)
    {
        var grid = new CardGrid(300, 16, 3);
        grid.Children.AddRange(decks.Select(Card));
        return grid;
    }

    private Border Card(Deck deck)
    {
        var name = Ui.Text(deck.Name).Use(TextBlock.ForegroundProperty, "Mat.Text").Use(TextBlock.FontSizeProperty, "Mat.FontSizeLg");
        (name.FontWeight, name.MaxLines, name.TextTrimming) = (FontWeight.SemiBold, 2, TextTrimming.CharacterEllipsis);
        List<string> details = [CardWords.Count(deck.Cards)];
        if (deck.ExamDate is { } day && day >= Words.Today) details.Add(CardWords.Exam(day));
        var words = new StackPanel { Spacing = 3, Margin = new Thickness(14, 2, 0, 2), Children = { name, Ui.Text(string.Join(" · ", details), "MatText.Muted") } };
        if (deck.Subject is { } subject) words.Children.Insert(0, Ui.Text(subject.Name, "MatText.Muted", wraps: false));
        if (deck.Shared is { } shared)
        {
            var by = Ui.Text(CardWords.SharedBy(shared), "MatText.Muted", wraps: false);
            by.Margin = new Thickness(7, 0, 0, 0);
            words.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { Ui.Glyph("users", size: 15), by.Cell(0, 1) } });
        }
        var bar = new Border { Width = 5, CornerRadius = new CornerRadius(2.5), Background = Ui.Colour(deck.Subject?.Color) };
        var open = (Button)Rows.Press(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { bar, words.Cell(0, 1) } }, deck.Name, () => Window.Open(Place.Cards, () => new DeckPage(Window, deck.Id, ToDecks)));
        (open.VerticalAlignment, open.VerticalContentAlignment) = (VerticalAlignment.Stretch, VerticalAlignment.Top);

        var pills = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        var foot = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinHeight = 36, Margin = new Thickness(10, 8, 8, 6), Children = { pills } };
        if (deck.Learning && deck.Cards > 0) pills.Children.AddRange(CardWords.Left(deck.Due, deck.New));
        if (!deck.Learning) foot.Children.Add(Small(Ui.Button("plus", T("Mitlernen", "Start learning"), () => Run(async () => { await Study.LearnDeckAsync(deck.Id, true, Left); await LoadAsync(); })), $"{T("Mitlernen", "Start learning")}: {deck.Name}"));
        else if (deck.Due + deck.New > 0) foot.Children.Add(Small(Ui.Button("play", T("Lernen", "Learn"), () => Window.Open(Place.Cards, () => new LearnPage(Window, deck, ToDecks))), $"{T("Lernen", "Learn")}: {deck.Name}"));
        return Ui.Card(new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Children = { open, foot.Cell(1, 0) } }, 6);
    }

    private static Control Small(Button button, string name) => button.Named(name).Cell(0, 1);
}

/// <summary>A deck with its cards, front and back beside each other.</summary>
internal sealed class DeckPage : Page
{
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly MatListToolbar _tools = new(T("Karten suchen", "Search cards"));
    private readonly StackPanel _pills = new() { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(8, 0, 0, 0) };
    private readonly MatPager _pager = new(hideWhenSingle: true);
    private readonly Button _learn, _new;
    private readonly long _id;
    private readonly Action _back;
    private Deck? _deck;
    private int _page = 1;

    public DeckPage(MainWindow window, long id, Action back) : base(window, T("Stapel", "Deck"))
    {
        (_id, _back) = (id, back);
        _new = Ui.Button("plus", T("Neue Karte", "New card"), New);
        _learn = Ui.Button("play", T("Lernen", "Learn"), () => Window.Open(Place.Cards, () => new LearnPage(Window, _deck, Again)), isPrimary: true);
        Frame.AddHeaderButton(_new);
        Frame.AddHeaderButton(_learn);
        _tools.AddItem(_pills);
        _tools.Changed += (_, _) => _ = SearchAsync(_tools.SearchText);
        _pager.PageChanged += (_, index) => { _page = index + 1; _ = LoadCardsAsync(); };
        Frame.SetToolbar(_tools);
        Frame.Body = _scroll;
        Frame.ShowTools(false);
        if ((Study.Kept(Study.Deck(id)) ?? Study.Kept(Study.Decks())?.Find(deck => deck.Id == id)) is { } known) Show(Study.AfterAnswers([known])[0]);
    }

    private string Search => _tools.SearchText;
    private void Again() => Window.Open(Place.Cards, () => new DeckPage(Window, _id, _back));

    public override void New()
    {
        if (_deck is { CanEdit: true } deck) Window.Open(Place.Cards, () => new CardForm(Window, deck, null, Again));
    }

    public override async Task LoadAsync()
    {
        await TryAsync(() => Study.SendAnswersAsync(), isAsking: true);
        await ShowAsync(Study.Deck(_id), deck => Show(Study.AfterAnswers([deck])[0]));
        await LoadCardsAsync();
    }

    private async Task SearchAsync(string words)
    {
        await Task.Delay(200);
        if (words != Search || Left.IsCancellationRequested) return;
        _page = 1;
        await LoadCardsAsync();
    }

    private Task LoadCardsAsync()
    {
        var (search, page) = (Search, _page);
        return ShowAsync(Study.Cards(_id, search, page), cards => { if (search == Search && page == _page) Show(cards); });
    }

    private void Show(Deck deck)
    {
        _deck = deck;
        Frame.Title = deck.Name;
        List<string> details = [];
        if (deck.Subject is { } subject) details.Add(subject.Name);
        details.Add(CardWords.Count(deck.Cards));
        if (deck.ExamDate is { } day && day >= Words.Today) details.Add(CardWords.Exam(day));
        if (deck.Shared is { } shared) details.Add(CardWords.SharedBy(shared));
        Frame.Subtitle = string.Join(" · ", details);
        (_new.IsVisible, _learn.IsVisible) = (deck.CanEdit, deck.Learning && deck.Due + deck.New > 0);
        _pills.Children.Clear();
        if (deck.Learning) _pills.Children.AddRange(CardWords.Left(deck.Due, deck.New));
        Frame.ShowTools(true);
        (_tools.IsVisible, var actions) = (deck.Cards > 0, new MatActionBar { Children = { Back(_back) } });
        if (!deck.Learning) actions.Children.Add(Ui.Button("play", T("Mitlernen", "Start learning"), () => Learn(true), isPrimary: true));
        if (deck.CanEdit)
        {
            actions.Children.Add(Ui.Button("paste", T("Liste einfügen", "Paste a list"), () => Window.Open(Place.Cards, () => new PastePage(Window, deck, Again))));
            actions.Children.Add(Ui.Button("edit", T("Bearbeiten", "Edit"), () => Window.Open(Place.Cards, () => new DeckForm(Window, deck, Again))));
        }
        if (deck.Shared is { IsMe: false }) actions.Children.Add(Ui.Button("copy", T("Eigene Kopie", "Keep a copy"), () => _ = KeepAsync(deck)));
        if (deck.Learning && deck.Cards > 0) actions.Children.Add(Ui.Button("pause", T("Nicht mehr lernen", "Stop learning"), () => Learn(false)));
        if (deck.Shared is { CanUnshare: true, IsMe: false } by)
            actions.Children.Add(Ui.Button("x-circle", T("Aus der Gruppe nehmen", "Remove from the group"), () => _ = UnshareAsync(by)));
        Frame.SetFooter(actions, _pager);
    }

    private void Show(List<Card> cards)
    {
        if (_deck is not { } deck) return;
        // The server does not say how many a search finds.
        var hasMore = Search.Length > 0 && cards.Count == Study.PageSize;
        _pager.Show(_page - 1, Search.Length > 0 ? 1 : (deck.Cards + Study.PageSize - 1) / Study.PageSize, deck.Cards, Study.PageSize);
        if (cards.Count == 0)
        {
            _scroll.Content = Search.Length > 0 ? Rows.Nothing(T("Keine Karte gefunden.", "No card found."))
                : new MatEmptyState("layers", T("Noch keine Karten", "No cards yet"), deck.CanEdit ? T("Füge eine hinzu oder gleich eine ganze Liste ein.", "Add one, or paste a whole list.") : F("{0} hat noch keine hinzugefügt.", "{0} has not added any yet.", deck.Shared?.Name ?? ""),
                    deck.CanEdit ? Ui.Button("plus", T("Neue Karte", "New card"), New, isPrimary: true) : null);
            return;
        }
        var list = new StackPanel { Children = { Line(Ui.Text(T("Vorderseite", "Front"), "MatText.FieldLabel"), Ui.Text(T("Rückseite", "Back"), "MatText.FieldLabel"), new Thickness(deck.CanEdit ? 11 : 10, 4, 10, 8)) } };
        foreach (var card in cards)
        {
            list.Children.Add(new Border { Height = 1 }.Use(Border.BackgroundProperty, "Mat.Border"));
            var front = Side(card.Front, "Mat.Text");
            front.FontWeight = FontWeight.Medium;
            list.Children.Add(Rows.Press(Line(front, Side(card.Back, "Mat.TextMuted"), default), $"{card.Front}: {card.Back}", deck.CanEdit ? () => Window.Open(Place.Cards, () => new CardForm(Window, deck, card, Again)) : null));
        }
        if (hasMore) list.Children.Add(Rows.Nothing(F("Mehr als {0} Treffer. Suche genauer.", "More than {0} found. Search for more words.", Study.PageSize)));
        list.Margin = new Thickness(0, 0, 0, 2);
        _scroll.Content = new Border { Child = Ui.Card(list, 10), VerticalAlignment = VerticalAlignment.Top, Padding = new Thickness(0, 0, 16, 8) };
    }

    private static TextBlock Side(string text, string colour)
    {
        var words = Ui.Text(text).Use(TextBlock.ForegroundProperty, colour);
        (words.MaxLines, words.TextTrimming, words.VerticalAlignment) = (3, TextTrimming.CharacterEllipsis, VerticalAlignment.Center);
        return words;
    }

    private static Grid Line(TextBlock front, TextBlock back, Thickness margin)
    {
        back.Margin = new Thickness(24, 0, 0, 0);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), MinHeight = 24, Margin = margin, Children = { front, back.Cell(0, 1) } };
    }

    private void Learn(bool on) => Run(async () =>
    {
        Show(await Study.LearnDeckAsync(_id, on, Left));
    });

    private async Task KeepAsync(Deck deck)
    {
        if (!await ConfirmDialog.AskAsync(Window, T("Eigene Kopie", "Keep a copy"), T("Eigene Kopie anlegen? Sie bleibt, wenn der Stapel aus der Gruppe verschwindet.", "Make a copy of your own? It stays when the deck is taken out of the group."), T("Kopie anlegen", "Make a copy"))) return;
        Deck? copy = null;
        if (await TryAsync(async () => copy = await Study.KeepDeckAsync(deck.Id, Left))) Window.Open(Place.Cards, () => new DeckPage(Window, copy!.Id, _back));
    }

    private async Task UnshareAsync(SharedBy shared)
    {
        if (await ConfirmDialog.AskAsync(Window, T("Aus der Gruppe nehmen", "Remove from the group"), F("Aus „{0}“ nehmen? Wer es eingetragen hat, behält es.", "Remove this from “{0}”? Its author keeps it.", shared.GroupName), T("Herausnehmen", "Remove"), isDestructive: true)
            && await TryAsync(() => Study.UnshareDeckAsync(_id, Left))) Window.Go(Place.Cards);
    }
}

/// <summary>A deck that is new or changed.</summary>
internal sealed class DeckForm : Page
{
    private readonly Deck? _item;
    private readonly long? _subject, _exam;
    private bool _isThere;

    public DeckForm(MainWindow window, Deck? item, Action back, long? subject = null, long? exam = null) : base(window, item is null ? T("Neuer Stapel", "New deck") : T("Stapel bearbeiten", "Edit the deck"))
    {
        (_item, _subject, _exam) = (item, item?.Subject?.Id ?? subject, item?.Exam ?? exam);
        _name = new TextBox { Text = item?.Name ?? "", MaxLength = 80, Watermark = Words.Pick(T("z. B. Englisch Unit 3", "e.g. English unit 3"), T("z. B. Statistik: Begriffe", "e.g. Statistics: terms")) };
        Deck? saved = null;
        var save = Save(async () => saved = await Study.SaveDeckAsync(_item?.Id, new DeckInput(_name.Text ?? "", _subjects!.Chosen, _exams!.Chosen, _groups!.Chosen), Left),
            () => { if (_item is null) Window.Open(Place.Cards, () => new DeckPage(Window, saved!.Id, back)); else back(); });
        var delete = item is null ? null : Delete(T("Stapel löschen", "Delete the deck"),
            item.Shared is { } shared ? F("Stapel mit allen Karten löschen, auch für die anderen in „{0}“?", "Delete the deck with all its cards, also for the others in “{0}”?", shared.GroupName) : T("Stapel mit allen Karten löschen?", "Delete the deck with all its cards?"),
            () => Study.DeleteDeckAsync(item.Id, Left), () => Window.Go(Place.Cards));
        Frame.SetFooter(MatPage.FormActions(save, Back(back), delete));
    }

    private readonly TextBox _name;
    private Choice<long?>? _subjects, _exams, _groups;

    public override Task LoadAsync() => _isThere ? Task.CompletedTask : TryAsync(async () =>
    {
        var (subjects, exams) = (KnownAsync(Study.Subjects()), KnownAsync(Study.Exams()));
        await Task.WhenAll(subjects, exams);
        Show(subjects.Result, exams.Result);
    });

    private void Show(List<Subject> subjects, List<Exam> exams)
    {
        _isThere = true;
        // What was chosen in another term or for an exam that is over stays.
        List<(long?, string)> names = [(null, Words.Pick(T("Kein Fach", "No subject"), T("Kein Modul", "No module"))), .. subjects.Select(subject => ((long?)subject.Id, subject.Name))];
        if (_item?.Subject is { Id: { } old } kept && subjects.TrueForAll(subject => subject.Id != old)) names.Add((old, kept.Name));
        List<(long?, string)> days = [(null, T("Keine", "None")), .. exams.Select(exam => ((long?)exam.Id, $"{exam.Title} · {Words.Day(exam.Date)}"))];
        if (_item is { Exam: { } past, ExamDate: { } day } && exams.TrueForAll(exam => exam.Id != past)) days.Add((past, Words.Day(day)));
        _subjects = new Choice<long?>(Words.Subject, names, _subject ?? exams.Find(exam => exam.Id == _exam)?.Subject?.Id);
        _exams = new Choice<long?>(Words.Pick(T("Für die Arbeit", "For the test"), T("Für die Prüfung", "For the exam")), days, _exam);
        _exams.SelectionChanged += (_, _) => { if (_subjects.Chosen is null) _subjects.Choose(exams.Find(exam => exam.Id == _exams.Chosen)?.Subject?.Id); };
        _groups = Controls.Choices.Group(Study, _item?.Shared?.Group);
        var form = new StackPanel { Spacing = 16, Children = { Fields.Add("name", T("Name", "Name"), _name), MatFormFields.Pair(Fields.Add("subject", Words.Subject, _subjects), Fields.Add("exam", Words.Pick(T("Für die Arbeit", "For the test"), T("Für die Prüfung", "For the exam")), _exams, T("Davor kommen alle Karten noch einmal dran.", "All cards come once more before it."))) } };
        var group = Fields.Add("group", T("Teilen mit", "Share with"), _groups);
        if (_groups.ItemCount > 1) form.Children.Add(group);
        Frame.Body = MatPage.FormBody(form);
        if (_item is null) _name.Focus();
    }
}

/// <summary>A card that is new or changed; one after the other for somebody who types a whole list of words.</summary>
internal sealed class CardForm : Page
{
    private readonly TextBox _front, _back;
    private readonly Deck _deck;
    private readonly Card? _item;
    private int _added;

    public CardForm(MainWindow window, Deck deck, Card? item, Action back) : base(window, item is null ? T("Neue Karte", "New card") : T("Karte bearbeiten", "Edit the card"), deck.Name)
    {
        (_deck, _item, _front, _back) = (deck, item, Box(item?.Front, 1000), Box(item?.Back, 2000));
        var (front, second) = (Fields.Add("front", T("Vorderseite", "Front"), _front), Fields.Add("back", T("Rückseite", "Back"), _back));
        Frame.Body = MatPage.FormBody(new SideBySide(front, second, 520), 1000);

        var save = Save(StoreAsync, back);
        var next = Ui.Button("plus", T("Speichern und weiter", "Save and next"), () => Run(NextAsync));
        ToolTip.SetTip(next, OperatingSystem.IsMacOS() ? "⌘↩" : T("Strg+Eingabe", "Ctrl+Enter"));
        var delete = item is null ? null : Delete(T("Karte löschen", "Delete the card"), T("Diese Karte löschen?", "Delete this card?"), () => Study.DeleteCardAsync(item.Id, Left), back);
        Frame.SetFooter(item is null ? new MatActionBar { Children = { save, next, Back(back) } } : MatPage.FormActions(save, Back(back), delete));
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control)) return;
            e.Handled = true;
            (item is null ? next : save).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }, RoutingStrategies.Tunnel);
        AttachedToVisualTree += (_, _) => _front.Focus();
    }

    private static TextBox Box(string? text, int most) => new() { Text = text ?? "", MaxLength = most, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 168, FontSize = MatTokens.Type.FsLg, Padding = new Thickness(14, 12) };
    private Task StoreAsync() => Study.SaveCardAsync(_deck.Id, _item?.Id, _front.Text ?? "", _back.Text ?? "", Left);

    private async Task NextAsync()
    {
        await StoreAsync();
        (_front.Text, _back.Text) = ("", "");
        _front.Focus();
        Frame.Message.Show(F("{0} hinzugefügt.", "{0} added.", CardWords.Count(++_added)), MatInfoSeverity.Success);
    }
}

/// <summary>Many cards at once, one a line, with what becomes of them beside it.</summary>
internal sealed class PastePage : Page
{
    private readonly TextBox _text = new() { AcceptsReturn = true, AcceptsTab = true, TextWrapping = TextWrapping.Wrap, MinHeight = 300, MaxHeight = 460, Watermark = T("der Hund; the dog\ndie Katze; the cat", "the dog; der Hund\nthe cat; die Katze") };
    private readonly TextBlock _count = Ui.Text("", "MatText.SectionTitle");
    private readonly StackPanel _preview = new();

    public PastePage(MainWindow window, Deck deck, Action back) : base(window, T("Liste einfügen", "Paste a list"), deck.Name)
    {
        var text = Fields.Add("text", T("Eine Karte pro Zeile", "One card per line"), _text, T("Vorderseite; Rückseite. Oder aus einer Tabelle mit zwei Spalten kopiert.", "Front; back. Or copied from a spreadsheet with two columns."));
        var right = new StackPanel { Spacing = 8, Margin = new Thickness(0, 24, 0, 0), Children = { _count, _preview } };
        Frame.Body = MatPage.FormBody(new SideBySide(text, right, 520), 1100);
        Pasted? pasted = null;
        var add = Save(async () => pasted = await Study.PasteCardsAsync(deck.Id, _text.Text ?? "", Left), () =>
        {
            if (pasted!.BadLines.Count == 0) back();
            else KeepBadLines(pasted);
        }, T("Hinzufügen", "Add"), "plus");
        Frame.SetFooter(MatPage.FormActions(add, Back(back)));
        _text.TextChanged += (_, _) => Show();
        AttachedToVisualTree += (_, _) => _text.Focus();
        Show();
    }

    /// <summary>What was no card stays here to be mended.</summary>
    private void KeepBadLines(Pasted pasted)
    {
        var lines = (_text.Text ?? "").ReplaceLineEndings("\n").Split('\n');
        _text.Text = string.Join('\n', pasted.BadLines.Select(line => lines[line - 1]));
        var which = Words.Names(pasted.BadLines.Take(8).Select(line => line.ToString(Culture))) + (pasted.BadLines.Count > 8 ? " …" : "");
        var words = pasted.BadLines.Count == 1 ? F("{0} hinzugefügt. Zeile {1} steht noch hier: Es fehlt das Semikolon.", "{0} added. Line {1} is still here: it has no semicolon.", CardWords.Count(pasted.Added), which)
            : F("{0} hinzugefügt. Die Zeilen {1} stehen noch hier: Es fehlt das Semikolon.", "{0} added. Lines {1} are still here: they have no semicolon.", CardWords.Count(pasted.Added), which);
        Frame.Message.Show(words, MatInfoSeverity.Warning);
    }

    /// <summary>The same reading as at the server, so that a wrong column is seen before.</summary>
    private void Show()
    {
        var read = CardText.Read(_text.Text, 1000, 2000);
        _count.Text = CardWords.Count(read.Cards.Count);
        _count.IsVisible = read.Cards.Count > 0;
        _preview.Children.Clear();
        foreach (var (front, back) in read.Cards.Take(8))
        {
            var (one, two) = (Ui.Text(front, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text"), Ui.Text(back, "MatText.Muted", wraps: false));
            (one.FontWeight, two.Margin) = (FontWeight.Medium, new Thickness(16, 0, 0, 0));
            _preview.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), Margin = new Thickness(0, 5), Children = { one, two.Cell(0, 1) } });
        }
        if (read.Cards.Count > 8) _preview.Children.Add(Ui.Text(F("und {0} weitere", "and {0} more", read.Cards.Count - 8), "MatText.Faint"));
        if (read.BadLines.Count == 0) return;
        var bad = Ui.Text(read.BadLines.Count == 1 ? F("In Zeile {0} fehlt ein Semikolon.", "Line {0} has no semicolon.", read.BadLines[0]) : F("In {0} Zeilen fehlt ein Semikolon.", "{0} lines have no semicolon.", read.BadLines.Count)).Use(TextBlock.ForegroundProperty, "Mat.WarningText");
        bad.Margin = new Thickness(0, 6, 0, 0);
        _preview.Children.Add(bad);
    }
}

/// <summary>How many new cards a day, and how well they are to be known.</summary>
internal sealed class CardSettingsPage : Page
{
    public CardSettingsPage(MainWindow window, Action back) : base(window, T("Lernen einstellen", "Learning settings"))
    {
        var now = Study.Me?.Cards ?? new CardSettings(20, 0.9m);
        var perDay = new NumericUpDown { Value = now.PerDay, Minimum = 0, Maximum = 200, Increment = 5, FormatString = "0", Width = 160, HorizontalAlignment = HorizontalAlignment.Left }.Named(T("Neue Karten am Tag", "New cards a day"));
        var sure = new Choice<decimal>(T("Wie sicher willst du sein?", "How sure do you want to be?"), new[] { 0.8m, 0.85m, 0.9m, 0.95m, now.Retention }.Distinct().Order().Select(part => (part, part.ToString("P0", Culture))), now.Retention) { Width = 160, HorizontalAlignment = HorizontalAlignment.Left };
        Frame.Body = MatPage.FormBody(new StackPanel
        {
            Spacing = 16,
            Children = { Fields.Add("perDay", T("Neue Karten am Tag", "New cards a day"), perDay), Fields.Add("retention", T("Wie sicher willst du sein?", "How sure do you want to be?"), sure, T("Je sicherer, desto öfter kommt eine Karte.", "The surer, the more often a card comes.")) }
        });
        Frame.SetFooter(MatPage.FormActions(Save(() => Study.SaveCardSettingsAsync(new CardSettings((int)(perDay.Value ?? 0), sure.Chosen), Left), back), Back(back)));
    }
}
