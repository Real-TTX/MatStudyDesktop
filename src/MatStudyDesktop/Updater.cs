using Avalonia.Threading;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Platform;
using Microsoft.Extensions.Logging;

namespace MatStudyDesktop;

/// <summary>Looks for a new version a few times a day and puts it in place when nobody is disturbed: no window is open.</summary>
internal sealed class Updater : IDisposable
{
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromMinutes(20) };
    private readonly MatStudyApp _core;
    private readonly Func<bool> _isWindowOpen;
    private readonly Updates _updates;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(2) };
    private DateTimeOffset _next;
    private bool _isBusy;

    public Updater(MatStudyApp core, Func<bool> isWindowOpen)
    {
        (_core, _isWindowOpen) = (core, isWindowOpen);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("MatStudy");
        _updates = new Updates(core.Paths, _http, App.Channel, App.Build, core.LogFor<Updater>());
        _timer.Tick += (_, _) => _ = LookAsync();
        if (CanUpdate) _timer.Start();
    }

    /// <summary>A build of a developer has nothing to look for, and what MatLauncher has installed it also keeps up to date.</summary>
    public static bool CanUpdate => App.Channel == Updates.Channel && App.StartsWithComputer is not null && !LauncherLink.IsManaged;

    /// <summary>It has looked.</summary>
    public event Action? Changed;

    /// <summary>When it last got an answer.</summary>
    public DateTimeOffset? LastCheck { get; private set; }

    /// <summary>The newer version that was found.</summary>
    public UpdateManifest? Found { get; private set; }

    /// <returns>True when there is a newer one.</returns>
    public async Task<bool> CheckAsync()
    {
        _next = DateTimeOffset.UtcNow.AddHours(6);
        Found = await _updates.FindAsync(default);
        LastCheck = DateTimeOffset.UtcNow;
        Changed?.Invoke();
        return Found is not null;
    }

    /// <summary>Loads it and starts it; right after that this program ends.</summary>
    public async Task InstallAsync(bool withWindow)
    {
        if (_isBusy) return;
        _isBusy = true;
        try
        {
            if (await Task.Run(() => _updates.LoadAsync(default)) is not { } package) return;
            await Task.Run(() => _updates.Start(package, withWindow));
            if (!OperatingSystem.IsWindows()) (Avalonia.Application.Current as App)?.Quit();
        }
        finally { _isBusy = false; }
    }

    // On a Mac the new version could not start while the display sleeps, and the reminders would be missing.
    private bool IsQuiet => MatDesktop.MatDisplay.IsOn && !_isWindowOpen();

    private async Task LookAsync()
    {
        if (_next == default) _updates.CleanUp();
        try
        {
            if (_isBusy || !CanUpdate || !_core.Settings.Read().UpdatesItself) return;
            if (Found is null && DateTimeOffset.UtcNow < _next) return;
            if ((Found is not null || await CheckAsync()) && _updates.MayInstallItself(Found!) && IsQuiet) await InstallAsync(withWindow: false);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException or System.ComponentModel.Win32Exception)
        {
            _core.LogFor<Updater>().LogInformation("No update: {Reason}", exception.Message);
            (_next, Found) = (DateTimeOffset.UtcNow.AddHours(1), null);
            Changed?.Invoke();
        }
    }

    public void Dispose()
    {
        _timer.Stop();
        _http.Dispose();
    }
}
