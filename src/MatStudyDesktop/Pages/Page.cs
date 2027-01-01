using Avalonia.Controls;
using MatDesktop;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Pages;

/// <summary>One page of the window in the frame every program of this kind has: title, messages, content, buttons below.</summary>
internal abstract class Page : UserControl
{
    private readonly CancellationTokenSource _left = new();
    private bool _saysAway;

    protected Page(MainWindow window, string title, string? intro = null)
    {
        (Window, Frame) = (window, new MatPage(title, intro));
        Content = Frame;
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

    /// <summary>For a form: the present answer, and without a connection the last one.</summary>
    protected async Task<T> KnownAsync<T>(Question<T> question) where T : class
    {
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

    /// <summary>Save: once, and then on to somewhere else.</summary>
    protected Button Save(Func<Task> work, Action then, string? text = null, string icon = "check")
    {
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

    /// <summary>Puts words on the clipboard and says so.</summary>
    protected void Copy(string words) => Run(async () =>
    {
        if (Window.Clipboard is not { } clipboard) return;
        await clipboard.SetTextAsync(words);
        Frame.Message.Show(T("Kopiert.", "Copied."), MatInfoSeverity.Success);
    });

    protected static Button Back(Action to) => Ui.Button("back", T("Zurück", "Back"), to);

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
