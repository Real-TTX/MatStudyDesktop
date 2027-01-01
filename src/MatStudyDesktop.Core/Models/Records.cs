using System.Text.Json.Serialization;

namespace MatStudyDesktop.Core.Models;

// What MatStudy answers (docs/APP-API.md there, AppRecords.cs). The names are those of the JSON. A word of a newer server is no error: StudyClient.WordConverter says which value it becomes.

public sealed record Person(long Id, string Name, string Email, string Language, string TimeZone);

/// <summary>School or university: it changes the words, the grades and what is proposed.</summary>
public enum StudyKind { School, University }

public sealed record ScaleName(string Scale, string Name);
public sealed record CardSettings(int PerDay, decimal Retention);

/// <param name="Evening">When the summary of the evening comes; null = never.</param>
public sealed record Notifications(TimeOnly? Evening, bool Reminders, bool Groups, bool Cards);

/// <param name="Kind">null: the person has not started yet.</param>
/// <param name="Term">The term the person looks at; <paramref name="Running"/> is the one today lies in.</param>
/// <param name="Features">What this server can do; what is missing is not shown.</param>
public sealed record Me(Person Person, StudyKind? Kind, IReadOnlyList<Term> Terms, long? Term, long? Running, IReadOnlyList<Group> Groups, IReadOnlyList<ScaleName> Scales, IReadOnlyList<string> Colors,
    CardSettings Cards, Notifications Notifications, IReadOnlyList<string> Features);

// terms, subjects, days off

/// <param name="Weeks">After so many weeks the timetable begins again; 1 = every week is the same.</param>
/// <param name="ThisWeek">The letter (1 = A) of the week that begins on <paramref name="WeekMonday"/>.</param>
public sealed record Term(long Id, string Name, DateOnly Start, DateOnly End, DateOnly? LecturesFrom, DateOnly? LecturesTo, string Scale, decimal Tendency, int Weeks, bool SkipFree, int? ThisWeek, DateOnly? WeekMonday, bool Running);

/// <summary>A term that is proposed.</summary>
public sealed record TermHint(string Name, DateOnly Start, DateOnly End);

public sealed record GradeCategory(long Id, string Name, decimal Weight);

/// <param name="Group">What a form proposes for homework and exams of the subject; the server never applies it.</param>
public sealed record Subject(long Id, long Term, string Name, string Short, string Color, string? Teacher, string? Room, string? Notes, long? Group, decimal Factor, bool Counts, string? Target, decimal? Credits,
    int? MaxAttempts, IReadOnlyList<GradeCategory> Categories);

/// <summary>The subject in the other records.</summary>
/// <param name="Id">null = the subject of the author, and the person has none of that name.</param>
public sealed record SubjectName(long? Id, string Name, string Short, string Color);

public sealed record FreeDays(long Id, string Name, DateOnly Start, DateOnly End);

// the timetable

public sealed record Period(int Number, TimeOnly Start, TimeOnly End);

public enum LessonKind { Lesson, Lecture, Exercise, Seminar, Lab, Other }

/// <param name="Weekday">1 = Monday.</param>
/// <param name="Weeks">The letters (1 = A) it takes place in; empty = every week.</param>
/// <param name="Room">With <paramref name="Teacher"/> only when it differs from that of the subject.</param>
public sealed record Lesson(long Id, long Subject, int Weekday, TimeOnly Start, TimeOnly End, IReadOnlyList<int> Weeks, string? Room, string? Teacher, LessonKind Kind, DateOnly? From, DateOnly? To);

public enum SlotState { Normal, Changed, Cancelled, MovedAway, MovedHere, Extra }

/// <summary>One lesson on one day.</summary>
/// <param name="PlannedDate">With <paramref name="Lesson"/> it names this one time; an extra lesson has only its <paramref name="Change"/>.</param>
/// <param name="OtherDate">Moved: where it went, or where it comes from.</param>
public sealed record Slot(long? Lesson, long? Change, SubjectName Subject, DateOnly Date, DateOnly PlannedDate, TimeOnly Start, TimeOnly End, string? Room, string? Teacher, LessonKind Kind, SlotState State, string? Note,
    DateOnly? OtherDate, bool RoomChanged, bool TeacherChanged)
{
    [JsonIgnore] public bool TakesPlace => State is not (SlotState.Cancelled or SlotState.MovedAway);
}

