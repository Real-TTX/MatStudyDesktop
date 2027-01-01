using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Pages;

/// <summary>One page of the window in the frame every program of this kind has: title, messages, content, buttons below.</summary>
internal abstract class Page : UserControl
{
    private readonly CancellationTokenSource _left = new();
    private readonly Border _content = new() { Padding = new Thickness(0, 0, 16, 8), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
    private readonly ScrollViewer _scroll;
    private bool _saysAway;

    static Page()
    {
        // An error stands at its field until somebody changes something there. The day of a date field is no property, but it is in its name.
        TextBox.TextProperty.Changed.AddClassHandler<TextBox>((box, _) => Heal(box));
        SelectingItemsControl.SelectedIndexProperty.Changed.AddClassHandler<ComboBox>((box, _) => Heal(box));
        ToggleButton.IsCheckedProperty.Changed.AddClassHandler<ToggleButton>((button, _) => Heal(button));
        AutomationProperties.NameProperty.Changed.AddClassHandler<MatDateField>((day, _) => Heal(day));
    }

    protected Page(MainWindow window, string title, string? intro = null)
    {
        (Window, Frame) = (window, new MatPage(title, intro));
        Content = Frame;
        _scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _content };
    }

    protected MainWindow Window { get; }
    protected MatPage Frame { get; }
    protected Study Study => Window.Core.Study;
    /// <summary>The term that is shown; a page is never open without one.</summary>
    protected Term Term => Study.Term ?? throw new NotConnectedException();
    /// <summary>The fields of a form: what the server says about one of them stands there.</summary>
    protected MatFormFields Fields { get; } = new();
    /// <summary>Ends with the page.</summary>
    protected CancellationToken Left => _left.Token;
    /// <summary>Somebody types here: the page stays when only the term is another one.</summary>
    public bool IsForm { get; private set; }
    /// <summary>A form is filled once, then it belongs to whoever types in it.</summary>
    protected bool IsShown { get; set; }

    /// <summary>Shows the last answer at once and asks for the present one: when the page opens and when somebody has changed something.</summary>
    public virtual Task LoadAsync() => Task.CompletedTask;

    /// <summary>The connection, the person or the term is another one.</summary>
    public virtual void Refresh()
    {
        if (Study.State is StudyState.Away or StudyState.Locked)
        {
            var words = Study.State == StudyState.Locked ? new NotConnectedException(isKeyringLocked: true).Message : Study.LastAnswer is { } last ? F("Keine Verbindung zu MatStudy. Stand: {0}.", "No connection to MatStudy. As of: {0}.", Words.When(last)) : T("MatStudy ist gerade nicht erreichbar.", "MatStudy cannot be reached right now.");
            if (_saysAway || !Frame.Message.HasMessage) Frame.Message.Show(words, MatInfoSeverity.Warning);
            _saysAway = true;
        }
        else if (_saysAway)
        {
            Frame.Message.Hide();
            _saysAway = false;
        }
    }

    /// <summary>Ctrl+N: the first thing one adds here.</summary>
    public virtual void New() { }

    public virtual void Leave() => _left.Cancel();

    /// <summary>Asks and shows; without a connection the last answer stays.</summary>
    protected Task ShowAsync<T>(Question<T> question, Action<T> show) where T : class => TryAsync(() => Study.ShowAsync(question, show, Left), isAsking: true);

    /// <summary>For a form: asks for what it needs until it is there, and shows it once.</summary>
    protected Task OnceAsync<T>(Func<Task<T>> ask, Action<T> show) => IsShown ? Task.CompletedTask : TryAsync(async () =>
    {
        var known = await ask();
        if (IsShown) return;
        IsShown = true;
        show(known);
    }, isAsking: true);

    /// <summary>For a form: the present answer, and without a connection the last one.</summary>
    protected async Task<T> KnownAsync<T>(Question<T> question) where T : class
    {
        if (Study.State == StudyState.Away && Study.Kept(question) is { } known) return known;
        try { return await Study.AskAsync(question, Left); }
        catch (HttpRequestException) when (Study.Kept(question) is { } kept) { return kept; }
    }

    /// <summary>Runs what a button does; what goes wrong is said on the page.</summary>
    /// <returns>True when it has worked and the page is still open.</returns>
    protected async Task<bool> TryAsync(Func<Task> work, bool isAsking = false)
    {
        if (!isAsking)
        {
            Frame.Message.Hide();
            _saysAway = false;
            Fields.Clear();
        }
        try
        {
            await work();
            return !Left.IsCancellationRequested;
        }
        catch (OperationCanceledException) { }
        catch (Exception) when (Left.IsCancellationRequested) { }
        catch (HttpRequestException)
        {
            if (!isAsking) Frame.Message.Show(T("MatStudy ist gerade nicht erreichbar.", "MatStudy cannot be reached right now."), MatInfoSeverity.Error);
        }
        // Refresh says it, and takes it back.
        catch (NotConnectedException exception) when (isAsking && exception.IsKeyringLocked) { }
        // The window sends the person to the sign-in.
        catch (StudyException exception) when (exception.IsSignedOut) { }
        catch (FormException exception) { Fields.ShowError(exception.Field, exception.Message); }
        catch (StudyException exception)
        {
            var words = exception.IsMissing && exception.Message.Length == 0 ? T("Das gibt es nicht mehr.", "This does not exist any more.") : exception.Message;
            if (!Fields.ShowError(exception.Field, words)) Frame.Message.Show(words, MatInfoSeverity.Error);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotConnectedException or InvalidOperationException)
        {
            Frame.Message.Show(exception.Message, MatInfoSeverity.Error);
        }
        return false;
    }

