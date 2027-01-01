using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MatDesktop;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Controls;

/// <summary>A week as it really is: the days as columns, the time from top to bottom. A lesson is as high as it is long, lessons at the same time stand side by side. It fills the height it gets; only when the lessons would be too flat to read it scrolls.</summary>
internal sealed class WeekGrid : Grid
{
    private const double Head = 38, Flattest = 24, Natural = 1.15, Steepest = 2.2;
    private readonly Board _board;
    private readonly double _minutes, _least;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(20) };

    /// <param name="open">null = only to look at.</param>
    /// <param name="add">A double click or the plus on an empty place; null = nothing is entered here.</param>
    /// <param name="takes">The days on which a lesson can be entered; null = all of them.</param>
    public WeekGrid(IReadOnlyList<PlanDay> days, IReadOnlyList<Period> periods, Action<Slot>? open, Action<DateOnly, TimeOnly>? add, Func<DateOnly, bool>? takes = null)
    {
        var shown = Shown(days);
        var rows = RowsOf(periods, [.. shown.SelectMany(day => day.Lessons)]);
        var (from, to) = (rows.Min(row => Minute(row.Start)), rows.Max(row => Minute(row.End)));
        foreach (var slot in shown.SelectMany(day => day.Lessons)) (from, to) = (Math.Min(from, Minute(slot.Start)), Math.Max(to, Minute(slot.End)));
        _minutes = to - from;
        _least = Flattest / Math.Max(30, rows.Min(row => Minute(row.End) - Minute(row.Start)));
        _board = new Board(from, shown.Count);

        RowDefinitions = new RowDefinitions($"{Head},*");
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions(Board.Rail + string.Concat(Enumerable.Repeat(",*", shown.Count))) };
        for (var at = 0; at < shown.Count; at++) head.Children.Add(DayName(shown[at]).Cell(0, at + 1));
        Children.Add(head);
        Children.Add(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = _board }.Cell(1, 0));

        foreach (var row in rows) _board.Put(new RowName(row), -1, Minute(row.Start), Minute(row.End));
        var today = shown.ToList().FindIndex(day => day.Date == Words.Today);
        for (var at = 0; at < shown.Count; at++)
        {
            var day = shown[at];
            if (IsOff(day))
            {
                // The same days off side by side are one field.
                if (at > 0 && IsOff(shown[at - 1]) && shown[at - 1].Free == day.Free) continue;
                _board.Put(DaysOff(day.Free!), at, from, to, shown.Skip(at).TakeWhile(one => IsOff(one) && one.Free == day.Free).Count());
                continue;
            }
            var isOpen = add is not null && takes?.Invoke(day.Date) != false;
            foreach (var row in rows) _board.Put(Place(day, row, isOpen && !day.Lessons.Any(slot => slot.Start <= row.Start && slot.End >= row.End) ? add : null), at, Minute(row.Start), Minute(row.End));
            // Below the lessons: through their words it would look like one that is cancelled.
            if (at == today) _board.ShowNow(today);
            foreach (var (slot, lane, lanes) in Lanes(day.Lessons)) _board.Put(new Block(slot, !(rows.Any(row => row.Start == slot.Start) && rows.Any(row => row.End == slot.End)), open), at, Minute(slot.Start), Minute(slot.End), 1, lane, lanes);
        }
        _clock.Tick += (_, _) => _board.InvalidateArrange();
        AttachedToVisualTree += (_, _) => _clock.Start();
        DetachedFromVisualTree += (_, _) => _clock.Stop();
    }

    /// <summary>Monday to Friday, Saturday and Sunday only when something is there.</summary>
    public static IReadOnlyList<PlanDay> Shown(IReadOnlyList<PlanDay> days) => [.. days.Take(Math.Max(5, days.Select((day, at) => day.Lessons.Count > 0 ? at + 1 : 0).DefaultIfEmpty().Max()))];

    /// <summary>For tests: what the lessons show at the size they have.</summary>
    internal IEnumerable<string> Said => _board.Children.OfType<Block>().Select(block => block.Said);

    protected override Size MeasureOverride(Size available)
    {
        // In a page that scrolls itself there is no height to fill.
        _board.Scale = double.IsInfinity(available.Height) ? Math.Max(Natural, _least) : Math.Clamp((available.Height - Head) / _minutes, _least, Steepest);
        return base.MeasureOverride(available);
    }

    // ---------------------------------------------------------------------------------------- what stands where

    private static double Minute(TimeOnly time) => time.ToTimeSpan().TotalMinutes;
    private static bool IsOff(PlanDay day) => day.Free is not null && day.Lessons.Count == 0;

    /// <summary>A line of the week: a period with its number, or a time without one.</summary>
    private sealed record Row(int? Number, TimeOnly Start, TimeOnly End, bool IsHour = false);

    /// <summary>The periods and the times of lessons outside of them; without periods the hours.</summary>
    private static List<Row> RowsOf(IReadOnlyList<Period> periods, IReadOnlyList<Slot> slots)
    {
        if (periods.Count == 0)
        {
            var first = slots.Select(slot => slot.Start.Hour).Append(8).Min();
            var last = slots.Select(slot => slot.End.Hour + (slot.End.Minute > 0 ? 1 : 0)).Append(15).Max();
            return [.. Enumerable.Range(first, last - first).Select(hour => new Row(null, new TimeOnly(hour, 0), hour == 23 ? new TimeOnly(23, 59) : new TimeOnly(hour + 1, 0), IsHour: true))];
        }
        List<Row> rows = [.. periods.Select(period => new Row(period.Number, period.Start, period.End))];
        foreach (var slot in slots)
            if (rows.All(row => slot.End <= row.Start || slot.Start >= row.End)) rows.Add(new Row(null, slot.Start, slot.End));
        return rows;
    }

    /// <summary>Lessons that overlap share the width of their day.</summary>
    private static IEnumerable<(Slot Slot, int Lane, int Lanes)> Lanes(IReadOnlyList<Slot> slots)
    {
        List<(Slot Slot, int Lane)> group = [];
        var ends = new List<TimeOnly>();
        foreach (var slot in slots.OrderBy(slot => slot.Start).ThenBy(slot => slot.End))
        {
            if (ends.Count > 0 && ends.Max() <= slot.Start)
            {
                foreach (var (one, at) in group) yield return (one, at, ends.Count);
                group.Clear();
                ends.Clear();
            }
            var lane = ends.FindIndex(end => end <= slot.Start);
            if (lane < 0)
            {
                lane = ends.Count;
                ends.Add(slot.End);
            }
            ends[lane] = slot.End;
            group.Add((slot, lane));
        }
        foreach (var (one, at) in group) yield return (one, at, ends.Count);
    }

    // ---------------------------------------------------------------------------------------- the parts

    private static StackPanel DayName(PlanDay day)
    {
        var isToday = day.Date == Words.Today;
        var name = new TextBlock { Text = Culture.DateTimeFormat.GetAbbreviatedDayName(day.Date.DayOfWeek).TrimEnd('.'), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }.Use(TextBlock.ForegroundProperty, isToday ? "Mat.AccentText" : "Mat.TextMuted");
        var number = new TextBlock { Text = day.Date.Day.ToString(Culture), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.Use(TextBlock.ForegroundProperty, isToday ? "Mat.OnAccent" : "Mat.Text");
        var round = new Border { MinWidth = 26, Height = 26, CornerRadius = new CornerRadius(13), Child = number };
        if (isToday) round.Use(Border.BackgroundProperty, "Mat.Accent");
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { name, round } }.Named(Words.LongDay(day.Date) + (day.Free is { } off ? ", " + off : ""));
        if (day.Free is { } free && day.Lessons.Count > 0) line.Children.Add(Ui.Text(free, "MatText.Faint", wraps: false));
        return line;
    }

    /// <summary>The number of a period and when it is, at the left.</summary>
    private sealed class RowName : Panel
    {
        public RowName(Row row)
        {
            static TextBlock Small(TimeOnly time, VerticalAlignment at, Thickness margin) => new TextBlock { Text = Words.Time(time), FontSize = MatTokens.Type.FsXs, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = at, Margin = margin }.Use(TextBlock.ForegroundProperty, "Mat.TextMuted");
            if (row.Number is { } number) Children.Add(new TextBlock { Text = number.ToString(Culture), FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 3, 0, 0) }.Use(TextBlock.ForegroundProperty, "Mat.Text"));
            Children.Add(Small(row.Start, VerticalAlignment.Top, new Thickness(0, 4, 8, 0)));
            if (row.IsHour) return;
            var end = Small(row.End, VerticalAlignment.Bottom, new Thickness(0, 0, 8, 4));
            Children.Add(end);
            SizeChanged += (_, e) => end.IsVisible = e.NewSize.Height >= 40;
        }
    }

    private static Border DaysOff(string name)
    {
        var words = Ui.Text(name, "MatText.Muted");
        (words.TextAlignment, words.FontWeight) = (TextAlignment.Center, FontWeight.SemiBold);
        return new Border
        {
            CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 1), Padding = new Thickness(10, 0),
            Child = new StackPanel { Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Glyph("sun", "Mat.TextFaint", 22), words } }
        }.Use(Border.BackgroundProperty, "Mat.Surface3");
    }

    /// <summary>An empty place of a day, with a plus under the mouse.</summary>
    private static Border Place(PlanDay day, Row row, Action<DateOnly, TimeOnly>? add)
    {
        var place = new Border { CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 1) }.Use(Border.BackgroundProperty, "Mat.Surface2");
        if (add is null) return place;
        void Add() => add(day.Date, row.Start);
        var plus = Ui.Icon("plus", F("{0}, {1}, {2}", "{0}, {1}, {2}", Pages.LessonWords.Add, Culture.DateTimeFormat.GetDayName(day.Date.DayOfWeek), Words.Time(row.Start)), Add);
        // The way for the keyboard is the button of the page; forty more stops would be in the way.
        (plus.Width, plus.Height, plus.MinHeight, plus.Opacity, plus.IsTabStop, plus.HorizontalAlignment) = (24, 22, 0, 0, false, HorizontalAlignment.Center);
        place.Child = plus;
        place.PointerEntered += (_, _) => { plus.Opacity = 1; place.Use(Border.BackgroundProperty, "Mat.Surface3"); };
        place.PointerExited += (_, _) => { plus.Opacity = 0; place.Use(Border.BackgroundProperty, "Mat.Surface2"); };
        place.DoubleTapped += (_, _) => Add();
        return place;
    }

    /// <summary>A lesson in the colour of its subject. What it says depends on the room it has: the name first, then a line for each fact, the last ones together.</summary>
    private sealed class Block : Border
    {
        private const double Line = 16;
        private readonly Slot _slot;
        private readonly TextBlock _name = new() { FontSize = MatTokens.Type.FsSm, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        private readonly StackPanel _lines = new();
        private readonly List<Fact> _facts = [];
        private readonly Border _inside;

        private sealed record Fact(string Words, string? Colour = null);

        /// <param name="isOwnTime">It does not begin and end with a line of the week, so it says when it is.</param>
        public Block(Slot slot, bool isOwnTime, Action<Slot>? open)
        {
            _slot = slot;
            var (state, icon, tone) = Rows.StateWords(slot);
            var isOff = !slot.TakesPlace;
            if (state.Length > 0) _facts.Add(new Fact(state, MatTones.Text(tone)));
            if (slot.Room is { Length: > 0 } room) _facts.Add(new Fact(room, slot.RoomChanged ? "Mat.WarningText" : null));
            if (slot.Kind != LessonKind.Lesson) _facts.Add(new Fact(Words.Of(slot.Kind)));
            if (slot.Teacher is { Length: > 0 } teacher) _facts.Add(new Fact(teacher, slot.TeacherChanged ? "Mat.WarningText" : null));
            if (slot.Note is { Length: > 0 } note) _facts.Add(new Fact(note));

            List<string> all = [slot.Subject.Name, Words.Times(slot.Start, slot.End), .. _facts.Select(fact => fact.Words)];
            if (isOwnTime) _facts.Insert(state.Length > 0 ? 1 : 0, new Fact(all[1]));

            _name.Use(TextBlock.ForegroundProperty, isOff ? "Mat.TextMuted" : "Mat.Text");
            if (isOff) _name.TextDecorations = TextDecorations.Strikethrough;
            var mark = Ui.Glyph(icon, MatTones.Text(tone), 14);
            (mark.VerticalAlignment, mark.Margin) = (VerticalAlignment.Top, new Thickness(4, 5, 0, 0));
            var words = new DockPanel { Margin = new Thickness(8, 0, 6, 0) };
            if (state.Length > 0) words.Children.Add(mark.Docked(Dock.Right));
            words.Children.Add(new StackPanel { Children = { _name, _lines } });
            var bar = new Border { Width = 4, Background = Ui.Colour(slot.Subject.Color, isOff ? 0.35 : 1) };
            _inside = new Border { Background = Ui.Colour(slot.Subject.Color, isOff ? 0.06 : 0.16), Child = new DockPanel { Children = { bar.Docked(Dock.Left), words } } };
            // The colour lies on the surface, not on the empty places below it.
            var frame = new Border { CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = _inside }.Use(Border.BackgroundProperty, "Mat.Surface");
            Margin = new Thickness(0, 1);

            ToolTip.SetTip(this, string.Join('\n', all));
            var name = string.Join(", ", all.Prepend(Words.LongDay(slot.Date)));
            if (open is null) Child = frame.Named(name);
            else
            {
                var button = new Button { Content = frame, Padding = default, BorderThickness = default, MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, FontWeight = FontWeight.Normal }.Themed("MatButton.Ghost").Named(name);
                button.Click += (_, _) => open(slot);
                button.PointerEntered += (_, _) => _inside.Background = Ui.Colour(slot.Subject.Color, isOff ? 0.12 : 0.26);
                button.PointerExited += (_, _) => _inside.Background = Ui.Colour(slot.Subject.Color, isOff ? 0.06 : 0.16);
                Child = button;
            }
            SizeChanged += (_, e) => Fit(e.NewSize);
        }

        public string Said => string.Join('\n', _lines.Children.OfType<TextBlock>().Prepend(_name).Select(text => text.Inlines is { Count: > 0 } runs ? string.Concat(runs.OfType<Run>().Select(run => run.Text)) : text.Text));

        private void Fit(Size size)
        {
            var isNarrow = size.Width < 86;
            var above = Math.Clamp((size.Height - 19) / 2, 1, 5);
            var rest = size.Height - 19 - above * 2;
            (_name.Parent as Control)!.Margin = new Thickness(0, above, 0, 0);
            var name = isNarrow ? _slot.Subject.Short : _slot.Subject.Name;
            _lines.Children.Clear();
            _name.Inlines = [];
            _name.Text = name;
            _name.TextWrapping = TextWrapping.NoWrap;
            _name.MaxLines = 1;
            _name.Measure(Size.Infinity);
            var free = size.Width - 18 - (_slot.State == SlotState.Normal ? 0 : 18);
            // A long name takes a second line where there is room for the room as well.
            if (_name.DesiredSize.Width > free && rest >= 2 * Line)
            {
                (_name.TextWrapping, _name.MaxLines) = (TextWrapping.Wrap, 2);
                rest -= 18;
            }
            var lines = (int)(rest / Line);
            if (lines <= 0)
            {
                // One line for everything: the name and where, with the short name when that needs it.
                if (_slot.Room is not { Length: > 0 } room || isNarrow) return;
                foreach (var one in new[] { name, _slot.Subject.Short })
                {
                    _name.Text = null;
                    _name.Inlines = [new Run(one), Of(new Fact("  " + room, _slot.RoomChanged ? "Mat.WarningText" : "Mat.TextMuted"))];
                    _name.Measure(Size.Infinity);
                    if (_name.DesiredSize.Width <= free) return;
                }
                _name.Inlines = [];
                _name.Text = name;
                return;
            }
            for (var at = 0; at < Math.Min(lines, _facts.Count); at++)
            {
                var line = new TextBlock { FontSize = MatTokens.Type.FsXs, Height = Line, TextTrimming = TextTrimming.CharacterEllipsis };
                foreach (var fact in at == lines - 1 ? _facts.Skip(at) : [_facts[at]])
                {
                    if (line.Inlines!.Count > 0) line.Inlines.Add(Of(new Fact(" · ")));
                    line.Inlines.Add(Of(fact));
                }
                _lines.Children.Add(line);
            }
        }

        private Run Of(Fact fact)
        {
            var run = new Run(fact.Words) { FontSize = MatTokens.Type.FsXs, FontWeight = fact.Colour is null or "Mat.TextMuted" ? FontWeight.Normal : FontWeight.SemiBold };
            run.Bind(TextElement.ForegroundProperty, this.GetResourceObservable(fact.Colour ?? "Mat.TextMuted"));
            return run;
        }
    }

    /// <summary>Puts everything at its day and its time.</summary>
    /// <param name="from">The minute of the day at the top.</param>
    private sealed class Board(double from, int days) : Panel
    {
        public const double Rail = 62;
        private const double Gap = 8;
        private readonly Dictionary<Control, (int Day, int Span, double Start, double End, int Lane, int Lanes)> _places = [];
        private readonly Border _line = new() { Height = 2, IsHitTestVisible = false };
        private readonly Ellipse _dot = new() { Width = 8, Height = 8, IsHitTestVisible = false };
        private double _scale = Natural;
        private int? _today;

        /// <summary>The height of a minute.</summary>
        public double Scale
        {
            get => _scale;
            set
            {
                if (Math.Abs(value - _scale) < 0.0001) return;
                _scale = value;
                InvalidateMeasure();
            }
        }

        /// <param name="day">The column; -1 = the times at the left.</param>
        public void Put(Control part, int day, double start, double end, int span = 1, int lane = 0, int lanes = 1)
        {
            _places[part] = (day, span, start, end, lane, lanes);
            Children.Add(part);
        }

        /// <summary>A line goes through this day, where the time is; its dot stays above everything.</summary>
        public void ShowNow(int day)
        {
            _today = day;
            _dot.ZIndex = 1;
            Children.AddRange([_line.Use(Border.BackgroundProperty, "Mat.Danger"), _dot.Use(Shape.FillProperty, "Mat.Danger")]);
        }

        private Rect Of(Control part, double width)
        {
            var (day, span, start, end, lane, lanes) = _places[part];
            var (top, height) = ((start - from) * Scale, (end - start) * Scale);
            if (day < 0) return new Rect(0, top, Rail, height);
            var column = (width - Rail) / days;
            var share = (column * span - Gap + 3) / lanes;
            return new Rect(Rail + day * column + Gap / 2 + lane * share, top, Math.Max(0, share - 3), height);
        }

        private double Tall => _places.Values.Select(place => place.End - from).DefaultIfEmpty().Max() * Scale;

        protected override Size MeasureOverride(Size available)
        {
            var width = double.IsInfinity(available.Width) ? 900 : available.Width;
            foreach (var part in _places.Keys) part.Measure(Of(part, width).Size);
            _line.Measure(available);
            _dot.Measure(available);
            return new Size(width, Tall);
        }

        protected override Size ArrangeOverride(Size final)
        {
            foreach (var part in _places.Keys) part.Arrange(Of(part, final.Width));
            if (_today is not { } day) return final;
            var now = (Minute(TimeOnly.FromDateTime(Words.Now)) - from) * Scale;
            (_line.IsVisible, _dot.IsVisible) = (now >= 0 && now <= Tall, now >= 0 && now <= Tall);
            var column = (final.Width - Rail) / days;
            _line.Arrange(new Rect(Rail + day * column, now - 1, column, 2));
            _dot.Arrange(new Rect(Rail + day * column + Gap / 2 - 4, now - 4, 8, 8));
            return final;
        }
    }
}
