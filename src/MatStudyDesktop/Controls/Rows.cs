using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Controls;

/// <summary>The lines the pages share: lessons, homework, exams, events.</summary>
internal static class Rows
{
    /// <summary>A line one can press, over the whole width; null as the action makes it a plain one.</summary>
    public static Control Press(Control content, string name, Action? open)
    {
        if (open is null) return new Border { Child = content, Padding = new Thickness(10, 7) };
        var button = new Button { Content = content, Padding = new Thickness(10, 7), MinHeight = 0, FontWeight = FontWeight.Normal, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch }.Themed("MatButton.Ghost").Named(name);
        button.Click += (_, _) => open();
        return button;
    }

    /// <summary>A bar in the colour of its subject, a title, a quiet line below and something at the end.</summary>
    /// <param name="colour">null = of no subject.</param>
    public static Control Line(string? colour, string title, string details, Action? open, Control? end = null, bool isStruck = false, bool isLate = false)
    {
        var bar = new Border { Width = 4, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Stretch };
        if (colour is null) bar.Use(Border.BackgroundProperty, "Mat.BorderStrong");
        else bar.Background = Ui.Colour(colour);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 24, Children = { bar, Words(title, details, isStruck, isLate, new Thickness(12, 0)).Cell(0, 1) } };
        if (end is not null)
        {
            end.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(end.Cell(0, 2));
        }
        return Press(row, details.Length > 0 ? $"{title}, {details}" : title, open);
    }

    private static StackPanel Words(string title, string details, bool isStruck, bool isLate, Thickness margin)
    {
        var first = Ui.Text(title, wraps: false).Use(TextBlock.ForegroundProperty, isStruck ? "Mat.TextFaint" : "Mat.Text");
        first.FontWeight = FontWeight.Medium;
        if (isStruck) first.TextDecorations = TextDecorations.Strikethrough;
        var words = new StackPanel { Margin = margin, Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { first } };
        if (details.Length > 0) words.Children.Add(Ui.Text(details, "MatText.Muted", wraps: false).Use(TextBlock.ForegroundProperty, isLate ? "Mat.DangerText" : "Mat.TextMuted"));
        return words;
    }

    /// <summary>A lesson of a day: when, where, with whom, and what is different.</summary>
    public static Control Slot(Slot slot, Action? open, Control? end = null)
    {
        List<string> details = [MatStudyDesktop.Words.Times(slot.Start, slot.End)];
        if (slot.Room is { Length: > 0 } room) details.Add(room);
        if (slot.Teacher is { Length: > 0 } teacher) details.Add(teacher);
        return Line(slot.Subject.Color, slot.Subject.Name, string.Join(" · ", details), open, end ?? StateOf(slot), isStruck: !slot.TakesPlace);
    }

    /// <summary>"Cancelled", "Changed" …; null for a lesson that takes place as planned.</summary>
    public static Control? StateOf(Slot slot)
    {
        var (words, icon, tone) = StateWords(slot);
        return words.Length == 0 ? null : new MatStatePill(words, icon, tone);
    }

    /// <summary>The same for a place that has no room for a pill.</summary>
    public static (string Words, string Icon, MatTone Tone) StateWords(Slot slot) => slot.State switch
    {
        SlotState.Cancelled => (T("Entfällt", "Cancelled"), "x-circle", MatTone.Danger), SlotState.Changed => (T("Geändert", "Changed"), "edit", MatTone.Warning),
        SlotState.MovedAway or SlotState.MovedHere => (T("Verschoben", "Moved"), "repeat", MatTone.Warning), SlotState.Extra => (T("Zusätzlich", "Extra"), "plus", MatTone.Info), _ => ("", "", MatTone.Muted)
    };

    /// <summary>Homework: checked off at its round, opened everywhere else.</summary>
    /// <param name="showsDue">False where the day stands above the line.</param>
    public static Control Homework(Homework item, Action<bool>? check, Action? open, bool showsDue = true)
    {
        List<string> details = [];
        if (item.Subject is { } subject) details.Add(subject.Name);
        if (showsDue && item.Due is { } due) details.Add(MatStudyDesktop.Words.Day(due));
        if (item.DueTime is { } at) details.Add(MatStudyDesktop.Words.Time(at));
        if (item.Shared is { IsMe: false } shared) details.Add(F("von {0}", "by {0}", shared.Name));
        var end = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (item.Photos.Count > 0) end.Children.Add(Ui.Glyph("image", size: 15));
        if (item.Shared is not null) end.Children.Add(Ui.Glyph("users", size: 15));
        var line = Line(item.Subject?.Color, item.Text.ReplaceLineEndings(" "), string.Join(" · ", details), open, end, item.Done, !item.Done && item.Due < MatStudyDesktop.Words.Today);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { new CheckRound(item.Done, item.Text, check), line.Cell(0, 1) } };
    }

    /// <summary>A test or an exam: what, when, and how much of it is learned.</summary>
    public static Control Exam(Exam item, Action? open)
    {
        List<string> details = [MatStudyDesktop.Words.Day(item.Date) + (item.Start is { } at ? ", " + MatStudyDesktop.Words.Time(at) : "")];
        if (item.Room is { Length: > 0 } room) details.Add(room);
        if (item.Topics.Count > 0) details.Add(F("{0} von {1} gelernt", "{0} of {1} learned", item.Topics.Count(topic => topic.Done), item.Topics.Count));
        var days = item.Date.DayNumber - MatStudyDesktop.Words.Today.DayNumber;
        return Line(item.Subject?.Color, item.Title, string.Join(" · ", details), open, days < 0 ? null : new MatStatePill(MatStudyDesktop.Words.Until(item.Date), "clock", days <= 3 ? MatTone.Warning : MatTone.Muted));
    }

    /// <summary>An event: when and where.</summary>
    /// <param name="showsDay">The day before the time, in lists of several days.</param>
    public static Control Event(Occurrence item, DateOnly day, Action? open, bool showsDay = false)
    {
        List<string> details = [];
        if (showsDay) details.Add(MatStudyDesktop.Words.Day(item.Start));
        if (!showsDay || item.StartTime is not null) details.Add(MatStudyDesktop.Words.TimeOf(item, showsDay ? item.Start : day));
        if (item.Location is { Length: > 0 } place) details.Add(place);
        return Line(item.Subject?.Color, item.Title, string.Join(" · ", details), open, item.Shared is null ? null : Ui.Glyph("users", size: 15));
    }

    /// <summary>A card with a heading, lines and, at the right of the heading, a way to the rest.</summary>
    public static Border Card(string icon, string title, IEnumerable<Control> lines, Control? action = null)
    {
        var heading = Ui.Text(title, "MatText.SectionTitle", wraps: false);
        heading.VerticalAlignment = VerticalAlignment.Center;
        Avalonia.Automation.AutomationProperties.SetHeadingLevel(heading, 2);
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(10, 2, 4, 6), MinHeight = 30, Children = { Ui.Glyph(icon, "Mat.AccentText", 18), heading.Cell(0, 1) } };
        heading.Margin = new Thickness(10, 0);
        if (action is not null) head.Children.Add(action.Cell(0, 2));
        var column = new StackPanel { Children = { head } };
        column.Children.AddRange(lines);
        return Ui.Card(column, 10);
    }

    /// <summary>A quiet line in a card without entries.</summary>
    public static Control Nothing(string words)
    {
        var text = Ui.Text(words, "MatText.Muted");
        text.Margin = new Thickness(10, 6);
        return text;
    }
}

