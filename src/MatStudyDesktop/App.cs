using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Presenters;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Styling;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Infrastructure;
using MatDesktop;
using Microsoft.Extensions.Logging;

namespace MatStudyDesktop;

/// <summary>One MatStudy per person: the connection, the icon next to the clock and the window, which comes and goes.</summary>
public sealed class App : Application
{
    public const string ProductName = "MatStudy", Accent = "#2f3a8f";
    private MatStudyApp? _core;
    internal Updater? Updater { get; private set; }
    private TrayIcon? _tray;
    private MainWindow? _window;
    private MatSingleInstance? _instance;
    private bool _isEnding;

    public App() => Name = ProductName;

    public static string Version { get; } = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    /// <summary>Without the day of the build: the foot of the menu has no room for it, Info has all of it.</summary>
    public static string ShortVersion { get; } = System.Text.RegularExpressions.Regex.Replace(Version, @"-\d{8}$", "");

    public static string Channel { get; } = Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(item => item.Key == "MatStudyChannel")?.Value ?? "local";

    public static int Build { get; } = int.TryParse(Assembly.GetExecutingAssembly().GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(item => item.Key == "MatStudyBuildNumber")?.Value, out var build) ? build : 0;

    /// <summary>Sent by a setup to the running program.</summary>
    private const string Exit = "--exit";

    /// <summary>null while MatStudy runs from a folder of the developer: then there is nothing to start by itself.</summary>
    public static Autostart? StartsWithComputer => OperatingSystem.IsWindows() ? InstallationFor(AppPaths.Find()) is var installation && installation.IsThis(Environment.ProcessPath) ? installation.Autostart : null
        : Environment.ProcessPath is { } path && (path.Contains(".app/Contents/MacOS/", StringComparison.Ordinal) || LinuxApp.Current is not null) ? new Autostart(path) : null;

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static Installation InstallationFor(AppPaths paths) => new(InstallPlaces.Default, Version, () =>
    {
        using var running = new MatSingleInstance(ProductName, paths.IsSeparate ? paths.DataFolder : null);
        return running.Knock([Exit], TimeSpan.FromSeconds(5));
    });

    /// <summary>The published program is its own setup: started from anywhere else than its folder it installs itself.</summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool RunSetup(string[] args, AppPaths paths, Action<int> end)
    {
        var installation = InstallationFor(paths);
        var (isUninstall, isQuiet) = (args.Contains(Installation.Uninstall), args.Contains(Installation.Quiet) || args.Contains(Installation.Update));
#if SINGLE_FILE
        var isSetup = isUninstall || isQuiet || !installation.IsThis(Environment.ProcessPath);
#else
        var isSetup = false;
#endif
        if (!isSetup) return false;
        UseLanguage(new JsonFile<Core.Models.AppSettings>(paths.SettingsFile).Read().Language);
        if (!isQuiet)
        {
            Setup.SetupWindow.Show(installation, paths, isUninstall, () => end(0));
            return true;
        }
        try
        {
            if (isUninstall) installation.Remove(null, _ => { });
            else
            {
                installation.Install(Environment.ProcessPath!, new InstallChoices(), _ => { });
                if (args.Contains(Installation.Update) || args.Contains(Installation.Start)) installation.StartInstalled(args.Contains(Installation.Show) ? "" : Program.Background);
            }
            end(0);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception)
        {
            Directory.CreateDirectory(paths.LogFolder);
            File.AppendAllText(Path.Combine(paths.LogFolder, "setup.log"), $"{DateTime.Now:s} {exception}\n");
            end(1);
        }
        return true;
    }

