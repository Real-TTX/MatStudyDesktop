using Avalonia;
using Avalonia.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Dialogs;
using MatDesktop;

namespace MatStudyDesktop.Pages;

internal enum SettingsTab { General, Connections, Notifications, Updates, Advanced }

/// <summary>Everything here is in force at once.</summary>
internal sealed class SettingsPage : Page
{
    private static readonly string[] Themes = ["", "light", "dark"];
    private readonly TabControl _tabs = new();
    private readonly StackPanel _connections = new();
    private readonly TextBlock _checked = Ui.Text("");
    private readonly Button _check, _install;
    private string? _shown;
    private readonly StackPanel _ofThePerson = new(), _offEverywhere = new();
    private Core.Models.Notifications? _notifications;
    private bool _isInstalling;

    public SettingsPage(MainWindow window) : base(window, T("Einstellungen", "Settings"), T("Die Einstellungen dieses Computers.", "The settings of this computer."))
    {
        var settings = window.Core.Settings.Read();
        var theme = new ComboBox { MinWidth = 220, ItemsSource = new[] { T("Wie das System", "Like the system"), T("Hell", "Light"), T("Dunkel", "Dark") }, SelectedIndex = Math.Max(0, Array.IndexOf(Themes, settings.Theme)) }.Named(T("Erscheinungsbild", "Appearance"));
        theme.SelectionChanged += (_, _) =>
        {
            var chosen = Themes[Math.Max(0, theme.SelectedIndex)];
            window.Core.Settings.Update(item => item with { Theme = chosen });
            App.UseTheme(chosen);
        };
        var language = new MatLanguageRow();
        language.Show(settings.Language.Length > 0 ? settings.Language : null);
        language.LanguageChanged += (_, value) => window.Core.Settings.Update(item => item with { Language = value ?? "" });
        language.RestartRequested += (_, _) => { if (MatRestart.Start()) (Application.Current as App)?.Quit(); };
        List<Control> general = [new MatSettingRow { Title = T("Erscheinungsbild", "Appearance"), Content = theme }, language];
        if (App.StartsWithComputer is { } autostart)
        {
            var start = new ToggleSwitch { IsChecked = autostart.IsOn };
            start.IsCheckedChanged += (_, _) => _ = TryAsync(() => { autostart.Set(start.IsChecked == true); return Task.CompletedTask; });
            general.Add(MatFormFields.SwitchRow(T("Bei der Anmeldung starten", "Start at sign-in"), T("Nur so erinnert MatStudy an Termine.", "Only then MatStudy reminds you of events."), start));
        }
        Add(SettingsTab.General, T("Allgemein", "General"), [.. general]);
        Add(SettingsTab.Connections, T("Verbindungen", "Connections"), _connections);
        var reminders = new ToggleSwitch { IsChecked = settings.TellsReminders };
        reminders.IsCheckedChanged += (_, _) => window.Core.Settings.Update(item => item with { TellsReminders = reminders.IsChecked == true });
        var evening = new ToggleSwitch { IsChecked = settings.TellsEvening };
        evening.IsCheckedChanged += (_, _) =>
        {
            window.Core.Settings.Update(item => item with { TellsEvening = evening.IsChecked == true });
            ShowNotifications();
        };
        Add(SettingsTab.Notifications, T("Benachrichtigungen", "Notifications"),
            MatFormFields.SwitchRow(T("Termine und Aufgaben", "Events and homework"), T("Für Termine, und zwei Stunden bevor etwas mit Uhrzeit fällig ist.", "For events, and two hours before something with a time is due."), reminders), _offEverywhere,
            MatFormFields.SwitchRow(T("Für morgen", "For tomorrow"), T("Eine Nachricht am Abend, nur wenn etwas ansteht.", "One notification in the evening, only when there is something."), evening), _ofThePerson);

        _check = Ui.Button("refresh", T("Nach Updates suchen", "Check for updates"), () => _ = CheckAsync());
        _install = Ui.Button("download", T("Update installieren", "Install update"), () => _ = InstallAsync(), isPrimary: true);
        Add(SettingsTab.Updates, "Updates", [.. UpdateRows()]);
        Add(SettingsTab.Advanced, T("Erweitert", "Advanced"),
            new MatSettingRow { Title = T("Datenordner", "Data folder"), Description = window.Core.Paths.DataFolder, Content = Ui.Button("folder-open", T("Öffnen", "Open"), () => Ui.OpenExternal(window.Core.Paths.DataFolder)) },
            new MatSettingRow { Title = T("Problembericht", "Problem report"), Description = T("Schick das Protokoll mit, wenn du ein Problem meldest.", "Send the log along when you report a problem."), Content = Ui.Button("file-text", T("Log-Ordner öffnen", "Open log folder"), () => Ui.OpenExternal(window.Core.Paths.LogFolder)) });
        Frame.Body = _tabs;
    }