/// <summary>The round in front of an entry: a click checks it off or puts it back.</summary>
internal sealed class CheckRound : Button
{
    public CheckRound(bool isDone, string name, Action<bool>? check)
    {
        this.Themed("MatButton.Icon");
        (VerticalAlignment, IsEnabled) = (VerticalAlignment.Center, check is not null);
        var tick = new MatIcon { Icon = "check", Size = 13, StrokeWidth = 3.4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = isDone }.Use(MatIcon.ForegroundProperty, "Mat.Surface");
        var round = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), BorderThickness = new Thickness(2), Child = tick }.Use(Border.BorderBrushProperty, isDone ? "Mat.Success" : "Mat.BorderStrong");
        if (isDone) round.Use(Border.BackgroundProperty, "Mat.Success");
        Content = round;
        this.Named(isDone ? F("„{0}“ wieder öffnen", "Put “{0}” back", name) : F("„{0}“ abhaken", "Check off “{0}”", name));
        PointerEntered += (_, _) => { if (!isDone) round.Use(Border.BorderBrushProperty, "Mat.Success"); };
        PointerExited += (_, _) => { if (!isDone) round.Use(Border.BorderBrushProperty, "Mat.BorderStrong"); };
        Click += (_, _) =>
        {
            // Seen at once; the answer of the server draws the list anew.
            tick.IsVisible = !isDone;
            if (!isDone) round.Use(Border.BackgroundProperty, "Mat.Success");
            else round.Background = Brushes.Transparent;
            check?.Invoke(!isDone);
        };
    }

    protected override Type StyleKeyOverride => typeof(Button);
}
