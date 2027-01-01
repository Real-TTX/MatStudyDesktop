using System.Globalization;
using MatDesktop;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop;

/// <summary>Days, times and the words of a school or a university, the same ones as in the browser and on the iPhone.</summary>
internal static class Words
{
    /// <summary>Of the person who is signed in; the window sets it.</summary>
    public static bool IsUniversity { get; set; }
    /// <summary>The word of a school or that of a university.</summary>
    public static string Pick(string school, string university) => IsUniversity ? university : school;
    public static string Homework => Pick(T("Hausaufgaben", "Homework"), T("Aufgaben", "Assignments"));
    public static string Exams => Pick(T("Arbeiten", "Tests"), T("Prüfungen", "Exams"));
    public static string Subjects => Pick(T("Fächer", "Subjects"), T("Module", "Modules"));
    public static string Subject => Pick(T("Fach", "Subject"), T("Modul", "Module"));
    public static string Exam => Pick(T("Arbeit", "Test"), T("Prüfung", "Exam"));
    public static string Teacher => Pick(T("Lehrkraft", "Teacher"), T("Dozent/in", "Lecturer"));
    public static string NewHomework => Pick(T("Neue Hausaufgabe", "New homework"), T("Neue Aufgabe", "New assignment"));
    public static string NewExam => Pick(T("Neue Arbeit", "New test"), T("Neue Prüfung", "New exam"));
    public static string NewSubject => Pick(T("Neues Fach", "New subject"), T("Neues Modul", "New module"));
    public static string Terms => Pick(T("Halbjahre", "Terms"), T("Semester", "Semesters"));

    /// <summary>The day of a test.</summary>
    internal static DateTime? Fixed { get; set; }
    public static DateTime Now => Fixed ?? DateTime.Now;
    public static DateOnly Today => DateOnly.FromDateTime(Now);

    public static string Time(TimeOnly time) => time.ToString("t", Culture);

    /// <summary>"Today", "Tomorrow", else "Tue, 5 January".</summary>
    public static string Day(DateOnly day) => (day.DayNumber - Today.DayNumber) switch
    {
        0 => T("Heute", "Today"),
        1 => T("Morgen", "Tomorrow"),
        -1 => T("Gestern", "Yesterday"),
        _ => ShortDay(day)
    };

    /// <summary>"Tue, 5 January", with the year when it is another one.</summary>
    public static string ShortDay(DateOnly day) => day.ToString("ddd", Culture).TrimEnd('.') + ", " + day.ToString(MonthDay + (day.Year == Today.Year ? "" : " yyyy"), Culture);

    /// <summary>"Tuesday, 5 January 2027".</summary>
    public static string LongDay(DateOnly day) => day.ToString("D", Culture);

    /// <summary>"5 Jan", for a week from … to ….</summary>
    public static string Brief(DateOnly day) => day.ToString(MatLanguage.IsGerman ? "d. MMM" : "d MMM", Culture);

    /// <summary>"11 Jan – 15 Jan", with the year when it is another one.</summary>
    public static string Days(DateOnly from, DateOnly to) => $"{Brief(from)} – {Brief(to)}" + (to.Year == Today.Year ? "" : " " + to.Year.ToString(Culture));

    private static string MonthDay => MatLanguage.IsGerman ? "d. MMMM" : "d MMMM";

    public static string Month(DateOnly day) => day.ToString("MMMM yyyy", Culture);

