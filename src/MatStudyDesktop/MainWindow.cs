using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Pages;

namespace MatStudyDesktop;

internal enum Place { Today, Timetable, Homework, Exams, Grades, Cards, Calendar, Subjects, Groups, Settings, About }

/// <summary>The menu and one page beside it. Closing it leaves MatStudy next to the clock.</summary>
internal sealed class MainWindow : MatWindow
{
    /// <summary>What has to be there before a page can be shown.</summary>
    private enum Gate { Connect, Wait, Start, Open }

    private static readonly Size Default = new(1280, 820);
    private readonly MatNav _nav = new() { AppName = App.ProductName, Version = App.ShortVersion, Channel = App.Channel };
    private readonly Dictionary<Place, MatNavItem> _items;
    private readonly ContentControl _host = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly TermSwitcher _switcher;
    private readonly ServerLine _server;
    private Place _place = Place.Today;
    private Gate? _gate;
    private long? _term;
    private Page? _page;

    public MainWindow(MatStudyApp core, Updater? updater = null)
    {
        (Core, Updater) = (core, updater);
        (Title, MinWidth, MinHeight) = (App.ProductName, 860, 560);
        var saved = core.Settings.Read();
        RestorePlacement(saved.Window is { } at ? new MatWindowPlacement(at.X, at.Y, at.Width, at.Height, MatWindowPlacement.ParseMode(at.Mode)) : new MatWindowPlacement(null, null, Default.Width, Default.Height), Default);
        PlacementChanged += (_, now) => core.Settings.Update(settings => settings with { Window = new WindowPlace(now.X, now.Y, now.Width, now.Height, now.Mode.ToString()) });
        UseOwnTitleBar();

        var command = OperatingSystem.IsMacOS() ? "⌘" : T("Strg+", "Ctrl+");
        _items = new()
        {
            [Place.Today] = new MatNavItem("home", T("Heute", "Today"), command + "1"),
            [Place.Timetable] = new MatNavItem("grid", T("Stundenplan", "Timetable"), command + "2"),
            [Place.Homework] = new MatNavItem("check-square", Words.Homework, command + "3"),
            [Place.Exams] = new MatNavItem("clipboard", Words.Exams, command + "4"),
            [Place.Grades] = new MatNavItem("bar-chart", T("Noten", "Grades"), command + "5"),
            [Place.Cards] = new MatNavItem("layers", T("Karteikarten", "Flashcards"), command + "6"),
            [Place.Calendar] = new MatNavItem("calendar", T("Kalender", "Calendar"), command + "7"),
            [Place.Subjects] = new MatNavItem("book", Words.Subjects, command + "8"),
            [Place.Groups] = new MatNavItem("users", T("Gruppen", "Groups"), command + "9"),
            [Place.Settings] = new MatNavItem("settings", T("Einstellungen", "Settings"), command + ",")
        };
        _switcher = new TermSwitcher(TermMenu);
        _server = new ServerLine(() => ShowSettings(SettingsTab.Connections)) { IsFolded = saved.IsMenuFolded };
        var bar = new MatTitleBar { AppName = App.ProductName, Logo = Ui.Logo, WordMark = Ui.WordMark(), Center = _switcher };
        _nav.Items.AddRange(_items.Where(pair => pair.Key != Place.Settings).Select(pair => pair.Value));
        _nav.Settings = _items[Place.Settings];
        _nav.TitleBar = bar;
        _nav.FoldShortcut = command + "B";
        _nav.Foot = new Border { Margin = new Thickness(0, 10, 0, 8), Child = _server };
        _nav.ItemInvoked += (_, item) => Go(_items.First(pair => pair.Value == item).Key);
        _nav.AboutRequested += (_, _) => Go(Place.About);
        _nav.UpdateRequested += (_, _) => ShowSettings(SettingsTab.Updates);
        _nav.IsFolded = saved.IsMenuFolded;
        _nav.FoldChanged += (_, isFolded) =>
        {
            _server.IsFolded = isFolded;
            core.Settings.Update(settings => settings with { IsMenuFolded = isFolded });
        };

        Grid.SetColumn(_host, 1);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { _nav, _host } };
        Grid.SetRow(body, 1);
        Content = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { bar, body } };

        core.Study.Changed += OnChanged;
        core.Study.ChangedElsewhere += OnChangedElsewhere;
        if (updater is not null) updater.Changed += OnChanged;
        Closed += (_, _) =>
        {
            core.Study.Changed -= OnChanged;
            core.Study.ChangedElsewhere -= OnChangedElsewhere;
            if (updater is not null) updater.Changed -= OnChanged;
            _page?.Leave();
        };
        // The first page already shows kept answers, in the words of the person.
        Words.IsUniversity = core.Study.IsUniversity;
        Go(Place.Today);
        Refresh();
    }

    public MatStudyApp Core { get; }
    /// <summary>null in a test.</summary>
    public Updater? Updater { get; }
    public Memory Memory { get; private set; } = new();
    public Page? Current => _page;
    public Place Where => _place;
    /// <summary>For tests: what stands in the title bar and at the foot of the menu.</summary>
    internal IReadOnlyList<string> Said => [_switcher.Words, _server.Words];

    private Gate Now => !Core.IsConnected || Core.Study.State == StudyState.SignedOut ? Gate.Connect : Core.Study.Me switch { null => Gate.Wait, { Kind: null } => Gate.Start, _ => Gate.Open };

    public void Go(Place place) => Open(place, place switch
    {
        Place.Timetable => () => new TimetablePage(this),
        Place.Homework => () => new HomeworkPage(this),
        Place.Exams => () => new ExamsPage(this),
        Place.Grades => () => new GradesPage(this),
        Place.Cards => () => new DecksPage(this),
        Place.Calendar => () => new CalendarPage(this),
        Place.Subjects => () => new SubjectsPage(this),
        Place.Groups => () => new GroupsPage(this),
        Place.Settings => () => new SettingsPage(this),
        Place.About => () => new AboutPage(this),
        _ => () => new TodayPage(this)
    });

    /// <summary>Shows a page under an entry of the menu.</summary>
    /// <param name="needsPerson">False for what also works without one: the settings, connecting.</param>
    public void Open(Place place, Func<Page> make, bool needsPerson = true)
    {
        (_place, _gate, _term) = (place, Now, Core.Study.Term?.Id);
        needsPerson &= place is not (Place.Settings or Place.About);
        _page?.Leave();
        _page = !needsPerson ? make() : _gate switch { Gate.Connect => new ConnectPage(this), Gate.Start => new StartPage(this), Gate.Wait => new WaitPage(this), _ => make() };
        _host.Content = _page;
        _nav.Select(place == Place.About ? null : _items[place]);
        _page.Refresh();
        _ = _page.LoadAsync();
    }

    public void ShowSettings(SettingsTab tab)
    {
        Go(Place.Settings);
        (_page as SettingsPage)?.Choose(tab);
    }

    private IEnumerable<Control> TermMenu()
    {
        var study = Core.Study;
        foreach (var term in (study.Me?.Terms ?? []).Reverse())
        {
            var item = Ui.MenuItem("check", term.Running ? F("{0} (läuft)", "{0} (running)", term.Name) : term.Name, () => Choose(term.Id));
            // The tick stands only at the one that is shown.
            if (term.Id != study.Term?.Id) item.Icon = null;
            yield return item;
        }
        yield return new Separator();
        yield return Ui.MenuItem("plus", Words.Pick(T("Neues Halbjahr …", "New term …"), T("Neues Semester …", "New semester …")), () => Open(Place.Subjects, () => new TermForm(this, null, () => Go(Place.Subjects))));
        yield return Ui.MenuItem("sliders", Words.Pick(T("Halbjahre verwalten", "Manage terms"), T("Semester verwalten", "Manage semesters")), () => Open(Place.Subjects, () => new TermsPage(this, () => Go(Place.Subjects))));
        yield return Ui.MenuItem("sun", T("Freie Tage", "Days off"), () => Open(Place.Subjects, () => new FreeDaysPage(this, () => Go(Place.Subjects))));
    }

    private async void Choose(long term)
    {
        if (term == Core.Study.Term?.Id) return;
        // What does not work without a connection stays as it is; the line at the foot says so.
        try { await Core.Study.ChooseTermAsync(term); }
        catch (Exception exception) when (exception is HttpRequestException or MatStudyDesktop.Core.Server.StudyException or NotConnectedException) { return; }
        Refresh();
        // Who chooses another term wants to see it, also instead of a form.
        if (_page is { IsForm: true }) Go(_place);
    }

    /// <summary>What a server needs for an entry of the menu; null = always there.</summary>
    private static string? FeatureOf(Place place) => place switch
    {
        Place.Timetable => "timetable", Place.Homework => "homework", Place.Exams => "exams", Place.Grades => "grades", Place.Cards => "cards", Place.Calendar => "calendar", Place.Subjects => "setup", Place.Groups => "groups", _ => null
    };

    private void OnChanged() => Ui.Post(Refresh);
    private void OnChangedElsewhere() => Ui.Post(() => _ = _page?.LoadAsync());

    internal void Refresh()
    {
        var study = Core.Study;
        Words.IsUniversity = study.IsUniversity;
        (_items[Place.Homework].Label, _items[Place.Exams].Label, _items[Place.Subjects].Label) = (Words.Homework, Words.Exams, Words.Subjects);
        foreach (var (place, item) in _items) item.IsVisible = place == Place.Settings || Now == Gate.Open && (FeatureOf(place) is not { } feature || study.Has(feature));
        _switcher.Show(study.Term);
        _switcher.IsVisible = Now == Gate.Open;
        _server.Show(Core);
        _nav.UpdateVersion = Updater?.Found?.Version;
        if (Now != _gate || study.Term?.Id != _term)
        {
            if (study.Term?.Id != _term) Memory = new Memory();
            // Settings stay open: from there somebody connects or disconnects. A form stays when only the term has changed, or what is typed would be lost.
            if (_place is Place.Settings or Place.About || Now == _gate && study.Term is not null && _page is { IsForm: true }) (_gate, _term) = (Now, study.Term?.Id);
            else { Go(_place); return; }
        }
        _page?.Refresh();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        if (e.Key == Key.F5 && e.KeyModifiers == KeyModifiers.None)
        {
            _ = _page?.LoadAsync();
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers != (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control)) return;
        Place? place = e.Key switch
        {
            Key.D1 => Place.Today, Key.D2 => Place.Timetable, Key.D3 => Place.Homework, Key.D4 => Place.Exams, Key.D5 => Place.Grades, Key.D6 => Place.Cards, Key.D7 => Place.Calendar, Key.D8 => Place.Subjects, Key.D9 => Place.Groups,
            Key.OemComma => Place.Settings, _ => null
        };
        if (place is { } to) { if (_items[to].IsVisible) Go(to); }
        else if (e.Key == Key.B) _nav.IsFolded = !_nav.IsFolded;
        else if (e.Key == Key.N) _page?.New();
        else if (e.Key == Key.R) _ = _page?.LoadAsync();
        else return;
        e.Handled = true;
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        _nav.ApplyWindowWidth(e.NewSize.Width);
    }
}

