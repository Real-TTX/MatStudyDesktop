using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Core.Business;

/// <summary>What is to be said next to the clock.</summary>
public sealed record Note(string Title, string Text, NotePlace Place);
public enum NotePlace { Today, Calendar, Homework }

/// <summary>
/// Reminds of events and of homework with a time, and says once an evening what is open for tomorrow. The rules are those of the server (NotificationService); only what is new in a group the
/// server alone can say. Never a grade.
/// </summary>
public sealed class Reminders(MatStudyApp app)
{
    /// <summary>When an all-day event begins for its reminder.</summary>
    private static readonly TimeOnly Morning = new(9, 0);
    private static readonly TimeSpan BeforeDue = TimeSpan.FromHours(2);
    /// <summary>What is older than this is not said any more: the computer was off or asleep.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromMinutes(30), EveningLate = TimeSpan.FromHours(2);
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);
    /// <summary>So many days before a last day the evening names it.</summary>
    private static readonly int[] DeadlineDays = [0, 1, 3, 7];
    private const int ExamDays = 60, MostNames = 4;
    private readonly HashSet<string> _told = [];
    private List<(string Key, DateTime At, Note Note)> _due = [];
    private DateTimeOffset _loaded;

    /// <summary>Something has changed: look again next time.</summary>
    public void Forget() => _loaded = default;

    /// <summary>Asked every few seconds; the server is asked every ten minutes, and once for the evening.</summary>
    /// <returns>What is to be said now, once.</returns>
    public async Task<IReadOnlyList<Note>> LookAsync(CancellationToken cancellationToken)
    {
        var settings = app.Settings.Read();
        if (!app.IsConnected || app.Study.Me is not { Kind: not null } me) return [];
        List<Note> notes = [];
        var (now, clock) = (app.Time.GetUtcNow(), app.Time.GetLocalNow().DateTime);
        var today = DateOnly.FromDateTime(clock);
        if (settings.TellsReminders && now - _loaded > Fresh)
        {
            _loaded = now;
            _due = await LoadAsync(today, cancellationToken);
        }
        if (settings.TellsEvening && settings.LastEvening != today && me.Notifications.Evening is { } evening && clock.TimeOfDay - evening.ToTimeSpan() is { } since && since >= TimeSpan.Zero && since <= EveningLate)
        {
            try
            {
                if (await EveningAsync(today, me.Notifications.Cards, cancellationToken) is { } note) notes.Add(note);
                app.Settings.Update(item => item with { LastEvening = today });
            }
            // Asked again next time; the reminders that are known come all the same.
            catch (HttpRequestException) { }
        }
        if (settings.TellsReminders) notes.AddRange(_due.Where(item => item.At <= clock && clock - item.At < Late && _told.Add(item.Key)).Select(item => item.Note));
        return notes;
    }

    private async Task<List<(string, DateTime, Note)>> LoadAsync(DateOnly today, CancellationToken cancellationToken)
    {
        List<(string, DateTime, Note)> due = [];
        // The longest reminder is a week.
        if (app.Study.Has("calendar"))
            foreach (var time in await app.Study.AskAsync(app.Study.Events(today, today.AddDays(8)), cancellationToken))
            {
                if (time.Reminder is not { } minutes) continue;
                due.Add(($"e{time.EventId}@{time.Date:yyyyMMdd}@{time.Start:yyyyMMdd}{time.StartTime:HHmm}", time.Start.ToDateTime(time.StartTime ?? Morning).AddMinutes(-minutes),
                    new Note(time.Title, When(time.Start, time.StartTime, today) + (time.Location is { Length: > 0 } place ? " · " + place : ""), NotePlace.Calendar)));
            }
        if (app.Study.Has("homework"))
            foreach (var item in await app.Study.AskAsync(app.Study.Homework(today, today.AddDays(1)), cancellationToken))
                // Whoever sees it through a group has the evening.
                if (item is { Done: false, Due: { } day, DueTime: { } at, Shared: null or { IsMe: true } })
                    due.Add(($"h{item.Id}@{day:yyyyMMdd}{at:HHmm}", day.ToDateTime(at) - BeforeDue, new Note(Short(item.Text), F("Fällig: {0}", "Due: {0}", When(day, at, today)) + (item.Subject is { } subject ? " · " + subject.Name : ""), NotePlace.Homework)));
        return due;
    }

    /// <summary>One line for each: tomorrow, each day of an exam, each last day, the cards. Null when there is nothing.</summary>
    private async Task<Note?> EveningAsync(DateOnly today, bool withCards, CancellationToken cancellationToken)
    {
        var (study, tomorrow) = (app.Study, today.AddDays(1));
        var homework = study.Has("homework") ? (await study.AskAsync(study.Homework(tomorrow, tomorrow), cancellationToken)).Where(item => !item.Done).ToList() : [];
        var exams = study.Has("exams") ? await study.AskAsync(study.Exams(tomorrow, today.AddDays(ExamDays)), cancellationToken) : [];
        var home = await study.AskAsync(study.Home(), cancellationToken);

        List<string> names = [.. exams.Where(exam => exam.Date == tomorrow).Select(exam => exam.Title), .. homework.Select(item => item.Subject is { } subject ? $"{subject.Name}: {item.Text}" : item.Text)];
        List<string> lines = names.Count > 0 ? [Names(names)] : [];
        lines.AddRange(exams.Where(exam => exam.Date > tomorrow && exam.ReminderDays is { } days && exam.Date == today.AddDays(days)).GroupBy(exam => exam.Date).OrderBy(day => day.Key)
            .Select(day => F("In {0} Tagen: {1}", "In {0} days: {1}", day.Key.DayNumber - today.DayNumber, Names([.. day.Select(exam => exam.Title)]))));
        lines.AddRange(home.Deadlines.Where(item => DeadlineDays.Contains(item.Date.DayNumber - today.DayNumber)).OrderBy(item => item.Date).Take(MostNames)
            .Select(item => $"{Short(item.Kind == DeadlineKind.Register ? F("Anmelden: {0}", "Register: {0}", item.Title) : F("Abmelden: {0}", "Withdraw: {0}", item.Title))} ({DayWord(item.Date, today)})"));
        if (withCards && home.CardsDue > 0) lines.Add(home.CardsDue == 1 ? T("1 Karte ist fällig", "1 card is due") : F("{0} Karten sind fällig", "{0} cards are due", home.CardsDue));
        return lines.Count == 0 ? null : new Note(names.Count > 0 ? T("Für morgen", "For tomorrow") : T("Demnächst", "Coming up"), string.Join('\n', lines), NotePlace.Today);
    }

    private static string Names(IReadOnlyList<string> names) => string.Join(", ", names.Take(MostNames).Select(Short)) + (names.Count > MostNames ? ", …" : "");
    private static string Short(string text) => text.ReplaceLineEndings(" ") is { Length: > 80 } line ? line[..79].TrimEnd() + "…" : text.ReplaceLineEndings(" ");
    private static string When(DateOnly day, TimeOnly? time, DateOnly today) => time is { } at ? $"{DayWord(day, today)}, {at.ToString("t", CoreLanguage.Culture)}" : DayWord(day, today);

    private static string F(string german, string english, params object[] values) => string.Format(CoreLanguage.Culture, T(german, english), values);

    private static string DayWord(DateOnly day, DateOnly today) => (day.DayNumber - today.DayNumber) switch
    {
        0 => T("Heute", "Today"),
        1 => T("Morgen", "Tomorrow"),
        _ => day.ToString("D", CoreLanguage.Culture)
    };
}