    /// <summary>What a button starts.</summary>
    protected void Run(Func<Task> work) => _ = TryAsync(work);

    /// <summary>A body that scrolls. Shown anew it stays where it was, and the keyboard at the round of the same entry.</summary>
    /// <param name="most">How wide at most: a form, or cards beside each other.</param>
    protected void Scroll(Control content, double most = Narrow)
    {
        var round = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as CheckRound;
        // Always the same scroll viewer: another one begins at the top. The room for its bar belongs to the content, which it measures without a padding of its own.
        (_content.Child, Frame.Body) = (new MatFormWidth(most) { Child = content }, _scroll);
        if (round is null) return;
        var by = round.Classes.Contains(":focus-visible") ? NavigationMethod.Tab : NavigationMethod.Pointer;
        Dispatcher.UIThread.Post(() => _content.GetVisualDescendants().OfType<CheckRound>().FirstOrDefault(one => one.Entry == round.Entry)?.Focus(by), DispatcherPriority.Loaded);
    }

    protected const double Narrow = 760, Wide = 1180;

    /// <summary>The keyboard begins here, as soon as the page is laid out.</summary>
    protected static void Begin(Control field) => Dispatcher.UIThread.Post(() => field.Focus(), DispatcherPriority.Loaded);

    /// <summary>What comes now is something else.</summary>
    protected void ScrollToTop() => _scroll.Offset = default;

    /// <summary>A card with the facts there are; they have room above and below of their own.</summary>
    protected static Border Facts(IEnumerable<MatFact?> facts)
    {
        var card = Ui.Card(new MatFacts { LabelWidth = 110, Facts = [.. facts.OfType<MatFact>()] });
        card.Padding = new Thickness(18, 4);
        return card;
    }

    protected static MatFact? SharedFact(SharedBy? shared) => shared is null ? null : new MatFact(T("Geteilt", "Shared"), shared.IsMe ? F("mit {0}", "with {0}", shared.GroupName) : F("von {0} ({1})", "by {0} ({1})", shared.Name, shared.GroupName));

    private static void Heal(Control control)
    {
        foreach (var field in control.GetVisualAncestors().OfType<MatFormField>()) field.Error = null;
    }

    /// <summary>Save: once, and then on to somewhere else.</summary>
    protected Button Save(Func<Task> work, Action then, string? text = null, string icon = "check")
    {
        IsForm = true;
        Button button = null!;
        button = Ui.Button(icon, text ?? T("Speichern", "Save"), async () =>
        {
            button.IsEnabled = false;
            var isDone = await TryAsync(work);
            button.IsEnabled = true;
            if (isDone) then();
        }, isPrimary: true);
        button.IsDefault = true;
        return button;
    }

    /// <summary>In the place of what was never loaded and cannot be loaded now: what stood there before belongs to something else.</summary>
    protected MatEmptyState Missing(string icon, string what) => new(icon, F("{0} nicht geladen", "{0} not loaded", what), T("Versuch es später noch einmal.", "Try again later."), Ui.Button("refresh", T("Noch einmal", "Try again"), () => _ = LoadAsync()));

    /// <summary>Puts words on the clipboard and says so.</summary>
    protected void Copy(string words) => Run(async () =>
    {
        if (Window.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(words);
        Frame.Message.Show(T("Kopiert.", "Copied."), MatInfoSeverity.Success);
    });

    protected static Button Back(Action to) => Ui.Button("back", T("Zurück", "Back"), to);

    /// <summary>Below a page that only shows something, and below a form that is not filled yet: Back, and the buttons there are.</summary>
    protected void Foot(Action back, params Button?[] more)
    {
        var bar = new MatActionBar { Children = { Back(back) } };
        bar.Children.AddRange(more.OfType<Button>());
        Frame.SetFooter(bar);
    }

    /// <summary>A button that asks before it does something.</summary>
    protected Button Asking(string icon, string text, string question, string confirm, Func<Task> work, Action then) => Ui.Button(icon, text, async () =>
    {
        if (await Dialogs.ConfirmDialog.AskAsync(Window, text + "?", question, confirm) && await TryAsync(work)) then();
    });

    /// <summary>"Remove from the group"; null where the server does not allow it.</summary>
    protected Button? Unshare(SharedBy? shared, Func<Task> work, Action then) => shared is not { CanUnshare: true } by ? null : Asking("x-circle", T("Aus der Gruppe nehmen", "Remove from the group"),
        F("Aus „{0}“ nehmen? Wer es eingetragen hat, behält es.", "Remove this from “{0}”? Its author keeps it.", by.GroupName), T("Herausnehmen", "Remove"), work, then);

    /// <summary>Deletes after a question.</summary>
    protected Button Delete(string text, string question, Func<Task> work, Action then, string? confirm = null) => Ui.Danger("trash", text, async () =>
    {
        if (await Dialogs.ConfirmDialog.AskAsync(Window, text + "?", question, confirm ?? T("Löschen", "Delete"), isDestructive: true) && await TryAsync(work)) then();
    });
}

/// <summary>Something typed into a field cannot be used; it is said at the field.</summary>
internal sealed class FormException(string field, string message) : Exception(message)
{
    public string Field { get; } = field;
}
