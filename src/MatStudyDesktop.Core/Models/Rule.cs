using System.Globalization;

namespace MatStudyDesktop.Core.Models;

public enum RuleUnit { Daily, Weekly, Monthly, Yearly }

/// <summary>
/// How something repeats: the small part of iCalendar's RRULE the server reads (MatStudy, Domain/Calendar/Repeat.cs): every so many days, weeks, months or years, in weeks on
/// certain days, until a last day or for ever.
/// </summary>
/// <param name="ByWeekday">Monthly: the same weekday of the same week instead of the same day of the month.</param>
public sealed record Rule(RuleUnit Unit, int Every = 1, IReadOnlyList<DayOfWeek>? Weekdays = null, DateOnly? Until = null, bool ByWeekday = false)
{
    private static readonly string[] Codes = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];
    /// <summary>Monday first, as the server writes them.</summary>
    public static IReadOnlyList<DayOfWeek> Week { get; } = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    public static Rule? Parse(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        RuleUnit? unit = null;
        var rule = new Rule(RuleUnit.Daily);
        foreach (var part in text.Split(';'))
        {
            if (part.Split('=', 2) is not [var name, var value]) return null;
            switch (name)
            {
                case "FREQ": unit = Enum.TryParse<RuleUnit>(value, ignoreCase: true, out var found) ? found : null; break;
                case "INTERVAL": rule = rule with { Every = Math.Clamp(int.TryParse(value, CultureInfo.InvariantCulture, out var every) ? every : 1, 1, 99) }; break;
                case "BYDAY": rule = rule with { Weekdays = [.. value.Split(',').Select(code => Array.IndexOf(Codes, code)).Where(index => index >= 0).Select(index => (DayOfWeek)index)] }; break;
                case "X-BYWEEKDAY": rule = rule with { ByWeekday = value == "1" }; break;
                case "UNTIL":
                    if (value.Length < 8 || !DateOnly.TryParseExact(value[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var until)) return null;
                    rule = rule with { Until = until };
                    break;
                default: return null;
            }
        }
        return unit is { } known ? rule with { Unit = known } : null;
    }

    public string Text
    {
        get
        {
            List<string> parts = ["FREQ=" + Unit.ToString().ToUpperInvariant()];
            if (Every > 1) parts.Add("INTERVAL=" + Every.ToString(CultureInfo.InvariantCulture));
            if (Unit == RuleUnit.Weekly && Weekdays is { Count: > 0 }) parts.Add("BYDAY=" + string.Join(',', Week.Where(Weekdays.Contains).Select(day => Codes[(int)day])));
            if (Unit == RuleUnit.Monthly && ByWeekday) parts.Add("X-BYWEEKDAY=1");
            if (Until is { } until) parts.Add("UNTIL=" + until.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            return string.Join(';', parts);
        }
    }
}
