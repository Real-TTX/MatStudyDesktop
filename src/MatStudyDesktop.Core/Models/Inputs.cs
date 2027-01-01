namespace MatStudyDesktop.Core.Models;

// What the person has typed into a form. A PUT of the server replaces the whole record: every field goes out, an empty one as null.

/// <param name="ThisWeek">null leaves the letters of the weeks as they are.</param>
/// <param name="CopyFrom">A new term takes the subjects and the timetable of this one.</param>
public sealed record TermInput(string Name, DateOnly Start, DateOnly End, DateOnly? LecturesFrom, DateOnly? LecturesTo, string Scale, decimal Tendency, int Weeks, bool SkipFree, int? ThisWeek, long? CopyFrom = null);

public sealed record SubjectInput(long? Term, string Name, string? Short, string Color, string? Teacher, string? Room, string? Notes, long? Group, decimal Factor, bool Counts, string? Target, decimal? Credits, int? MaxAttempts);
public sealed record FreeInput(string Name, DateOnly Start, DateOnly? End);

/// <param name="NewSubject">The name of a subject that is made with the lesson, instead of <paramref name="Subject"/>.</param>
/// <param name="FromPeriod">With <paramref name="ToPeriod"/> instead of <paramref name="Start"/> and <paramref name="End"/>.</param>
/// <param name="FromDay">Only for a change: from this day on; null = always.</param>
public sealed record LessonInput(long? Subject, string? NewSubject, int Weekday, int? FromPeriod, int? ToPeriod, TimeOnly? Start, TimeOnly? End, IReadOnlyList<int> Weeks, string? Room, string? Teacher, LessonKind Kind,
    DateOnly? ValidFrom, DateOnly? ValidTo, DateOnly? FromDay = null);

/// <summary>What is different with a lesson on one day.</summary>
public sealed record ChangeInput(ChangeKind Kind, DateOnly? NewDate, TimeOnly? Start, TimeOnly? End, long? Subject, string? Room, string? Teacher, string? Note);
public sealed record ExtraInput(DateOnly Date, TimeOnly? Start, TimeOnly? End, long? Subject, LessonKind LessonKind, string? Room, string? Teacher, string? Note);

/// <param name="NextLesson">Due with the next lesson of the subject instead of <paramref name="Due"/>.</param>
/// <param name="Given">null: today, or as it is.</param>
/// <param name="ClientKey">Of a new one: sent twice, it is there once.</param>
public sealed record HomeworkInput(string Text, long? Subject, bool NextLesson, DateOnly? Due, TimeOnly? DueTime, string? Notes, long? Group, DateOnly? Given = null, Guid? ClientKey = null);
public sealed record DayEntry(long Subject, string Text, long? Group);

public sealed record ExamInput(string? Title, long? Subject, ExamKind Kind, DateOnly Date, TimeOnly? Start, TimeOnly? End, string? Room, IReadOnlyList<string> Topics, string? Notes, DateOnly? RegisterBy, DateOnly? WithdrawBy,
    int? ReminderDays, long? Group);

public sealed record GradeInput(long Subject, long? Category, string Value, decimal Weight, bool Counts, bool IsAttempt, string? Title, DateOnly Date, long? Exam, string? Notes);
/// <param name="Id">null for a new one.</param>
public sealed record CategoryInput(long? Id, string Name, decimal Weight);
public sealed record DegreeInput(int? Goal, string? Target, int Decimals, bool Rounds);

public sealed record DeckInput(string Name, long? Subject, long? Exam, long? Group);

/// <param name="Reminder">In minutes before; null = none.</param>
public sealed record EventInput(string Title, DateOnly Start, TimeOnly? StartTime, DateOnly? End, TimeOnly? EndTime, string? Location, string? Notes, string? Rule, long? Subject, long? Group, int? Reminder);

/// <summary>A picture the person has chosen.</summary>
public sealed record Picture(string Name, byte[] Data);
