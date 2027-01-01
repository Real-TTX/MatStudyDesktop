using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using MatDesktop;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Pages;

namespace MatStudyDesktop.Controls;

/// <summary>One of a few, each with its value.</summary>
internal sealed class Choice<T> : ComboBox
{
    private readonly List<T> _values;

    public Choice(string name, IEnumerable<(T Value, string Text)> entries, T chosen)
    {
        var all = entries.ToList();
        _values = [.. all.Select(entry => entry.Value)];
        (ItemsSource, HorizontalAlignment, MinWidth) = (all.Select(entry => entry.Text).ToList(), HorizontalAlignment.Stretch, 160);
        SelectedIndex = Math.Max(0, _values.FindIndex(value => EqualityComparer<T>.Default.Equals(value, chosen)));
        this.Named(name);
    }

    protected override Type StyleKeyOverride => typeof(ComboBox);
    public T Chosen => _values[Math.Max(0, SelectedIndex)];
    public void Choose(T value) => SelectedIndex = Math.Max(0, _values.FindIndex(one => EqualityComparer<T>.Default.Equals(one, value)));
}

/// <summary>The choices several forms have.</summary>
internal static class CommonChoices
{
    /// <param name="none">The words for no subject; null = one has to be chosen.</param>
    /// <param name="own">The subject of the entry: one of an earlier term stays in the list.</param>
    public static Choice<long?> Subject(IReadOnlyList<Subject> subjects, long? chosen, string? none, SubjectName? own = null)
    {
        List<(long?, string)> entries = [.. none is null ? [] : new (long?, string)[] { (null, none) }, .. subjects.Select(subject => ((long?)subject.Id, subject.Name))];
        if (own is { Id: { } id } && subjects.All(subject => subject.Id != id)) entries.Add((id, own.Name));
        return new(Words.Subject, entries, chosen);
    }

    /// <summary>The words where an entry needs no subject.</summary>
    public static string None => T("Keins", "None");

    /// <summary>With which group something is shared; only those the person may share with.</summary>
    /// <param name="chosen">A group the person may not share with any more stays in the list.</param>
    public static Choice<long?> Group(Study study, long? chosen) => new(T("Teilen mit", "Share with"),
        [(null, T("Niemandem", "Nobody")), .. (study.Me?.Groups ?? []).Where(group => group.CanShare || group.Id == chosen).Select(group => ((long?)group.Id, group.Name))], chosen);
}

/// <summary>What a person has typed: words, and numbers as "1,5" or "1.5".</summary>
internal static class Typed
{
    /// <returns>null for an empty field.</returns>
    public static string? Filled(TextBox box) => box.Text?.Trim() is { Length: > 0 } text ? text : null;

    /// <returns>null for an empty field.</returns>
    public static decimal? Number(TextBox box, string field) => Filled(box) is not { } typed ? null
        : decimal.TryParse(typed.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : throw new FormException(field, T("Bitte eine Zahl eingeben.", "Please enter a number."));

    public static int? Whole(TextBox box, string field) => Number(box, field) is not { } number ? null : number == Math.Floor(number) && number < 10000 ? (int)number : throw new FormException(field, T("Bitte eine ganze Zahl eingeben.", "Please enter a whole number."));
    public static string Text(decimal? number) => number?.ToString("0.##", Culture) ?? "";
}

/// <summary>A time of the day, typed or chosen in half hours; empty is none.</summary>
internal sealed class TimeField : AutoCompleteBox
{
    public TimeField(string name, TimeOnly? time)
    {
        (Width, HorizontalAlignment, Watermark, FilterMode, MinimumPrefixLength) = (86, HorizontalAlignment.Left, "–", AutoCompleteFilterMode.StartsWith, 0);
        ItemsSource = Enumerable.Range(0, 48).Select(half => Words.Time(new TimeOnly(half / 2, half % 2 * 30))).ToList();
        Text = time is { } at ? Words.Time(at) : "";
        LostFocus += (_, _) => { if (IsValid && Time is { } typed) Text = Words.Time(typed); };
        this.Named(name);
    }