/// <param name="Free">Why there is no school.</param>
/// <param name="Week">The letter of the week; null without alternating weeks.</param>
public sealed record PlanDay(DateOnly Date, string? Free, string? Week, IReadOnlyList<Slot> Lessons);

public enum ChangeKind { Cancelled, Changed, Moved, Extra }

/// <summary>What is different on one day; everything else is null.</summary>
public sealed record LessonChange(long Id, long? Lesson, ChangeKind Kind, DateOnly Date, DateOnly? NewDate, TimeOnly? Start, TimeOnly? End, long? Subject, string? Room, string? Teacher, string? Note, LessonKind? LessonKind);

/// <param name="HomeworkDue">So much open homework is due with a lesson that does not take place: ask, then move it.</param>
public sealed record ChangeResult(LessonChange Change, int HomeworkDue);

// homework and exams

public sealed record SharedBy(long Group, string GroupName, string Name, bool IsMe, bool CanUnshare);
public sealed record Photo(long Id, string ContentType, int Width, int Height, long Size);

public sealed record Homework(long Id, SubjectName? Subject, string Text, string? Notes, DateOnly Given, DateOnly? Due, TimeOnly? DueTime, bool ForLesson, bool Done, DateTimeOffset? DoneAt, IReadOnlyList<Photo> Photos,
    SharedBy? Shared, bool CanEdit);

public sealed record Topic(long Id, string Text, bool Done);
public enum ExamKind { Written, Short, Oral, Presentation, Paper, Other }

/// <param name="ReminderDays">null = never.</param>
public sealed record Exam(long Id, SubjectName? Subject, string Title, ExamKind Kind, DateOnly Date, TimeOnly? Start, TimeOnly? End, string? Room, string? Notes, IReadOnlyList<Topic> Topics, DateOnly? RegisterBy,
    DateOnly? WithdrawBy, bool Registered, int? ReminderDays, SharedBy? Shared, bool CanEdit);

public enum DeadlineKind { Register, Withdraw }
public sealed record Deadline(long Exam, string Title, DeadlineKind Kind, DateOnly Date, SubjectName? Subject);

// grades

/// <param name="Value">As it was typed: "2+", "11", "1,7", "passed"; <paramref name="Number"/> is what it counts.</param>
public sealed record Grade(long Id, long Subject, long? Category, string Value, decimal? Number, decimal Weight, bool Counts, bool IsAttempt, string? Title, DateOnly Date, long? Exam, string? Notes);

public enum ModuleState { Open, Passed, Failed }

/// <param name="Average">As the scale shows it, never rounded up.</param>
/// <param name="State">Only at a university.</param>
public sealed record SubjectAverage(SubjectName Subject, string? Average, string? Final, int Count, string? Target, bool? Reached, ModuleState? State, int? Attempts, int? MaxAttempts);

public sealed record TermGrades(long Term, string Scale, string? Average, IReadOnlyList<SubjectAverage> Subjects);

/// <param name="Id">null = the grades without a category.</param>
public sealed record CategoryAverage(long? Id, string? Name, decimal Weight, string? Average);

public sealed record SubjectGrades(SubjectAverage Summary, IReadOnlyList<CategoryAverage> Categories, IReadOnlyList<Grade> Grades);

public enum NeedKind { Need, AlreadySafe, OutOfReach }

/// <param name="Average">The result with <paramref name="Value"/>.</param>
public sealed record Need(NeedKind Kind, string? Value, string Average);

/// <summary>The degree of a student.</summary>
public sealed record Degree(string Scale, decimal Earned, decimal Running, int? Goal, string? Average, string? Target, Need? Need, int Decimals, bool Rounds);

// cards

/// <param name="Due">Today; with <paramref name="New"/> 0 while the person does not learn it.</param>
public sealed record Deck(long Id, string Name, SubjectName? Subject, long? Exam, DateOnly? ExamDate, int Cards, int Due, int New, bool Learning, SharedBy? Shared, bool CanEdit);

public sealed record Card(long Id, long Deck, string Front, string Back);

/// <param name="BadLines">The numbers of the lines, from 1, that are no card.</param>
public sealed record Pasted(int Added, IReadOnlyList<int> BadLines);

public sealed record LearnCounts(int New, int Learning, int Due);
public enum QueueKind { New, Learning, Due }

