using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Controls;

/// <summary>The weeks a month touches, with the titles of what is on them. A click chooses a day, a second one begins an event on it, a click on a title opens it.</summary>
internal sealed class MonthGrid : Grid
{
    private readonly Dictionary<DateOnly, (Border Cell, Border Round, TextBlock Number)> _days = [];
    private readonly DateOnly _month;
    private DateOnly _chosen;
    /// <summary>What a day shows depends on its width: dots, titles, titles with the time.</summary>
    private readonly List<(FittingLines Lines, StackPanel Dots)> _contents = [];
    private readonly List<(TextBlock Text, string Title, string Time)> _titles = [];
    /// <summary>A day off has no dot: where there is no room for its title the day itself is tinted.</summary>
    private readonly HashSet<DateOnly> _free = [];
    private bool _hasDots;

    public MonthGrid(DateOnly month, DateOnly chosen, IReadOnlyList<CalendarEntry> events)
    {
        (_month, _chosen) = (new DateOnly(month.Year, month.Month, 1), chosen);
        var (from, weeks) = Range(_month);
        ColumnDefinitions = new ColumnDefinitions(string.Join(',', Enumerable.Repeat("*", 7)));
        RowDefinitions = new RowDefinitions("26" + string.Concat(Enumerable.Repeat(",*", weeks)));
        for (var column = 0; column < 7; column++)
        {
            var name = Ui.Text(Culture.DateTimeFormat.GetAbbreviatedDayName(from.AddDays(column).DayOfWeek).TrimEnd('.'), "MatText.Muted", wraps: false);
            (name.HorizontalAlignment, name.FontWeight) = (HorizontalAlignment.Center, FontWeight.SemiBold);
            Children.Add(name.Cell(0, column));
        }
        for (var at = 0; at < weeks * 7; at++) Children.Add(Day(from.AddDays(at), events).Cell(at / 7 + 1, at % 7));
        Mark();
        SizeChanged += (_, e) => Fit(e.NewSize.Width / 7);
    }

    private void Fit(double width)
    {
        _hasDots = width < 80;
        foreach (var (lines, dots) in _contents) (lines.IsVisible, dots.IsVisible) = (!_hasDots, _hasDots);
        foreach (var (text, title, time) in _titles) text.Text = width >= 135 && time.Length > 0 ? $"{time} {title}" : title;
        Mark();
    }

    public event Action<DateOnly>? Chosen;
    public event Action<DateOnly>? Adding;
    public event Action<CalendarEntry>? Opening;

    /// <summary>The first day that is shown, and how many weeks.</summary>
    public static (DateOnly From, int Weeks) Range(DateOnly month)
    {
        var first = new DateOnly(month.Year, month.Month, 1);
        var from = Words.WeekStart(first);
        return (from, (first.AddMonths(1).DayNumber - from.DayNumber + 6) / 7);
    }

    public void Choose(DateOnly day)
    {
        if (day == _chosen) return;
        _chosen = day;
        Mark();
        Chosen?.Invoke(day);
    }