    protected override Type StyleKeyOverride => typeof(AutoCompleteBox);
    public bool IsValid => Words.TryTime(Text, out _);
    public TimeOnly? Time => Words.TryTime(Text, out var time) ? time : null;
}

/// <summary>How something repeats: never, or every so many days, weeks (on which days), months or years, until when.</summary>
internal sealed class RuleField : StackPanel
{
    private readonly Choice<RuleUnit?> _unit;
    private readonly NumericUpDown _every = new() { Minimum = 1, Maximum = 99, Increment = 1, FormatString = "0", Width = 130, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly WrapPanel _days = new();
    private readonly Dictionary<DayOfWeek, Chip> _dayButtons = [];
    private readonly TextBlock _unitWords = Ui.Text("", wraps: false);
    private readonly Choice<bool> _month;
    private readonly MatDateField _until;
    private readonly MatFormField _everyField, _daysField, _monthField;
    private readonly StackPanel _more = new() { Spacing = 14 };
    private DateOnly _start;

    public RuleField(string? rule, DateOnly start)
    {
        (Spacing, _start) = (14, start);
        var now = Rule.Parse(rule);
        _unit = new Choice<RuleUnit?>(T("Wiederholen", "Repeat"), [(null, T("Nie", "Never")), (RuleUnit.Daily, T("Täglich", "Daily")), (RuleUnit.Weekly, T("Wöchentlich", "Weekly")), (RuleUnit.Monthly, T("Monatlich", "Monthly")), (RuleUnit.Yearly, T("Jährlich", "Yearly"))], now?.Unit);
        _every.Value = now?.Every ?? 1;
        _every.Named(T("Alle", "Every"));
        foreach (var day in Rule.Week)
        {
            var button = new Chip(Culture.DateTimeFormat.GetDayName(day), new TextBlock { Text = Culture.DateTimeFormat.GetAbbreviatedDayName(day).TrimEnd('.') }, now?.Weekdays?.Contains(day) == true) { MinWidth = 48, Margin = new Thickness(0, 0, 6, 6) };
            _dayButtons[day] = button;
            _days.Children.Add(button);
        }
        _month = new Choice<bool>(T("Am", "On"), MonthChoices(), now?.ByWeekday == true);
        _until = new MatDateField(T("Endet", "Ends"), T("Nie", "Never"));
        _until.Show(now?.Until);
        _everyField = new MatFormField { Label = T("Alle", "Every"), Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _every, _unitWords } } };
        _unitWords.VerticalAlignment = VerticalAlignment.Center;
        _daysField = new MatFormField { Label = T("An diesen Tagen", "On these days"), Content = _days };
        _monthField = new MatFormField { Label = T("Am", "On"), Content = _month };
        _more.Children.AddRange([_everyField, _daysField, _monthField, new MatFormField { Label = T("Endet", "Ends"), Content = _until }]);
        Children.AddRange([new MatFormField { Label = T("Wiederholen", "Repeat"), Content = _unit }, _more]);
        _unit.SelectionChanged += (_, _) =>
        {
            // A weekly series begins on the day it starts on.
            if (_unit.Chosen == RuleUnit.Weekly && _dayButtons.Values.All(button => button.IsChecked != true)) _dayButtons[_start.DayOfWeek].IsChecked = true;
            Show();
        };
        _every.ValueChanged += (_, _) => Show();
        Show();
    }

    /// <summary>The day it starts on is another one.</summary>
    public void Starts(DateOnly day)
    {
        if (day == _start) return;
        if (_dayButtons[_start.DayOfWeek].IsChecked == true && _dayButtons.Values.Count(button => button.IsChecked == true) == 1) (_dayButtons[_start.DayOfWeek].IsChecked, _dayButtons[day.DayOfWeek].IsChecked) = (false, true);
        _start = day;
        var chosen = _month.SelectedIndex;
        _month.ItemsSource = MonthChoices().Select(entry => entry.Text).ToList();
        _month.SelectedIndex = chosen;
    }

    public string? Text => _unit.Chosen is { } unit ? new Rule(unit, (int)(_every.Value ?? 1), [.. _dayButtons.Where(pair => pair.Value.IsChecked == true).Select(pair => pair.Key)], _until.Value, _month.Chosen).Text : null;

    private void Show()
    {
        var unit = _unit.Chosen;
        _more.IsVisible = unit is not null;
        var isOne = (_every.Value ?? 1) == 1;
        _unitWords.Text = unit switch
        {
            RuleUnit.Daily => isOne ? T("Tag", "day") : T("Tage", "days"), RuleUnit.Weekly => isOne ? T("Woche", "week") : T("Wochen", "weeks"), RuleUnit.Monthly => isOne ? T("Monat", "month") : T("Monate", "months"),
            RuleUnit.Yearly => isOne ? T("Jahr", "year") : T("Jahre", "years"), _ => null
        };
        (_daysField.IsVisible, _monthField.IsVisible) = (unit == RuleUnit.Weekly, unit == RuleUnit.Monthly);
    }

    private (bool Value, string Text)[] MonthChoices()
    {
        var week = (_start.Day - 1) / 7 + 1;
        var name = Culture.DateTimeFormat.GetDayName(_start.DayOfWeek);
        return [(false, F("{0}. des Monats", "Day {0} of the month", _start.Day)), (true, week == 5 ? F("Letzter {0}", "Last {0}", name) : F("{0}. {1}", "{2} {1}", week, name, week switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => "4th" }))];
    }
}
