using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Learning;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>One card after the other, with four answers. Space shows the back, 1 to 4 answer, Ctrl+Z takes back.</summary>
internal sealed class LearnPage : Page
{
    /// <summary>A line longer than this is no longer read at a glance.</summary>
    private const double Widest = 820;
    /// <summary>So many letters stand in the middle, more than that is a text.</summary>
    private const int Short = 160;
    private static readonly KeyModifiers Command = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
    private readonly Deck? _deck;
    private readonly Action _back;
    private readonly Button _undo, _edit;
    private Learner? _round;
    private long? _card;
    private bool _isOpen, _wasOpen, _isUndoing;
    /// <summary>Scrolls a card that is a text; a short one has none.</summary>
    private ScrollViewer? _text;

    /// <param name="deck">null: everything the person learns.</param>
    /// <param name="round">Goes on with this one: somebody comes back from a card they have changed.</param>
    public LearnPage(MainWindow window, Deck? deck, Action back, Learner? round = null) : base(window, deck?.Name ?? T("Lernen", "Learn"))
    {
        (_deck, _back, _round) = (deck, back, round ?? window.Core.Study.KeptRound(deck?.Id));
        _edit = Ui.Button("edit", T("Karte bearbeiten", "Edit the card"), Edit);
        _undo = Ui.Button("undo", T("Zurücknehmen", "Undo"), Undo);
        ToolTip.SetTip(_undo, OperatingSystem.IsMacOS() ? "⌘Z" : T("Strg+Z", "Ctrl+Z"));
        Frame.AddHeaderButton(_edit);
        Frame.AddHeaderButton(_undo);
        Study.AnswersTaken += OnTaken;
        Window.KeyDown += OnKey;
        Foot(back);
        Show();
        // The arrows are for the card, not for the menu.
        Focusable = true;
        Begin(this);
    }

    public override void Leave()
    {
        base.Leave();
        Study.AnswersTaken -= OnTaken;
        Window.KeyDown -= OnKey;
    }

    public override Task LoadAsync() => TryAsync(async () =>
    {
        // What is answered here counts before the server says what is left.
        await Study.SendAnswersAsync();
        var (asked, decks) = (Study.Now, Study.AskAsync(Study.Decks(), Left));
        var queue = await Study.AskAsync(Study.Learn(_deck?.Id), Left);
        await decks;
        if (_round is null) _round = Study.Round(queue.Cards);
        else _round.Take(queue.Cards, asked, Study.Now);
        Show();
    }, isAsking: true);

    public override void Refresh()
    {
        if (Study.State == StudyState.Away && _round is not null) Frame.Message.Show(T("Keine Verbindung. Deine Antworten werden gesendet, sobald sie wieder da ist.", "No connection. Your answers are sent as soon as it is back."), MatInfoSeverity.Info);
        else
        {
            Frame.Message.Hide();
            base.Refresh();
        }
    }

    /// <summary>The server has answers: its states win. Comes on any thread.</summary>
    private void OnTaken(IReadOnlyList<CardAnswer> answers, IReadOnlyList<CardState> states) => Ui.Post(() =>
    {
        if (Left.IsCancellationRequested) return;
        _round?.Sent(answers, states, Study.Now);
        Show();
    });

