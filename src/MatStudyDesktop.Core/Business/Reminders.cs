using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Core.Business;

/// <summary>What is to be said next to the clock.</summary>
public sealed record Note(string Title, string Text, NotePlace Place);
public enum NotePlace { Today, Calendar, Homework }

/// <summary>
/// Reminds of events and of homework with a time, and says once an evening what is open for tomorrow. The rules are those of the server (NotificationService) with one difference: the server
/// always runs, a computer is off or asleep most of the day, so a reminder that was missed is still said as long as its event is ahead. Only what is new in a group the server alone can say.
/// Never a grade.
/// </summary>
/// <param name="isSeen">False while nobody can see a note: then it waits.</param>
public sealed class Reminders(MatStudyApp app, Func<bool> isSeen)
{
    /// <summary>When an all-day event begins for its reminder.</summary>
    private static readonly TimeOnly Morning = new(9, 0);
    private static readonly TimeSpan BeforeDue = TimeSpan.FromHours(2);
    /// <summary>So long a reminder is said also when its event has begun, and so long the evening.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromMinutes(30), EveningLate = TimeSpan.FromHours(2);
    /// <summary>When the server is asked again, after an answer and without one.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10), Pause = TimeSpan.FromMinutes(1);
    /// <summary>So many days before a last day the evening names it.</summary>
    private static readonly int[] DeadlineDays = [0, 1, 3, 7];
    /// <summary>The longest reminder is a week; what was told is remembered a little longer.</summary>
    private const int EventDays = 8, ToldDays = 10, ExamDays = 60;
    /// <summary>A notification has room for six lines of about forty letters.</summary>
    private const int Lines = 6, Letters = 40;
    private (string Server, string Account) _of;
    private IReadOnlyList<Occurrence> _events = [];
    private IReadOnlyList<Homework> _homework = [];
    private DateTimeOffset _nextLoad, _nextEvening;
    private volatile bool _isOld;

    /// <summary>Something has changed: ask again next time. Comes on any thread.</summary>
    public void Forget() => _isOld = true;

    /// <summary>Asked every few seconds; the server is asked every ten minutes, and once for the evening.</summary>
    /// <returns>What is to be said now, once.</returns>
    public async Task<IReadOnlyList<Note>> LookAsync()
    {
        var (settings, now, clock) = (app.Settings.Read(), app.Time.GetUtcNow(), app.Time.GetLocalNow().DateTime);
        if (!app.IsConnected || app.Study.Me is not { Kind: not null } me) return [];
        if (_of != (settings.Server, settings.Account)) (_of, _events, _homework, _isOld) = ((settings.Server, settings.Account), [], [], true);
        var today = DateOnly.FromDateTime(clock);
        List<Note> notes = [];
        if (settings.TellsReminders && me.Notifications.Reminders)
        {
            if (_isOld || now >= _nextLoad) await LoadAsync(today, now);
            var due = Due(today).Where(item => item.At <= clock && clock < item.Until && !settings.Told.ContainsKey(item.Key)).DistinctBy(item => item.Key).ToList();
            if (due.Count > 0 && isSeen())
            {
                notes.AddRange(due.Select(item => item.Note));
                app.Settings.Update(item => item with { Told = item.Told.Where(one => one.Value > today.AddDays(-ToldDays)).Concat(due.Select(one => KeyValuePair.Create(one.Key, today))).ToDictionary() });
            }
        }
        if (settings.TellsEvening && settings.LastEvening != today && now >= _nextEvening && me.Notifications.Evening is { } evening && clock.TimeOfDay - evening.ToTimeSpan() is { } since && since >= TimeSpan.Zero && since <= EveningLate && isSeen())
        {
            try
            {
                if (await EveningAsync(today, me.Notifications.Cards) is { } note) notes.Add(note);
                app.Settings.Update(item => item with { LastEvening = today });
            }
            catch (Exception exception) when (IsNoAnswer(exception)) { _nextEvening = now + Pause; }
        }
        return notes;
    }

    private static bool IsNoAnswer(Exception exception) => exception is HttpRequestException or StudyException or NotConnectedException;

    // ---------------------------------------------------------------------------------------- events and homework

    private async Task LoadAsync(DateOnly today, DateTimeOffset now)
    {
        // Before asking: what changes meanwhile counts for the next time.
        (_isOld, _nextLoad) = (false, now + Fresh);
        _events = app.Study.Has("calendar") ? await KnownAsync(app.Study.Events(today, today.AddDays(EventDays)), now) ?? _events : [];
        _homework = app.Study.Has("homework") ? await KnownAsync(app.Study.Homework(today, today.AddDays(1)), now) ?? _homework : [];
    }

    /// <summary>The present answer, without one the last one that is kept, and it is asked again soon.</summary>
    private async Task<T?> KnownAsync<T>(Question<T> question, DateTimeOffset now) where T : class
    {
        try { return await app.Study.AskAsync(question); }
        catch (Exception exception) when (IsNoAnswer(exception))
        {
            _nextLoad = now + Pause;
            return app.Study.Kept(question);
        }
    }