    private void Add(SettingsTab tab, string title, params Control[] rows)
    {
        if (rows[^1] is MatSettingRow last) last.BorderThickness = default;
        var column = new StackPanel();
        column.Children.AddRange(rows);
        _tabs.Items.Add(new TabItem { Tag = tab, Header = title, Content = MatPage.FormBody(column, 880) });
    }

    public void Choose(SettingsTab tab) => _tabs.SelectedItem = _tabs.Items.OfType<TabItem>().First(item => item.Tag is SettingsTab found && found == tab);

    public override void Refresh()
    {
        ShowUpdates();
        if (_notifications != Study.Me?.Notifications) ShowNotifications();
        var settings = Window.Core.Settings.Read();
        var now = $"{settings.Server}|{settings.AccountName}|{Window.Core.IsConnected}|{Study.State}";
        if (now == _shown) return;
        _shown = now;
        ShowConnections();
    }

    // ---------------------------------------------------------------------------------------- notifications

    /// <summary>Whether there are reminders, when the evening is and what it names: of the person, the same on every device.</summary>
    private void ShowNotifications()
    {
        _notifications = Study.Me?.Notifications;
        _ofThePerson.Children.Clear();
        _offEverywhere.Children.Clear();
        if (_notifications is { Reminders: false })
            _offEverywhere.Children.Add(MatFormFields.Row(T("Erinnerungen sind ausgeschaltet", "Reminders are off"), T("Gilt auf allen Geräten.", "The same on all devices."), Ui.Button("bell", T("Einschalten", "Turn on"), () => SaveNotifications(all => all with { Reminders = true }))));
        if (_notifications is not { } now || !Window.Core.Settings.Read().TellsEvening) return;
        var time = new Controls.TimeField(T("Uhrzeit", "Time"), now.Evening);
        void Take()
        {
            if (!time.IsValid) Frame.Message.Show(T("Gib eine Uhrzeit ein, zum Beispiel 17:00.", "Enter a time, for example 17:00."), MatInfoSeverity.Error);
            else if (time.Time != _notifications?.Evening) SaveNotifications(all => all with { Evening = time.Time });
        }
        time.LostFocus += (_, _) => Take();
        // It also closes while somebody types and nothing in it fits any more.
        time.DropDownClosed += (_, _) => { if (time.SelectedItem as string == time.Text) Take(); };
        time.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Take(); };
        var isLast = !Study.Has("cards");
        _ofThePerson.Children.Add(MatFormFields.Row(T("Uhrzeit", "Time"), now.Evening is null ? T("Ohne Uhrzeit kommt keine Nachricht.", "Without a time there is no notification.") : T("Gilt auf allen Geräten.", "The same on all devices."), time, isLast));
        if (isLast) return;
        var cards = new ToggleSwitch { IsChecked = now.Cards };
        cards.IsCheckedChanged += (_, _) => SaveNotifications(all => all with { Cards = cards.IsChecked == true });
        _ofThePerson.Children.Add(MatFormFields.SwitchRow(T("Mit den fälligen Karteikarten", "With the cards that are due"), null, cards, isLast: true));
    }

    private void SaveNotifications(Func<Core.Models.Notifications, Core.Models.Notifications> change) => Run(async () =>
    {
        if (Study.Me?.Notifications is not { } now) return;
        try { await Study.SaveNotificationsAsync(change(now)); }
        // What is shown is what is true, also after a refusal.
        finally { ShowNotifications(); }
    });

    // ---------------------------------------------------------------------------------------- connections

    private void ShowConnections()
    {
        var settings = Window.Core.Settings.Read();
        var isLost = Study.State == StudyState.SignedOut;
        void Connect() => Window.Open(Place.Today, () => new ConnectPage(Window), needsPerson: false);
        var row = !Window.Core.IsConnected
            ? new MatSettingRow { Title = "MatStudy", Description = T("Nicht verbunden", "Not connected"), Content = Ui.Button("plug", T("Verbinden", "Connect"), Connect, isPrimary: true) }
            : new MatSettingRow
            {
                Title = settings.Server, Description = isLost ? T("Die Verbindung wurde getrennt.", "The connection has ended.") : F("Angemeldet als {0}", "Signed in as {0}", settings.AccountName),
                Content = isLost ? new MatActionBar { Children = { Ui.Button("plug", T("Neu verbinden", "Connect again"), Connect, isPrimary: true), Ui.Button("x", T("Trennen", "Disconnect"), () => _ = DisconnectAsync()) } }
                    : Ui.Button("x", T("Trennen", "Disconnect"), () => _ = DisconnectAsync())
            };
        row.BorderThickness = default;
        _connections.Children.Clear();
        _connections.Children.Add(row);
    }

    private Task DisconnectAsync() => TryAsync(async () =>
    {
        // A last try, but nobody waits long for a server that does not answer.
        await Task.WhenAny(Study.SendAnswersAsync(), Task.Delay(TimeSpan.FromSeconds(5)));
        if (!await ConfirmDialog.AskAsync(Window, T("Computer trennen?", "Disconnect this computer?"),
                Study.AnswersWaiting is > 0 and var waiting ? F("Noch nicht gesendete Antworten zu Karteikarten: {0}. Sie gehen verloren.", "Flashcard answers not sent yet: {0}. They will be lost.", waiting)
                    : T("Alles bleibt in MatStudy. Hier siehst du es erst wieder, wenn du dich neu anmeldest.", "Everything stays in MatStudy. You see it here again once you sign in."), T("Trennen", "Disconnect"), isDestructive: true)) return;
        // Also when the page is left meanwhile: half a disconnecting would leave the key behind.
        await Window.Core.DisconnectAsync(default);
    });

    // ---------------------------------------------------------------------------------------- updates

    private IEnumerable<Control> UpdateRows()
    {
        var facts = new MatFacts { LabelWidth = 130, Facts = [new MatFact(T("Installiert", "Installed"), App.Version), new MatFact(T("Kanal", "Channel"), App.Channel switch { "release" => T("Release (stabil)", "Release (stable)"), "nightly" => T("Nightly (Vorschau)", "Nightly (preview)"), _ => T("Lokaler Build", "Local build") })] };
        _checked.Margin = new Thickness(0, 14, 0, 0);
        var buttons = new MatActionBar { Margin = new Thickness(0, 14, 0, 10) };
        yield return Ui.Card(facts);
        yield return _checked;
        yield return buttons;
        if (LauncherLink.IsManaged) buttons.Children.Add(Ui.Button("external", T("Im MatLauncher öffnen", "Open in MatLauncher"), () => LauncherLink.ShowInLauncher()));
        else if (Updater.CanUpdate) buttons.Children.AddRange([_install, _check]);
        buttons.Children.Add(Ui.Button("external", T("Versionen auf GitHub", "Versions on GitHub"), () => Ui.OpenExternal(AboutPage.Repository + "/releases")));
        if (!Updater.CanUpdate) yield break;
        var itself = new ToggleSwitch { IsChecked = Window.Core.Settings.Read().UpdatesItself };
        itself.IsCheckedChanged += (_, _) => Window.Core.Settings.Update(item => item with { UpdatesItself = itself.IsChecked == true });
        yield return MatFormFields.SwitchRow(T("Updates automatisch installieren", "Install updates automatically"), T("Nur bei geschlossenem Fenster.", "Only while the window is closed."), itself, isLast: true);
    }

    internal static string UpdateWords(Updater? updater) => LauncherLink.IsManaged ? T("MatLauncher hält MatStudy aktuell.", "MatLauncher keeps MatStudy up to date.")
        : !Updater.CanUpdate ? MatVersion.LocalNote(App.Channel) ?? T("Diese Kopie ist nicht installiert. Lade neue Versionen von GitHub.", "This copy is not installed. Get new versions from GitHub.")
        : updater?.Found is { } found ? F("Version {0} ist verfügbar.", "Version {0} is available.", found.Version)
        : updater?.LastCheck is { } last ? F("MatStudy ist aktuell. Zuletzt geprüft: {0}.", "MatStudy is up to date. Last checked: {0}.", Words.When(last))
        : T("Noch nicht geprüft.", "Not checked yet.");

    private void ShowUpdates()
    {
        if (_isInstalling) return;
        _checked.Text = UpdateWords(Window.Updater);
        _checked.IsVisible = _checked.Text.Length > 0;
        _install.IsVisible = Window.Updater?.Found is not null;
    }

    private Task CheckAsync() => TryAsync(async () =>
    {
        if (Window.Updater is not { } updater) return;
        _check.IsEnabled = false;
        try { await updater.CheckAsync(); }
        catch (HttpRequestException) { Frame.Message.Show(T("Das Internet ist gerade nicht erreichbar.", "The internet cannot be reached right now."), MatInfoSeverity.Error); }
        finally { _check.IsEnabled = true; }
        ShowUpdates();
    });

    private Task InstallAsync() => TryAsync(async () =>
    {
        if (Window.Updater is not { } updater || _isInstalling) return;
        _isInstalling = true;
        _checked.Text = T("Wird geladen, danach startet MatStudy neu …", "Loading, then MatStudy starts again …");
        _install.IsEnabled = _check.IsEnabled = false;
        try { await updater.InstallAsync(withWindow: true); }
        catch (HttpRequestException) { Frame.Message.Show(T("Das Internet ist gerade nicht erreichbar.", "The internet cannot be reached right now."), MatInfoSeverity.Error); }
        finally
        {
            _isInstalling = false;
            _install.IsEnabled = _check.IsEnabled = true;
            ShowUpdates();
        }
    });
}