    // ---------------------------------------------------------------------------------------- what the person does

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Z && e.KeyModifiers == Command) Undo();
        else if (e.KeyModifiers != KeyModifiers.None) return;
        else if (e.Key is Key.Space or Key.Enter && !_isOpen) Open();
        else if (e.Key is >= Key.D1 and <= Key.D4) Answer(e.Key - Key.D1 + Fsrs.Again);
        else if (e.Key is >= Key.NumPad1 and <= Key.NumPad4) Answer(e.Key - Key.NumPad1 + Fsrs.Again);
        else if (_text is not { } text) return;
        else if (e.Key == Key.Down) text.LineDown();
        else if (e.Key == Key.Up) text.LineUp();
        else if (e.Key == Key.PageDown) text.PageDown();
        else if (e.Key == Key.PageUp) text.PageUp();
        else return;
        e.Handled = true;
    }

    private void Open()
    {
        if (_round?.Step is null) return;
        // Overnight the days on the buttons would be those of yesterday.
        _round.Look(Study.Now);
        _isOpen = true;
        Show();
    }

    private void Answer(int rating)
    {
        if (!_isOpen || _isUndoing || _round?.Step is null) return;
        Study.Answer(_round, rating);
        _isOpen = false;
        Show();
    }

    private void Undo()
    {
        if (_isUndoing || _round is not { Last: not null } round) return;
        _isUndoing = true;
        Run(async () =>
        {
            try { await Study.TakeBackAsync(round, Left); }
            finally { _isUndoing = false; }
            _isOpen = false;
            Show();
        });
    }

    private void Edit()
    {
        if (_round?.Step?.Card is { } card && DeckOf(card) is { } deck) Window.Open(Place.Cards, () => new CardForm(Window, deck, new Card(card.Card, card.Deck, card.Front, card.Back), () => Window.Open(Place.Cards, () => new LearnPage(Window, _deck, _back, _round))));
    }

    private Deck? DeckOf(Core.Models.QueueCard card) => Study.Kept(Study.Decks())?.Find(deck => deck.Id == card.Deck);

    // ---------------------------------------------------------------------------------------- what is shown

    private void Show()
    {
        if (_round is not { } round) return;
        var step = round.Step;
        if (step?.Card.Card != _card) _isOpen = false;
        // Shown anew, because the server has answered: whoever reads stays where they are.
        var place = step?.Card.Card == _card && _isOpen == _wasOpen ? _text?.Offset : null;
        (_card, _wasOpen, _text) = (step?.Card.Card, _isOpen, null);
        _undo.IsEnabled = round.Last is not null;
        _edit.IsVisible = step is not null && DeckOf(step.Card) is { CanEdit: true };
        var hint = Ui.Text(T("Leertaste, dann 1 bis 4", "Space, then 1 to 4"), "MatText.Muted", wraps: false);
        (hint.VerticalAlignment, hint.IsVisible) = (VerticalAlignment.Center, step is not null);
        Frame.SetFooter(new MatActionBar { Children = { Back(_back) } }, hint);
        if (step is null)
        {
            Frame.Body = End(round);
            return;
        }
        var (progress, card, answers) = (Progress(round), Sheet(step), _isOpen ? Answers(step) : Question());
        (card.Margin, answers.Height) = (new Thickness(0, 16), 92);
        // Not MaxWidth alone: the row with the card has to keep its height.
        Frame.Body = new Grid { MaxWidth = Widest, RowDefinitions = new RowDefinitions("Auto,*,Auto"), Children = { progress, card.Cell(1, 0), answers.Cell(2, 0) } };
        if (_text is not { Content: StackPanel words } text) return;
        // Opened, a text begins with its back, or somebody would answer without having seen it. Where that is, only the layout knows.
        UpdateLayout();
        text.Offset = place ?? new Vector(0, _isOpen ? words.Children[1].Bounds.Y : 0);
    }

    private static StackPanel Progress(Learner round)
    {
        var (counts, left) = (round.Counts, round.Counts.New + round.Counts.Learning + round.Counts.Due);
        var bar = new ProgressBar { Maximum = Math.Max(1, round.Done + left), Value = round.Done, HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 0 }.Themed("MatProgress").Named(F("{0} gelernt, noch {1}", "{0} learned, {1} left", round.Done, left));
        var kinds = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        foreach (var (count, words, colour) in new[] { (counts.New, T("{0} neu", "{0} new"), "Mat.Info"), (round.Again, T("{0} gleich noch mal", "{0} again soon"), "Mat.Danger"), (counts.Due + counts.Learning - round.Again, T("{0} fällig", "{0} due"), "Mat.Warning") }.Where(kind => kind.Item1 > 0))
        {
            var dot = new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center }.Use(Border.BackgroundProperty, colour);
            kinds.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { dot, Ui.Text(string.Format(Culture, words, count), "MatText.Muted", wraps: false) } });
        }
        var text = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { Ui.Text(F("Noch {0}", "{0} left", left), "MatText.Muted", wraps: false), kinds.Cell(0, 1) } };
        return new StackPanel { Spacing = 8, Children = { text, bar } };
    }

    /// <summary>The card itself; once it is open the back stands below the front.</summary>
    private Border Sheet(LearnStep step)
    {
        var words = new StackPanel { Spacing = 26, VerticalAlignment = VerticalAlignment.Center, Children = { Side(step.Card.Front, isStrong: true) } };
        if (_isOpen)
        {
            words.Children.Add(new Border { Height = 1, Width = 120 }.Use(Border.BackgroundProperty, "Mat.BorderStrong"));
            words.Children.Add(Side(step.Card.Back, isStrong: false));
        }
        // What is short becomes smaller in a low window, what is long scrolls.
        var isShort = step.Card.Front.Length <= Short && step.Card.Back.Length <= Short;
        if (isShort) words.MaxWidth = 700;
        else
        {
            // The room for the bar.
            words.Margin = new Thickness(0, 0, 24, 0);
            _text = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalContentAlignment = VerticalAlignment.Center, Content = words };
        }
        var all = new Panel { Children = { _text ?? (Control)new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = words } } };
        all.Children[0].Margin = new Thickness(40, _deck is null ? 44 : 24, isShort ? 40 : 16, _deck is null ? 32 : 24);
        // Where it is from, when the cards of all decks come.
        if (_deck is null && DeckOf(step.Card) is { } deck)
        {
            var dot = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(4.5), VerticalAlignment = VerticalAlignment.Center }.Filled(Border.BackgroundProperty, deck.Subject?.Color);
            all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(20, 16), VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false, Children = { dot, Ui.Text(deck.Name, "MatText.Muted", wraps: false) } });
        }
        var sheet = new Border { Child = all, MinHeight = 160, Padding = default }.Themed("MatCard");
        if (_isOpen) return sheet;
        sheet.Cursor = new Cursor(StandardCursorType.Hand);
        sheet.PointerPressed += (_, e) => { if (e.GetCurrentPoint(sheet).Properties.IsLeftButtonPressed) Open(); };
        return sheet;
    }

    /// <summary>A word is large, a paragraph is text that can be read.</summary>
    private static TextBlock Side(string text, bool isStrong)
    {
        var side = Ui.Text(text).Use(TextBlock.ForegroundProperty, "Mat.Text");
        side.FontSize = text.Length switch { <= 24 => 40, <= 60 => 30, <= Short => 22, _ => 17 } - (isStrong ? 0 : text.Length <= 60 ? 6 : 0);
        side.LineHeight = Math.Round(side.FontSize * 1.35);
        side.FontWeight = isStrong ? FontWeight.SemiBold : FontWeight.Normal;
        (side.TextAlignment, side.HorizontalAlignment) = (text.Length <= Short ? TextAlignment.Center : TextAlignment.Left, text.Length <= Short ? HorizontalAlignment.Stretch : HorizontalAlignment.Center);
        AutomationProperties.SetLiveSetting(side, AutomationLiveSetting.Polite);
        return side;
    }

    private Panel Question()
    {
        var open = Ui.Button("eye", T("Antwort zeigen", "Show the answer"), Open, isPrimary: true);
        (open.MinHeight, open.MinWidth, open.HorizontalAlignment, open.HorizontalContentAlignment, open.FontSize) = (56, 320, HorizontalAlignment.Center, HorizontalAlignment.Center, MatTokens.Type.FsLg);
        return new Panel { Children = { open } };
    }

    private Panel Answers(LearnStep step)
    {
        var row = new CardGrid(100, 4, 10) { VerticalAlignment = VerticalAlignment.Center }.Named(T("Wie gut wusstest du es?", "How well did you know it?"));
        foreach (var (rating, word, tone) in new[] { (1, T("Nochmal", "Again"), MatTone.Danger), (2, T("Schwer", "Hard"), MatTone.Warning), (3, T("Gut", "Good"), MatTone.Success), (4, T("Leicht", "Easy"), MatTone.Info) })
        {
            var (time, title) = (CardWords.In(step.Choices[rating - 1]), Ui.Text(word, wraps: false).Use(TextBlock.ForegroundProperty, MatTones.Text(tone)).Use(TextBlock.FontSizeProperty, "Mat.FontSizeLg"));
            title.FontWeight = FontWeight.SemiBold;
            var key = new Border { Child = new TextBlock { Text = rating.ToString(Culture) }, HorizontalAlignment = HorizontalAlignment.Right }.Themed("MatKeyCap");
            var words = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { title, Ui.Text(time, "MatText.Muted", wraps: false) } };
            var button = new Button { Content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { words, key.Cell(0, 1) } }, MinHeight = 72, Padding = new Thickness(18, 8), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch }.Named($"{word}, {time}");
            button.Click += (_, _) => Answer(rating);
            row.Children.Add(button);
        }
        return new Panel { Children = { row } };
    }

    private MatEmptyState End(Learner round)
    {
        var words = round.Done == 0 ? T("Heute ist nichts fällig.", "Nothing is due today.") : F("{0} gelernt.", "{0} learned.", CardWords.Count(round.Done));
        if (round.Done > 0 && round.Cards.Where(card => card.Due > round.Today).Select(card => card.Due).Min() is { } day)
            words += " " + (round.Done == 1 ? F("Sie kommt {0} wieder.", "It comes back {0}.", Words.Until(day)) : F("Die erste davon kommt {0} wieder.", "The first of them comes back {0}.", Words.Until(day)));
        var others = _deck is not null && Study.KeptRound()?.Step is not null;
        return new MatEmptyState("check-circle", CardWords.Done, words, others ? Ui.Button("play", T("Alle lernen", "Learn all"), () => Window.Open(Place.Cards, () => new LearnPage(Window, null, _back)), isPrimary: true) : Ui.Button("layers", T("Zu den Stapeln", "To the decks"), () => Window.Go(Place.Cards), isPrimary: true));
    }
}
