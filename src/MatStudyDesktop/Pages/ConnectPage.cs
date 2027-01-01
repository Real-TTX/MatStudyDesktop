using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Pages;

/// <summary>MatCloud or a MatStudy of one's own and its address, then the browser. The code stands in both, so nobody confirms somebody else's computer.</summary>
internal sealed class ConnectPage : Page
{
    private readonly TextBox _address = new() { Watermark = "https://study.example.com" };
    private readonly Choice<StudyHost> _host;
    private readonly Button _connect;
    private readonly StackPanel _fields;
    private readonly MatActionBar _start;
    private readonly Border _waiting;
    private readonly SelectableTextBlock _code = new() { FontFamily = MatTheme.MonoFont(), FontWeight = Avalonia.Media.FontWeight.SemiBold, LetterSpacing = 3 };
    private CancellationTokenSource? _attempt;
    private string _page = "";

    public ConnectPage(MainWindow window) : base(window, T("Mit MatStudy verbinden", "Connect to MatStudy"), T("Stundenplan, Hausaufgaben, Noten und Karteikarten auf diesem Computer.", "Your timetable, homework, grades and flashcards on this computer."))
    {
        var settings = window.Core.Settings.Read();
        // A computer that was never connected begins with MatCloud, once it has MatStudy.
        _host = new Choice<StudyHost>(T("Wo ist dein MatStudy?", "Where is your MatStudy?"), [(StudyHost.Cloud, "MatCloud"), (StudyHost.Own, T("Eigenes MatStudy", "Your own MatStudy"))], settings.Server.Length == 0 ? OffersCloud ? StudyHost.Cloud : StudyHost.Own : settings.Host);
        _address.Text = settings.Server.Length > 0 ? settings.Server : OffersCloud ? StudyClient.CloudAddress : "";
        _host.SelectionChanged += (_, _) => _address.Text = _host.Chosen == settings.Host && settings.Server.Length > 0 ? settings.Server : _host.Chosen == StudyHost.Cloud ? StudyClient.CloudAddress : "";
        _address.KeyDown += (_, pressed) => { if (pressed.Key == Key.Enter) Connect(); };
        _fields = new StackPanel { Spacing = 14 };
        if (OffersCloud || settings.Host == StudyHost.Cloud) _fields.Children.Add(Fields.Add("host", T("Wo ist dein MatStudy?", "Where is your MatStudy?"), _host));
        _fields.Children.Add(Fields.Add("server", T("Adresse deines MatStudy", "Address of your MatStudy"), _address));
        _code.Use(TextBlock.FontSizeProperty, "Mat.FontSize3xl").Use(TextBlock.ForegroundProperty, "Mat.AccentText");
        _waiting = Ui.Card(new StackPanel
        {
            Spacing = 10,
            Children =
            {
                Ui.Text(T("Dein Code", "Your code"), "MatText.Muted"), _code, Ui.Text(T("Bestätige diesen Computer im Browser. Dort steht derselbe Code.", "Confirm this computer in the browser. It shows the same code.")),
                new MatActionBar { Children = { Ui.Button("external", T("Browser noch einmal öffnen", "Open the browser again"), () => Ui.OpenPage(_page)), Ui.Button("x", T("Abbrechen", "Cancel"), () => _attempt?.Cancel()) } }
            }
        });
        _waiting.IsVisible = false;
        _connect = Ui.Button("globe", T("Im Browser anmelden", "Sign in with the browser"), Connect, isPrimary: true);
        _start = new MatActionBar { Children = { _connect } };
        Frame.Body = MatPage.FormBody(new StackPanel { Spacing = 14, Children = { _fields, _waiting } }, 560);
        Frame.SetFooter(_start);
    }

    /// <summary>False until MatCloud has MatStudy: then only this line changes.</summary>
    internal static bool OffersCloud { get; set; }
    /// <summary>The tests press "Confirm" themselves.</summary>
    internal static Action<string> OpenBrowser { get; set; } = Ui.OpenPage;

    internal StudyHost Host { set => _host.Choose(value); }
    internal string Address { get => _address.Text ?? ""; set => _address.Text = value; }

    public override void Refresh()
    {
        if (Study.State == StudyState.SignedOut && !Frame.Message.HasMessage) Frame.Message.Show(T("Die Verbindung wurde getrennt. Melde dich noch einmal an.", "The connection has ended. Sign in once more."), MatInfoSeverity.Warning);
    }

    internal async void Connect()
    {
        if (_attempt is not null) return;
        using var attempt = _attempt = CancellationTokenSource.CreateLinkedTokenSource(Left);
        _connect.IsEnabled = _fields.IsEnabled = false;
        var isConnected = await TryAsync(() => Window.Core.ConnectAsync(Address, _host.Chosen, start => Ui.Post(() =>
        {
            if (_attempt != attempt) return;
            (_page, _code.Text) = (start.VerificationUrl, start.UserCode);
            (_waiting.IsVisible, _fields.IsVisible, _start.IsVisible) = (true, false, false);
            OpenBrowser(start.VerificationUrl);
        }), attempt.Token));
        _attempt = null;
        // The window opens the first page itself; who has gone to another page meanwhile stays there.
        if (isConnected && Window.Current == this) Window.Go(Place.Today);
        else (_waiting.IsVisible, _fields.IsVisible, _start.IsVisible, _connect.IsEnabled, _fields.IsEnabled) = (false, true, true, true, true);
    }

    public override void Leave()
    {
        base.Leave();
        _attempt?.Cancel();
    }
}

/// <summary>Signed in, but MatStudy has not answered yet.</summary>
internal sealed class WaitPage : Page
{
    public WaitPage(MainWindow window) : base(window, "") => Show();

    public override void Refresh() => Show();

    private void Show() => Frame.Body = Study.State == StudyState.Away ? NoAnswer(T("MatStudy ist nicht erreichbar", "MatStudy cannot be reached"), T("Prüfe, ob dieser Computer im Netz ist.", "Check whether this computer is online."))
        : Study.State == StudyState.Locked ? new MatEmptyState("key", T("Der Schlüsselbund ist gesperrt", "The keyring is locked"), T("Starte MatStudy neu und gib sein Kennwort ein.", "Restart MatStudy and enter its password."), null)
        : Study.Problem is { } problem ? NoAnswer(T("MatStudy meldet einen Fehler", "MatStudy reports an error"), problem)
        : new ProgressBar { IsIndeterminate = true, Width = 180, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.Named(T("Wird geladen", "Loading"));

    private MatEmptyState NoAnswer(string title, string words) => new("server", title, words, Ui.Button("refresh", T("Noch einmal versuchen", "Try again"), () => Run(() => Study.RefreshAsync(Left)), isPrimary: true));
}

