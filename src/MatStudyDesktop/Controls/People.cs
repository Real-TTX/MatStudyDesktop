using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Controls;

/// <summary>Somebody of a group as a coloured round with their initials.</summary>
internal static class People
{
    public static Border Round(string initials, string colour, double side = 32) => new()
    {
        Width = side, Height = side, CornerRadius = new CornerRadius(side / 2), Background = Ui.Colour(colour), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = initials, FontSize = Math.Round(side * 0.4), FontWeight = FontWeight.SemiBold, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
    };
}

/// <summary>Something that is on or off, in a frame of its own: a day of the week, a subject, a topic.</summary>
internal sealed class Chip : ToggleButton
{
    public Chip(string name, Control content, bool isOn)
    {
        this.Themed("MatRibbon.Toggle").Named(name);
        (Content, Padding, MinHeight, CornerRadius, HorizontalContentAlignment) = (content, new Thickness(12, 0), 34, new CornerRadius(17), HorizontalAlignment.Center);
        IsCheckedChanged += (_, _) => Show();
        IsChecked = isOn;
        Show();
    }

    protected override Type StyleKeyOverride => typeof(ToggleButton);
    public bool IsOn => IsChecked == true;
    private void Show() => this.Use(BorderBrushProperty, IsOn ? "Mat.Accent" : "Mat.BorderStrong");
}

/// <summary>One colour of the palette.</summary>
internal sealed class ColourChoice : WrapPanel
{
    private readonly List<RadioButton> _dots = [];

    public ColourChoice(IReadOnlyList<string> colours, string? chosen)
    {
        this.Named(T("Farbe", "Colour"));
        var index = Math.Max(0, colours.ToList().FindIndex(colour => string.Equals(colour, chosen, StringComparison.OrdinalIgnoreCase)));
        var group = Guid.NewGuid().ToString("N");
        for (var at = 0; at < colours.Count; at++)
        {
            var tick = new MatIcon { Icon = "check", Size = 16, StrokeWidth = 3, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var ring = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), BorderThickness = new Thickness(2), Child = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Ui.Colour(colours[at]), Child = tick } };
            var dot = new RadioButton { GroupName = group, IsChecked = at == index, Tag = colours[at], Margin = new Thickness(0, 0, 4, 4), Template = new Avalonia.Controls.Templates.FuncControlTemplate<RadioButton>((_, _) => ring) }.Named(F("Farbe {0}", "Colour {0}", at + 1));
            void Show()
            {
                tick.IsVisible = dot.IsChecked == true;
                ring.Use(Border.BorderBrushProperty, dot.IsChecked == true ? "Mat.Accent" : dot.IsFocused ? "Mat.FocusRing" : "Mat.Surface");
            }
            dot.IsCheckedChanged += (_, _) => Show();
            dot.GotFocus += (_, _) => Show();
            dot.LostFocus += (_, _) => Show();
            Show();
            _dots.Add(dot);
            Children.Add(dot);
        }
    }

    public string Chosen => _dots.FirstOrDefault(dot => dot.IsChecked == true)?.Tag as string ?? "";
}
