using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Core.Business;

/// <summary>A term as it usually is, which a form begins with. The server proposes the same (TermDefaults there), but has no call for it.</summary>
/// <param name="Half">School: 1 or 2. University: 1 = winter, 2 = summer.</param>
/// <param name="Year">The year the school year or the winter semester begins in; of a summer semester its own.</param>
public sealed record UsualTerm(StudyKind Kind, int Half, int Year, DateOnly Start, DateOnly End, DateOnly? LecturesFrom = null, DateOnly? LecturesTo = null)
{
    /// <summary>"1. Halbjahr 2026/27", "Sommersemester 2027".</summary>
    public string Name => (Kind, Half) switch
    {
        (StudyKind.University, 1) => $"{T("Wintersemester", "Winter semester")} {Year}/{(Year + 1) % 100:00}",
        (StudyKind.University, _) => $"{T("Sommersemester", "Summer semester")} {Year}",
        (_, 1) => $"{T("1. Halbjahr", "1st term")} {Year}/{(Year + 1) % 100:00}",
        _ => $"{T("2. Halbjahr", "2nd term")} {Year}/{(Year + 1) % 100:00}"
    };

    /// <summary>The term a day usually lies in.</summary>
    public static UsualTerm Of(StudyKind kind, DateOnly day)
    {
        var year = day.Month >= (kind == StudyKind.University ? 10 : 8) ? day.Year : day.Year - 1;
        if (kind != StudyKind.University) return day.Month is >= 2 and <= 7 ? new(kind, 2, year, new(day.Year, 2, 1), new(day.Year, 7, 31)) : new(kind, 1, year, new(year, 8, 1), new(year + 1, 1, 31));
        if (day.Month is >= 4 and <= 9) return new(kind, 2, day.Year, new(day.Year, 4, 1), new(day.Year, 9, 30), Nth(day.Year, 4, DayOfWeek.Monday, 2), Nth(day.Year, 7, DayOfWeek.Friday, 3));
        return new(kind, 1, year, new(year, 10, 1), new(year + 1, 3, 31), Nth(year, 10, DayOfWeek.Monday, 2), Nth(year + 1, 2, DayOfWeek.Friday, 2));
    }

    /// <summary>The one that follows the last, unless it would be over too.</summary>
    /// <param name="last">The end of the last one.</param>
    public static UsualTerm Next(StudyKind kind, DateOnly last, DateOnly today)
    {
        var next = Of(kind, last.AddDays(1));
        // Many end earlier than usual: when more than half of the next one is over by then, that is the one that has ended.
        if (next.End.DayNumber - last.DayNumber < last.DayNumber - next.Start.DayNumber) next = Of(kind, next.End.AddDays(1));
        if (next.Start <= last) next = next with { Start = last.AddDays(1) };
        // The server refuses lectures outside the term.
        if (next.LecturesFrom < next.Start) next = next with { LecturesFrom = next.Start };
        return next.End < today ? Of(kind, today) : next;
    }

    /// <summary>The second Monday of October.</summary>
    private static DateOnly Nth(int year, int month, DayOfWeek weekday, int n)
    {
        var first = new DateOnly(year, month, 1);
        return first.AddDays(((int)weekday - (int)first.DayOfWeek + 7) % 7 + 7 * (n - 1));
    }
}