    public override void Initialize()
    {
        MatTheme.Install(this, new MatThemeOptions(Accent) { Icon = Ui.AppIcon });
        // What is disabled is quiet; MatDesktop says nothing about these two.
        Look(x => x.OfType<ComboBox>().Class(":disabled").Template().OfType<Border>().Name("Background"), new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Mat.Surface2")), new Setter(Border.BorderBrushProperty, new DynamicResourceExtension("Mat.Border")));
        Look(x => x.OfType<ComboBox>().Class(":disabled").Template().OfType<ContentControl>(), new Setter(ContentControl.ForegroundProperty, new DynamicResourceExtension("Mat.TextFaint")));
        Look(x => x.OfType<RepeatButton>().Class(":disabled").Template().OfType<ContentPresenter>(), new Setter(ContentPresenter.BackgroundProperty, null), new Setter(Visual.OpacityProperty, 0.4));
        // The last button of a number field lies over the round corners of its frame.
        Look(x => x.OfType<RepeatButton>().Name("PART_DecreaseButton").Template().OfType<ContentPresenter>(), new Setter(ContentPresenter.CornerRadiusProperty, new CornerRadius(0, MatTokens.Size.Radius - 1, MatTokens.Size.Radius - 1, 0)));
        // The icons of MatStudy that the family of programs does not have (the same file as in the browser).
        using (var icons = Ui.Open("app-icons.svg")) MatSprite.Add(icons);
        MatAppMenu.Install(this, ProductName, about: () => ShowWindow(window => window.Go(Place.About)), settings: () => ShowWindow(window => window.Go(Place.Settings)), quit: Quit);
    }

    private void Look(Func<Selector?, Selector> what, params Setter[] look)
    {
        var style = new Style(what);
        foreach (var setter in look) style.Setters.Add(setter);
        Styles.Add(style);
    }

    /// <summary>Before the first text is made.</summary>
    public static void UseLanguage(string setting)
    {
        MatLanguage.Apply(setting.Length > 0 ? setting : null);
        (CoreLanguage.IsGerman, CoreLanguage.Culture) = (MatLanguage.IsGerman, MatLanguage.Culture);
    }

    public static void UseTheme(string theme) => MatTheme.SetAppearance(theme switch { "light" => MatAppearance.Light, "dark" => MatAppearance.Dark, _ => MatAppearance.System });

    public override void OnFrameworkInitializationCompleted()
    {
        base.OnFrameworkInitializationCompleted();
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        var paths = AppPaths.Find();
        var args = desktop.Args ?? [];
        if (OperatingSystem.IsWindows() && RunSetup(args, paths, code => Ui.Post(() => desktop.Shutdown(code)))) return;
        _instance = new MatSingleInstance(ProductName, paths.IsSeparate ? paths.DataFolder : null);
        if (!_instance.TryClaim(args))
        {
            Ui.Post(() => desktop.Shutdown());
            return;
        }
        _instance.SecondStart += (_, second) => Ui.Post(() =>
        {
            if (second.Contains(Exit)) Quit();
            else if (!second.Contains(Program.Background)) ShowWindow();
        });

        _core = new MatStudyApp(paths, Version);
        UseLanguage(_core.Settings.Read().Language);
        UseTheme(_core.Settings.Read().Theme);
        _core.Study.Start();
        Updater = new Updater(_core, () => _window is not null);
        _tray = new TrayIcon(this, _core);
        _core.LogFor<App>().LogInformation("MatStudy {Version} has started", Version);
        if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            activatable.Activated += (_, activation) => { if (activation.Kind == ActivationKind.Reopen) ShowWindow(); };
        if (!args.Contains(Program.Background) || !_core.IsConnected) ShowWindow();
    }

    internal void ShowWindow(Action<MainWindow>? then = null)
    {
        if (_core is null || _isEnding) return;
        if (_window is null)
        {
            _window = new MainWindow(_core, Updater);
            _window.Closed += (_, _) =>
            {
                _window = null;
                if (OperatingSystem.IsMacOS()) MacDock.Show(false);
            };
        }
        if (OperatingSystem.IsMacOS()) MacDock.Show(true);
        _window.Show();
        _window.BringToFront();
        then?.Invoke(_window);
    }

    internal async void Quit()
    {
        if (_isEnding) return;
        _isEnding = true;
        _window?.Close();
        _tray?.Dispose();
        Updater?.Dispose();
        if (_core is not null) await _core.Study.StopAsync();
        _core?.Dispose();
        _instance?.Dispose();
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