    /// <summary>A timetable begins on Monday everywhere, whatever a calendar does.</summary>
    public static DateOnly Monday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
    public static DateOnly WeekStart(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek - (int)Culture.DateTimeFormat.FirstDayOfWeek + 7) % 7));

    /// <summary>"Today, 10:30".</summary>
    public static string When(DateTimeOffset value) => Day(DateOnly.FromDateTime(value.LocalDateTime)) + ", " + value.LocalDateTime.ToString("t", Culture);

    /// <summary>What an event takes of a day: "17:00 – 18:30", "all day", "from 10:00", "until 12:00".</summary>
    public static string TimeOf(Occurrence item, DateOnly day)
    {
        if (item.StartTime is not { } start) return T("ganztägig", "all day");
        var isLast = item.End == day;
        if (item.Start == day) return item.End == day && item.EndTime is { } end ? end == start ? Time(start) : $"{Time(start)} – {Time(end)}" : item.End > day ? F("ab {0}", "from {0}", Time(start)) : Time(start);
        return isLast && item.EndTime is { } till ? F("bis {0}", "until {0}", Time(till)) : T("ganztägig", "all day");
    }

    public static string Of(Role role) => role switch { Role.Admin => T("Verwalter", "Administrator"), Role.Member => T("Mitglied", "Member"), _ => T("Leser", "Reader") };
    public static string Of(LessonKind kind) => kind switch
    {
        LessonKind.Lecture => T("Vorlesung", "Lecture"), LessonKind.Exercise => T("Übung", "Exercise"), LessonKind.Seminar => T("Seminar", "Seminar"), LessonKind.Lab => T("Praktikum", "Lab"), LessonKind.Other => T("Sonstiges", "Other"),
        _ => T("Unterricht", "Lesson")
    };
    public static string Of(ExamKind kind) => kind switch
    {
        ExamKind.Written => Pick(T("Klassenarbeit", "Class test"), T("Klausur", "Written exam")), ExamKind.Short => Pick(T("Test", "Short test"), T("Testat", "Short test")), ExamKind.Oral => T("Mündliche Prüfung", "Oral exam"),
        ExamKind.Presentation => T("Referat", "Presentation"), ExamKind.Paper => Pick(T("Facharbeit", "Paper"), T("Hausarbeit", "Term paper")), _ => T("Sonstiges", "Other")
    };
    /// <summary>"in 3 days", "today", "tomorrow", for what comes.</summary>
    public static string Until(DateOnly day) => (day.DayNumber - Today.DayNumber) switch { 0 => T("heute", "today"), 1 => T("morgen", "tomorrow"), > 1 and var days => F("in {0} Tagen", "in {0} days", days), _ => Day(day) };
    /// <summary>1 = "A".</summary>
    public static string Letter(int week) => ((char)('A' + week - 1)).ToString();
    public static string Times(TimeOnly start, TimeOnly? end) => end is { } till ? $"{Time(start)} – {Time(till)}" : Time(start);

    public static string Reminder(int? minutes) => minutes switch
    {
        null => T("Keine", "None"),
        0 => T("Zum Beginn", "At the start"),
        60 => T("1 Stunde vorher", "1 hour before"),
        1440 => T("1 Tag vorher", "1 day before"),
        10080 => T("1 Woche vorher", "1 week before"),
        { } n when n % 1440 == 0 => F("{0} Tage vorher", "{0} days before", n / 1440),
        { } n when n % 60 == 0 => F("{0} Stunden vorher", "{0} hours before", n / 60),
        { } n => F("{0} Minuten vorher", "{0} minutes before", n)
    };

    public static string Names(IEnumerable<string> names)
    {
        var all = names.ToList();
        return all.Count < 2 ? string.Concat(all) : string.Join(", ", all.SkipLast(1)) + T(" und ", " and ") + all[^1];
    }

    /// <summary>"17:00", "17.30", "1730" or "17"; null for none, false for something else.</summary>
    public static bool TryTime(string? text, out TimeOnly? time)
    {
        time = null;
        var typed = (text ?? "").Trim().Replace('.', ':');
        if (typed.Length == 0) return true;
        if (TimeOnly.TryParse(typed, Culture, DateTimeStyles.AllowWhiteSpaces, out var found) && typed.Contains(':')) return (time = found) is not null;
        if (!typed.All(char.IsAsciiDigit) || typed.Length > 4) return false;
        var (hours, minutes) = typed.Length <= 2 ? (int.Parse(typed, CultureInfo.InvariantCulture), 0) : (int.Parse(typed[..^2], CultureInfo.InvariantCulture), int.Parse(typed[^2..], CultureInfo.InvariantCulture));
        if (hours > 23 || minutes > 59) return false;
        time = new TimeOnly(hours, minutes);
        return true;
    }
}
