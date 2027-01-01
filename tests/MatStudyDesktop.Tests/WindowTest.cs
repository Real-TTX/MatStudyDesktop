using System.Globalization;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using MatDesktop;
using MatStudyDesktop.Core.Business;

// There is one Avalonia, one language and one day in a process.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace MatStudyDesktop.Tests;

/// <summary>The whole way through the window without a screen. MATSTUDY_SHOTS = a folder for pictures of every page, MATSTUDY_SHOTS_THEME = dark.</summary>
public abstract class WindowTest
{
    /// <summary>Ctrl, on a Mac ⌘.</summary>
    internal static readonly RawInputModifiers Command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;

    /// <summary>Times and numbers look as this computer writes them: for the tests always a German one.</summary>
    [ModuleInitializer]
    internal static void OnGermanComputer() => CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    /// <summary>Anna (or Lena, a student) is connected and the window is open. At the end every page that was opened is gone again.</summary>
    /// <param name="before">What the server is to be like before the window opens.</param>
    internal static async Task Run(string language, Func<TestPlace, MatStudyApp, MainWindow, Task> walk, bool isStudent = false, Action<FakeStudy>? before = null)
    {
        using var place = new TestPlace(isStudent);
        before?.Invoke(place.Server);
        using var session = new TestSession();
        // With a result, or nobody waits for the end of it.
        Assert.True(await session.Dispatch(async () =>
        {
            Prepare(language);
            _language = language;
            using var app = await place.ConnectAsync();
            var window = new MainWindow(app);
            window.Show();
            await walk(place, app, window);
            window.Close();
            await app.Study.StopAsync();
            return true;
        }, CancellationToken.None));
    }

    [ThreadStatic] private static string? _language;

    internal static void Prepare(string language)
    {
        App.UseLanguage(language);
        Words.Fixed = FakeStudy.Moment;
        if (Environment.GetEnvironmentVariable("MATSTUDY_SHOTS_THEME") == "dark") Application.Current!.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Dark;
    }

    /// <summary>A picture of the window, and the proof that no button is cut off.</summary>
    internal static async Task Shot(Window window, string name)
    {
        await Settle();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        if (Environment.GetEnvironmentVariable("MATSTUDY_SHOTS") is { Length: > 0 } folder) frame.Save(Path.Combine(Directory.CreateDirectory(folder).FullName, $"{_language ?? "de"}-{name}.png"));
        // What can be pressed is there as a whole, not cut off at the right.
        var cut = window.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible && item.TranslatePoint(new Point(item.Bounds.Width, 0), window) is { } end && end.X > window.Bounds.Width + 0.5).Select(Name).ToList();
        Assert.True(cut.Count == 0, $"{name}: cut off at the right: {string.Join(", ", cut)}");
        // Buttons whose words do not fit.
        var short_ = window.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible && item.Classes.Count == 0).SelectMany(item => item.GetVisualDescendants().OfType<TextBlock>().Where(text => text.TextTrimming == Avalonia.Media.TextTrimming.None && text.TextWrapping == Avalonia.Media.TextWrapping.NoWrap && text.TextLayout.Width > text.Bounds.Width + 1)).Select(text => text.Text).ToList();
        Assert.True(short_.Count == 0, $"{name}: words that do not fit: {string.Join(", ", short_)}");
    }

    /// <summary>A picture, and nothing went wrong on the page.</summary>
    internal static async Task Picture(Window window, string name)
    {
        await Shot(window, name);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<MatInfoBar>(), bar => bar.HasMessage);
    }

    /// <summary>As small as the window goes.</summary>
    internal static void Narrow(Window window) => (window.Width, window.Height) = (window.MinWidth, window.MinHeight);

    private static async Task Settle()
    {
        for (var round = 0; round < 14; round++)
        {
            await Task.Delay(20);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    internal static string? Name(Control control) => Avalonia.Automation.AutomationProperties.GetName(control) is { Length: > 0 } name ? name : control.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).FirstOrDefault(text => text is { Length: > 0 });
    internal static IEnumerable<TextBox> Boxes(Window window) => window.GetVisualDescendants().OfType<TextBox>();
    internal static List<string?> Texts(Window window) => [.. window.GetVisualDescendants().OfType<TextBlock>().Select(item => item.Text)];
    internal static Task Says(Window window, params string[] words) => Until(() => words.All(word => Texts(window).Contains(word)), () => $"missing: {string.Join(", ", words.Except(Texts(window).OfType<string>()))}");

    internal static async Task PressAsync(Window window, string name)
    {
        List<Button> buttons = [];
        Button? button = null;
        await Until(() =>
        {
            buttons = [.. window.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible)];
            return (button = buttons.Find(item => Name(item) == name)) is not null;
        }, () => $"no button “{name}”, but {string.Join(" | ", buttons.Select(Name))}");
        button!.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
    }

    /// <summary>Answers the question that comes, and waits until it is gone.</summary>
    /// <param name="picture">The name for a picture of it.</param>
    internal static async Task AnswerAsync(Window window, string name, string? picture = null)
    {
        await Until(() => window.OwnedWindows.Count > 0, () => "no question");
        if (picture is not null) await Shot(window.OwnedWindows[0], picture);
        await PressAsync(window.OwnedWindows[0], name);
        await Until(() => window.OwnedWindows.Count == 0);
    }

    /// <summary>A control by its name, as soon as it is there.</summary>
    internal static async Task<T> FindAsync<T>(Window window, string name) where T : Control
    {
        T? found = null;
        await Until(() => (found = window.GetVisualDescendants().OfType<T>().FirstOrDefault(item => item.IsEffectivelyVisible && Name(item) == name)) is not null, () => $"no {typeof(T).Name} “{name}”");
        return found!;
    }

    internal static MatFormField FormField(Window window, string label) => window.GetVisualDescendants().OfType<MatFormField>().First(field => field.IsEffectivelyVisible && field.Label == label);
    internal static TextBox FormBox(Window window, string label) => (TextBox)FormField(window, label).Content!;
    internal static Task HasAsync(Window window, string label) => Until(() => window.GetVisualDescendants().OfType<MatFormField>().Any(field => field.Label == label), () => "no field " + label);

    internal static async Task Until(Func<bool> isSo, Func<string>? why = null)
    {
        for (var round = 0; round < 200 && !isSo(); round++)
        {
            await Task.Delay(40);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        Assert.True(isSo(), why?.Invoke());
    }
}
