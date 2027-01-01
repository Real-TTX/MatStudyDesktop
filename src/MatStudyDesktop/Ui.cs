using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using MatStudyDesktop.Core.Models;
using MatDesktop;

namespace MatStudyDesktop;

/// <summary>What every page needs: pictures, texts for times and sizes, the few building blocks. The look is MatDesktop's.</summary>
internal static class Ui
{
    private static readonly Lazy<WindowIcon> Mini = new(() => new WindowIcon(Open("matstudy.ico")));
    private static readonly Lazy<Bitmap> Mark = new(() => new Bitmap(Open("logo-256.png")));

    public static WindowIcon AppIcon => Mini.Value;
    public static Bitmap Logo => Mark.Value;
    public static Stream Open(string asset) => AssetLoader.Open(new Uri("avares://MatStudyDesktop/Assets/" + asset));
    public static void Post(Action action) => Dispatcher.UIThread.Post(action);

    public static ControlTheme Theme(string key) => Application.Current!.TryGetResource(key, null, out var value) && value is ControlTheme theme
        ? theme : throw new InvalidOperationException($"The control theme {key} is missing.");

    /// <summary>A page of the browser or a folder.</summary>
    public static void OpenExternal(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { }
    }

    /// <summary>A page of the internet; what somebody else has typed may be anything else, and that is not opened.</summary>
    public static bool IsPage(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var url) && url.Scheme is "https" or "http" && url.Host.Length > 0;

    public static void OpenPage(string address)
    {
        if (IsPage(address)) OpenExternal(address);
    }

    public static TextBlock Text(string text, string? theme = null, bool wraps = true)
    {
        var block = new TextBlock { Text = text, TextWrapping = wraps ? TextWrapping.Wrap : TextWrapping.NoWrap, TextTrimming = wraps ? TextTrimming.None : TextTrimming.CharacterEllipsis };
        return theme is null ? block : block.Themed(theme);
    }

    public static Button Button(string icon, string text, Action click, bool isPrimary = false)
    {
        var button = new Button { Content = new MatIconLabel { Icon = icon, Text = text }, VerticalAlignment = VerticalAlignment.Center };
        if (isPrimary) button.Theme = Theme("MatButton.Primary");
        AutomationProperties.SetName(button, text);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button Danger(string icon, string text, Action click) => Button(icon, text, click).Themed("MatButton.Danger");

    public static MenuItem MenuItem(string icon, string text, Action click)
    {
        var item = new MenuItem { Header = text, Icon = new MatIcon { Icon = icon, Size = 16 } };
        item.Click += (_, _) => click();
        return item;
    }

    public static T Named<T>(this T control, string name) where T : Control
    {
        AutomationProperties.SetName(control, name);
        return control;
    }

    public static T AtLeft<T>(this T control) where T : Control
    {
        control.HorizontalAlignment = HorizontalAlignment.Left;
        return control;
    }

    public static Border Card(Control content, double padding = 18) => new Border { Child = content, Padding = new Thickness(padding) }.Themed("MatCard");

    /// <summary>"Mat" and, in the colour of the app, "Study".</summary>
    public static TextBlock WordMark()
    {
        var mark = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold }.Use(TextBlock.FontSizeProperty, "Mat.FontSizeXl");
        var second = new Run("Study");
        second.Bind(TextElement.ForegroundProperty, mark.GetResourceObservable("Mat.AccentText"));
        mark.Inlines = [new Run("Mat"), second];
        return mark;
    }

    /// <summary>A button that is only an icon; its name is the tooltip and what a screen reader says.</summary>
    public static Button Icon(string icon, string name, Action click)
    {
        var button = new Button { Content = new MatIcon { Icon = icon, Size = 18 }, VerticalAlignment = VerticalAlignment.Center }.Themed("MatButton.Icon").Named(name);
        ToolTip.SetTip(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    public static Button Link(string text, Action click)
    {
        var button = new Button { Content = text, VerticalAlignment = VerticalAlignment.Center }.Themed("MatButton.Link");
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>The colour of a subject or a group; they are data and the same in both appearances, white is readable on each.</summary>
    public static IBrush Colour(string? hex, double opacity = 1) => new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.TryParse(hex, out var colour) ? colour : Color.Parse(App.Accent), opacity);

    /// <summary>A line of a list: icon, two lines of text, something at the end.</summary>
    public static Grid Row(Control lead, string title, string detail, Control? end = null, bool wraps = false)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Children = { Text(title, wraps: false) } };
        if (detail.Length > 0) text.Children.Add(Text(detail, "MatText.Muted", wraps));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(0, 9), Children = { lead, text } };
        // Margins, not ColumnSpacing: with it a long text makes the grid wider than its place.
        text.Margin = new Thickness(14, 0);
        lead.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 1);
        if (end is null) return row;
        end.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(end, 2);
        row.Children.Add(end);
        return row;
    }

    public static MatIcon Glyph(string icon, string color = "Mat.TextMuted", double size = 20) => new MatIcon { Icon = icon, Size = size, VerticalAlignment = VerticalAlignment.Center }.Use(MatIcon.ForegroundProperty, color);
}