    private Border Day(DateOnly day, IReadOnlyList<CalendarEntry> events)
    {
        var number = new TextBlock { Text = day.Day.ToString(Culture), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = day == Words.Today ? FontWeight.Bold : FontWeight.Medium };
        var round = new Border { MinWidth = 26, Height = 26, CornerRadius = new CornerRadius(13), Child = number };
        // The number is what the keyboard reaches; the mouse may use the whole day.
        var button = new Button { Content = round, Padding = default, MinHeight = 0, MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Left, Tag = day }.Themed("MatButton.Ghost").Named(Words.LongDay(day));
        button.Click += (_, _) => Choose(day);
        button.KeyDown += (_, e) =>
        {
            var by = e.Key switch { Key.Left => -1, Key.Right => 1, Key.Up => -7, Key.Down => 7, _ => 0 };
            if (by == 0 || !_days.TryGetValue(day.AddDays(by), out var next)) return;
            Choose(day.AddDays(by));
            ((Control)next.Round.Parent!).Focus(NavigationMethod.Directional);
            e.Handled = true;
        };
        var today = On(events, day);
        if (today.Exists(item => item.Kind == EntryKind.Free)) _free.Add(day);
        var lines = new FittingLines([.. today.Select(item => Title(item, day))]) { Margin = new Thickness(0, 3, 0, 0) };
        var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
        dots.Children.AddRange(today.Where(item => item.Kind != EntryKind.Free).Select(item => item.Color).Distinct().Take(4).Select(colour => new Avalonia.Controls.Shapes.Ellipse { Width = 7, Height = 7 }.Filled(Avalonia.Controls.Shapes.Shape.FillProperty, colour)));
        _contents.Add((lines, dots));
        var cell = new Border
        {
            Margin = new Thickness(2), Padding = new Thickness(4, 3), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Cursor = new Cursor(StandardCursorType.Hand),
            Child = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), Children = { button, lines.Cell(1, 0), dots.Cell(1, 0) } }
        };
        cell.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) return;
            Choose(day);
            if (e.ClickCount == 2) Adding?.Invoke(day);
        };
        if (day.Month != _month.Month) cell.Opacity = 0.5;
        _days[day] = (cell, round, number);
        return cell;
    }

    /// <summary>What is on a day, in the order of its lines: days off, what takes the whole day, then by time.</summary>
    public static List<CalendarEntry> On(IReadOnlyList<CalendarEntry> entries, DateOnly day) => [.. entries.Where(item => item.IsOn(day)).OrderBy(item => item.Kind != EntryKind.Free).ThenBy(item => item.Date == item.End && item.Time is not null).ThenBy(item => item.Time).ThenBy(item => item.Kind != EntryKind.Exam)];

    public static string IconOf(EntryKind kind) => kind switch { EntryKind.Exam => "clipboard", EntryKind.Homework => "check-square", EntryKind.Deadline => "clock", EntryKind.Free => "sun", _ => "calendar" };

    private Button Title(CalendarEntry item, DateOnly day)
    {
        // Exams and events over the whole day are filled: they are seen first. The rest is tinted, a day off is quiet.
        var isFilled = item.Kind == EntryKind.Exam || item.Kind == EntryKind.Event && (item.Time is null || item.Date != item.End);
        var time = item.Date == day && item.Time is { } start ? Words.Time(start) : "";
        var text = new TextBlock { Text = item.Title, FontSize = MatTokens.Type.FsXs, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        _titles.Add((text, item.Title, time));
        if (isFilled && item.Color is not null) text.Foreground = Brushes.White;
        else text.Use(TextBlock.ForegroundProperty, isFilled ? "Mat.OnAccent" : item.Kind == EntryKind.Free ? "Mat.TextMuted" : "Mat.Text");
        Control content = text;
        var tint = new Border { CornerRadius = new CornerRadius(4) };
        if (item.Kind == EntryKind.Free) tint.Use(Border.BackgroundProperty, "Mat.Surface3");
        else tint.Filled(Border.BackgroundProperty, item.Color).Opacity = isFilled ? 1 : 0.28;
        if (item.Kind is EntryKind.Homework or EntryKind.Deadline)
        {
            text.Margin = new Thickness(4, 0, 0, 0);
            content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { Ui.Glyph(IconOf(item.Kind), size: 11), text.Cell(0, 1) } };
        }
        var frame = new Panel { Height = 19, Children = { tint, new Border { Padding = new Thickness(5, 0), Child = content } } };
        var button = new Button { Padding = default, MinHeight = 0, Height = 19, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, IsTabStop = false, Content = frame, Template = new Avalonia.Controls.Templates.FuncControlTemplate<Button>((_, _) => frame) }.Named($"{time} {item.Title}".TrimStart());
        ToolTip.SetTip(button, string.Join('\n', new[] { item.Title, time }.Where(line => line.Length > 0)));
        button.Click += (_, _) =>
        {
            Choose(day);
            Opening?.Invoke(item);
        };
        return button;
    }

    private void Mark()
    {
        foreach (var (day, (cell, round, number)) in _days)
        {
            var isChosen = day == _chosen;
            cell.Use(Border.BorderBrushProperty, isChosen ? "Mat.Accent" : "Mat.Border").Use(Border.BackgroundProperty, isChosen ? "Mat.AccentSoft" : _hasDots && _free.Contains(day) ? "Mat.Surface3" : "Mat.Surface");
            if (day == Words.Today) round.Use(Border.BackgroundProperty, "Mat.Accent");
            number.Use(TextBlock.ForegroundProperty, day == Words.Today ? "Mat.OnAccent" : "Mat.Text");
        }
    }
}
