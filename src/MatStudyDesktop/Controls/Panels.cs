using Avalonia;
using Avalonia.Controls;

namespace MatStudyDesktop.Controls;

/// <summary>Cards of one width beside each other, as many as fit; a row is as high as its highest card.</summary>
/// <param name="allowed">Only so many columns, the most first: a week is not broken before its last day.</param>
internal sealed class CardGrid(double smallest, double gap = 14, int most = 12, int[]? allowed = null) : Panel
{
    private int Columns(double width)
    {
        if (double.IsInfinity(width)) return Math.Max(1, Math.Min(most, Children.Count));
        var fit = Math.Clamp((int)((width + gap) / (smallest + gap)), 1, most);
        return allowed is null ? fit : allowed.FirstOrDefault(columns => columns <= fit, allowed[^1]);
    }

    protected override Size MeasureOverride(Size available)
    {
        var columns = Columns(available.Width);
        var side = double.IsInfinity(available.Width) ? smallest : (available.Width - gap * (columns - 1)) / columns;
        var rows = new List<double>();
        for (var at = 0; at < Children.Count; at++)
        {
            Children[at].Measure(new Size(side, double.PositiveInfinity));
            if (at % columns == 0) rows.Add(0);
            rows[^1] = Math.Max(rows[^1], Children[at].DesiredSize.Height);
        }
        return new Size(side * columns + gap * (columns - 1), rows.Sum() + gap * Math.Max(0, rows.Count - 1));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var columns = Columns(final.Width);
        var side = (final.Width - gap * (columns - 1)) / columns;
        var top = 0d;
        for (var row = 0; row * columns < Children.Count; row++)
        {
            var cards = Children.Skip(row * columns).Take(columns).ToList();
            var height = cards.Max(card => card.DesiredSize.Height);
            for (var at = 0; at < cards.Count; at++) cards[at].Arrange(new Rect(at * (side + gap), top, side, height));
            top += height + gap;
        }
        return final;
    }
}

/// <summary>Two columns, and in a narrow window one below the other.</summary>
internal sealed class SideBySide(Control left, Control right, double smallest = 720, double share = 0.5, double gap = 20) : Panel
{
    private bool _isIn;

    protected override Size MeasureOverride(Size available)
    {
        if (!_isIn) { Children.AddRange([left, right]); _isIn = true; }
        var isWide = available.Width >= smallest;
        var (one, two) = Widths(available.Width, isWide);
        left.Measure(new Size(one, double.PositiveInfinity));
        right.Measure(new Size(two, double.PositiveInfinity));
        return new Size(available.Width, isWide ? Math.Max(left.DesiredSize.Height, right.DesiredSize.Height) : left.DesiredSize.Height + gap + right.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var isWide = final.Width >= smallest;
        var (one, two) = Widths(final.Width, isWide);
        left.Arrange(new Rect(0, 0, one, left.DesiredSize.Height));
        right.Arrange(isWide ? new Rect(one + gap, 0, two, right.DesiredSize.Height) : new Rect(0, left.DesiredSize.Height + gap, two, right.DesiredSize.Height));
        return final;
    }

    private (double, double) Widths(double width, bool isWide) => isWide ? ((width - gap) * share, (width - gap) * (1 - share)) : (width, width);
}

/// <summary>Lines below each other, as many as fit; the last one says how many more there are.</summary>
internal sealed class FittingLines : Panel
{
    private const double Gap = 2;
    private readonly IReadOnlyList<Control> _lines;
    private readonly TextBlock _rest;
    private int _shown;

    public FittingLines(IReadOnlyList<Control> lines)
    {
        (_lines, _rest) = (lines, Ui.Text("", "MatText.Faint", wraps: false));
        _rest.Margin = new Thickness(5, 0);
        Children.AddRange(lines);
        Children.Add(_rest);
        ClipToBounds = true;
    }

    protected override Size MeasureOverride(Size available)
    {
        var room = new Size(available.Width, double.PositiveInfinity);
        foreach (var line in _lines) line.Measure(room);
        _shown = Fits(available.Height);
        _rest.Text = "+" + (_lines.Count - _shown);
        _rest.Measure(room);
        return new Size(0, Math.Min(available.Height, _lines.Sum(line => line.DesiredSize.Height + Gap)));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var top = 0d;
        for (var at = 0; at < _lines.Count; at++)
        {
            var isShown = at < _shown;
            _lines[at].Arrange(isShown ? new Rect(0, top, final.Width, _lines[at].DesiredSize.Height) : new Rect(0, -1000, 1, 1));
            if (isShown) top += _lines[at].DesiredSize.Height + Gap;
        }
        _rest.Arrange(_shown < _lines.Count ? new Rect(0, top, final.Width, _rest.DesiredSize.Height) : new Rect(0, -1000, 1, 1));
        return final;
    }

    private int Fits(double height)
    {
        var used = 0d;
        for (var at = 0; at < _lines.Count; at++)
        {
            used += _lines[at].DesiredSize.Height + Gap;
            // The line with the rest needs room of its own.
            if (used + (at < _lines.Count - 1 ? 16 : 0) > height + Gap) return at;
        }
        return _lines.Count;
    }
}