/// <summary>In the middle of the title bar: which term is shown, and the way to the others.</summary>
internal sealed class TermSwitcher : Button
{
    private readonly TextBlock _words = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, MaxWidth = 320, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <param name="menu">The entries, made when it opens.</param>
    public TermSwitcher(Func<IEnumerable<Control>> menu)
    {
        this.Themed("MatButton.Ghost");
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        _words.Use(TextBlock.ForegroundProperty, "Mat.Text");
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { _words, new MatIcon { Icon = "chevron-down", Size = 14 } } };
        Flyout = new MatFreshMenu(menu) { Placement = PlacementMode.Bottom };
    }

    protected override Type StyleKeyOverride => typeof(Button);
    public string Words => _words.Text ?? "";

    public void Show(Term? term)
    {
        _words.Text = term?.Name ?? "";
        var change = MatStudyDesktop.Words.Pick(T("Halbjahr wechseln", "Change the term"), T("Semester wechseln", "Change the semester"));
        this.Named($"{_words.Text}: {change}");
        ToolTip.SetTip(this, change);
    }
}

/// <summary>The connection at the foot of the menu.</summary>
internal sealed class ServerLine : Button
{
    private readonly Ellipse _dot = new() { Width = 8, Height = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, -2, -1) };
    private readonly TextBlock _words = new() { FontSize = MatTokens.Type.FsSm, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170 };

    public ServerLine(Action open)
    {
        this.Themed("MatButton.Ghost");
        (HorizontalAlignment, HorizontalContentAlignment, Padding) = (HorizontalAlignment.Stretch, HorizontalAlignment.Left, new Thickness(8, 0));
        Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { new Panel { Children = { new MatIcon { Icon = "server", Size = 18 }, _dot } }, _words } };
        Click += (_, _) => open();
    }

    protected override Type StyleKeyOverride => typeof(Button);
    public string Words => _words.Text ?? "";

    /// <summary>In the folded menu only the icon and its dot are left.</summary>
    public bool IsFolded
    {
        get => !_words.IsVisible;
        set
        {
            _words.IsVisible = !value;
            HorizontalContentAlignment = value ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        }
    }

    public void Show(MatStudyApp core)
    {
        var settings = core.Settings.Read();
        var (colour, state) = StateOf(core.Study.State);
        _words.Text = !core.IsConnected ? T("MatStudy verbinden", "Connect MatStudy") : Uri.TryCreate(settings.Server, UriKind.Absolute, out var address) ? address.Authority : settings.Server;
        _dot.IsVisible = core.IsConnected;
        _dot.Use(Shape.FillProperty, colour);
        ToolTip.SetTip(this, core.IsConnected ? $"{state}\n{settings.AccountName}" : state);
        this.Named($"{_words.Text}, {state}");
    }

    public static (string Colour, string Words) StateOf(StudyState state) => state switch
    {
        StudyState.Connected => ("Mat.Success", T("Verbunden", "Connected")),
        StudyState.Connecting => ("Mat.TextFaint", T("Verbindet …", "Connecting …")),
        StudyState.Away => ("Mat.Warning", T("Nicht erreichbar", "Not reachable")),
        StudyState.Locked => ("Mat.Warning", T("Schlüsselbund gesperrt", "Keyring locked")),
        StudyState.SignedOut => ("Mat.Danger", T("Abgemeldet", "Signed out")),
        _ => ("Mat.TextFaint", T("Nicht verbunden", "Not connected"))
    };
}