    /// <summary>What is known, in the words of today: each from <c>At</c> on and before <c>Until</c>.</summary>
    private IEnumerable<(string Key, DateTime At, DateTime Until, Note Note)> Due(DateOnly today)
    {
        static DateTime End(DateTime start, DateTime at) => start > at + Late ? start : at + Late;
        foreach (var time in _events)
        {
            if (time.Reminder is not { } minutes) continue;
            var at = time.Start.ToDateTime(time.StartTime ?? Morning).AddMinutes(-minutes);
            yield return ($"e{time.EventId}@{time.Date:yyyyMMdd}@{time.Start:yyyyMMdd}{time.StartTime:HHmm}", at, End(time.StartTime is { } start ? time.Start.ToDateTime(start) : time.Start.AddDays(1).ToDateTime(default), at),
                new Note(time.Title, When(time.Start, time.StartTime, today) + (time.Location is { Length: > 0 } place ? " · " + place : ""), NotePlace.Calendar));
        }
        foreach (var item in _homework)
        {
            // Whoever sees it through a group has the evening.
            if (item is not { Done: false, Due: { } day, DueTime: { } time, Shared: null or { IsMe: true } }) continue;
            var due = day.ToDateTime(time);
            yield return ($"h{item.Id}@{day:yyyyMMdd}{time:HHmm}", due - BeforeDue, due, new Note(Short(item.Text, 80), F("Fällig: {0}", "Due: {0}", When(day, time, today)) + (item.Subject is { } subject ? " · " + subject.Name : ""), NotePlace.Homework));
        }
    }

    // ---------------------------------------------------------------------------------------- the evening

    /// <summary>One line for each: what is tomorrow, each last day, each exam ahead, the cards. Null when there is nothing.</summary>
    private async Task<Note?> EveningAsync(DateOnly today, bool withCards)
    {
        var (study, tomorrow) = (app.Study, today.AddDays(1));
        var homework = study.Has("homework") ? (await study.AskAsync(study.Homework(tomorrow, tomorrow))).Where(item => !item.Done).ToList() : [];
        var exams = study.Has("exams") ? await study.AskAsync(study.Exams(tomorrow, today.AddDays(ExamDays))) : [];
        var home = await study.AskAsync(study.Home());

        List<string> names = [.. exams.Where(exam => exam.Date == tomorrow).Select(exam => Short(exam.Title, Letters)), .. homework.Select(item => Short(item.Subject is { } subject ? $"{subject.Name}: {item.Text}" : item.Text, Letters))];
        List<string> ahead =
        [
            .. home.Deadlines.Where(item => DeadlineDays.Contains(item.Date.DayNumber - today.DayNumber)).OrderBy(item => item.Date)
                .Select(item => Line(item.Kind == DeadlineKind.Register ? T("Anmelden: ", "Register: ") : T("Abmelden: ", "Withdraw: "), item.Title, $" ({DayWord(item.Date, today, T("ddd, d. MMM", "ddd, d MMM"))})")),
            .. exams.Where(exam => exam.Date > tomorrow && exam.ReminderDays is { } days && exam.Date == today.AddDays(days)).OrderBy(exam => exam.Date)
                .Select(exam => Line(F("In {0} Tagen: ", "In {0} days: ", exam.Date.DayNumber - today.DayNumber), exam.Title))
        ];
        List<string> cards = withCards && home.CardsDue > 0 ? [home.CardsDue == 1 ? T("1 Karte ist fällig", "1 card is due") : F("{0} Karten sind fällig", "{0} cards are due", home.CardsDue)] : [];
        // A last day that is not seen is lost: of the lines for tomorrow two are enough if there is no room.
        ahead = Fit(ahead, Lines - cards.Count - Math.Min(names.Count, 2));
        List<string> lines = [.. Fit(names, Lines - cards.Count - ahead.Count), .. ahead, .. cards];
        return lines.Count == 0 ? null : new Note(names.Count > 0 ? T("Für morgen", "For tomorrow") : T("Demnächst", "Coming up"), string.Join('\n', lines), NotePlace.Today);
    }

    private static List<string> Fit(List<string> lines, int room) => lines.Count <= room ? lines : [.. lines.Take(room - 1), F("und {0} weitere", "and {0} more", lines.Count - room + 1)];
    private static string Line(string before, string title, string after = "") => before + Short(title, Letters - before.Length - after.Length) + after;
    private static string Short(string text, int most) => text.ReplaceLineEndings(" ") is var line && line.Length > most ? line[..(most - 1)].TrimEnd() + "…" : line;
    private static string When(DateOnly day, TimeOnly? time, DateOnly today) => DayWord(day, today, "D") + (time is { } at ? ", " + at.ToString("t", CoreLanguage.Culture) : "");
    private static string F(string german, string english, params object[] values) => string.Format(CoreLanguage.Culture, T(german, english), values);

    private static string DayWord(DateOnly day, DateOnly today, string format) => (day.DayNumber - today.DayNumber) switch
    {
        0 => T("Heute", "Today"),
        1 => T("Morgen", "Tomorrow"),
        _ => day.ToString(format, CoreLanguage.Culture)
    };
}
