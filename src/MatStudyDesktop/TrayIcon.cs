using Avalonia.Media.Imaging;
using Avalonia.Threading;
using MatDesktop;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop;

/// <summary>The icon next to the clock or in the menu bar: how the connection is, the window, and what is to be said (events, homework, the evening).</summary>
internal sealed class TrayIcon : IDisposable
{
    private readonly App _app;
    private readonly MatStudyApp _core;
    private readonly MatTrayMenu _menu;
    private readonly MatTray _tray;
    private readonly Reminders _reminders;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(15) };
    private bool _isLooking;

    public TrayIcon(App app, MatStudyApp core)
    {
        (_app, _core, _reminders) = (app, core, new Reminders(core));
        _menu = new MatTrayMenu(App.ProductName, App.Version, app.Quit)
        {
            Open = () => app.ShowWindow(),
            Info = () => app.ShowWindow(window => window.Go(Place.About)),
            Settings = () => app.ShowWindow(window => window.Go(Place.Settings)),
            LogFolder = () => Ui.OpenExternal(core.Paths.LogFolder)
        };
        Fill();
        _tray = new MatTray(app, _menu, new Bitmap(Ui.Open(OperatingSystem.IsMacOS() ? "tray-macos.png" : "logo-64.png")));
        core.Study.Changed += OnChanged;
        core.Study.ChangedElsewhere += _reminders.Forget;
        _timer.Tick += (_, _) => _ = LookAsync();
        _timer.Start();
    }

    private void OnChanged() => Ui.Post(() =>
    {
        Fill();
        _tray.Refresh();
    });

    private void Fill()
    {
        var (_, words) = ServerLine.StateOf(_core.Study.State);
        _menu.State = _core.Study.State switch
        {
            StudyState.NotConnected => MatState.NotSetUp,
            StudyState.SignedOut => MatState.Custom(words, "--mat-danger", MatStateMark.Cross),
            StudyState.Away or StudyState.Locked => MatState.Custom(words, "--mat-warning", MatStateMark.Ring),
            _ => MatState.Custom(words, "--mat-success", MatStateMark.None)
        };
        _menu.ClearOwn();
        if (_core.Study.Me?.Kind is null) return;
        if (_core.Study.Has("timetable")) _menu.AddOwn(T("Stundenplan", "Timetable"), () => _app.ShowWindow(window => window.Go(Place.Timetable)));
        if (_core.Study.Has("homework")) _menu.AddOwn(_core.Study.IsUniversity ? T("Aufgaben", "Assignments") : T("Hausaufgaben", "Homework"), () => _app.ShowWindow(window => window.Go(Place.Homework)));
    }

    private async Task LookAsync()
    {
        if (_isLooking) return;
        _isLooking = true;
        try
        {
            foreach (var note in await _reminders.LookAsync(default))
                MatNotification.Show(note.Title, note.Text, isWarning: false, () => _app.ShowWindow(window => window.Go(note.Place switch { NotePlace.Homework => Place.Homework, NotePlace.Calendar => Place.Calendar, _ => Place.Today })));
        }
        // Without a connection there is nothing new; it looks again.
        catch (Exception exception) when (exception is HttpRequestException or StudyException or NotConnectedException or OperationCanceledException) { }
        finally { _isLooking = false; }
    }

    public void Dispose()
    {
        _timer.Stop();
        _core.Study.Changed -= OnChanged;
        _core.Study.ChangedElsewhere -= _reminders.Forget;
        _tray.Dispose();
    }
}