/// <summary>A card with everything needed to go on without asking.</summary>
/// <param name="State">0 = new, 1 = learning, 2 = review, 3 = relearning.</param>
/// <param name="DueAt">Only while learning: the moment it comes again.</param>
/// <param name="Exam">The day of the exam of its deck.</param>
public sealed record QueueCard(long Card, long Deck, string Front, string Back, QueueKind Kind, int State, int Step, double? Stability, double? Difficulty, DateOnly? Due, DateTimeOffset? DueAt, DateTimeOffset? LastReview,
    DateOnly? LastGood, DateOnly? Exam, int Reps, int Lapses);

public sealed record LearnQueue(LearnCounts Counts, IReadOnlyList<QueueCard> Cards);

public sealed record CardState(long Card, int State, int Step, double Stability, double Difficulty, DateOnly Due, DateTimeOffset? DueAt, DateTimeOffset LastReview, DateOnly? LastGood, int Reps, int Lapses);

/// <param name="Rating">1 = again, 2 = hard, 3 = good, 4 = easy.</param>
/// <param name="Key">Sent twice, it counts once.</param>
public sealed record CardAnswer(long Card, int Rating, DateTimeOffset At, Guid Key);

public sealed record Answered(IReadOnlyList<CardState> States, LearnCounts Counts);

/// <param name="State">null = the card is new again.</param>
public sealed record Undone(long Card, CardState? State);

// groups

/// <summary>Reader only reads, Member shares, Admin runs the group.</summary>
public enum Role { Reader, Member, Admin }

public sealed record Group(long Id, string Name, string Color, Role Role, int Members, bool ShowsTimetable)
{
    [JsonIgnore] public bool CanShare => Role != Role.Reader;
    [JsonIgnore] public bool IsAdmin => Role == Role.Admin;
}

public sealed record Member(long Id, string Name, string Initials, Role Role, bool IsMe, bool ShowsTimetable);
public sealed record GroupDetail(Group Group, IReadOnlyList<Member> Members);
public sealed record Invitation(long Id, string Url, Role Role, int Uses, int MaxUses, DateTimeOffset Expires);

/// <summary>What an invitation is for, before somebody accepts it.</summary>
public sealed record InvitationLook(long Group, string GroupName, string? InvitedBy, bool AlreadyMember);

// the calendar and the day

/// <summary>One time an event takes place.</summary>
/// <param name="Date">The day the series names: with the event it names this one time.</param>
/// <param name="Reminder">In minutes before.</param>
public sealed record Occurrence(long EventId, DateOnly Date, string Title, DateOnly Start, TimeOnly? StartTime, DateOnly End, TimeOnly? EndTime, string? Location, bool Repeats, SubjectName? Subject, SharedBy? Shared, int? Reminder)
{
    public bool IsOn(DateOnly day) => Start <= day && End >= day;
}

public sealed record EventDetail(long Id, string Title, DateOnly Start, TimeOnly? StartTime, DateOnly End, TimeOnly? EndTime, string? Location, string? Notes, string? Rule, string? RuleText, int? Reminder, SubjectName? Subject,
    SharedBy? Shared, bool CanEdit);

/// <summary>Which times of a series a change is for.</summary>
public enum SeriesScope { One, Following, All }

public enum EntryKind { Event, Exam, Homework, Deadline, Free }

/// <param name="Id">Of the event, the exam (also of a deadline), the homework or the days off.</param>
public sealed record CalendarEntry(EntryKind Kind, long Id, DateOnly Date, DateOnly End, TimeOnly? Time, string Title, string? Color)
{
    public bool IsOn(DateOnly day) => Date <= day && End >= day;
}

/// <summary>The start page.</summary>
/// <param name="Day">Today until the last lesson is over, then the next day with lessons; null = none in the next weeks.</param>
/// <param name="ForDay">The open homework due up to and including that day.</param>
/// <param name="Free">The name of the days off today lies in.</param>
/// <param name="AskDaysOff">The term has no days off yet.</param>
/// <param name="NextTerm">The term ends soon: the next one can be made.</param>
public sealed record Home(DateOnly Today, PlanDay? Day, bool IsToday, Slot? Now, Slot? Next, IReadOnlyList<Homework> ForDay, IReadOnlyList<Homework> Soon, IReadOnlyList<Exam> Exams, IReadOnlyList<Deadline> Deadlines,
    int CardsDue, IReadOnlyList<Occurrence> Events, string? Free, bool HasLessons, bool AskDaysOff, TermHint? NextTerm);
