using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Dialogs;

namespace MatStudyDesktop.Pages;

/// <summary>The words of the timetable, those of a school or of a university.</summary>
internal static class LessonWords
{
    public static string Add => Words.Pick(T("Stunde eintragen", "Add lesson"), T("Veranstaltung eintragen", "Add class"));
    public static string Edit => Words.Pick(T("Stunde bearbeiten", "Edit lesson"), T("Veranstaltung bearbeiten", "Edit class"));
    public static string Delete => Words.Pick(T("Stunde löschen", "Delete lesson"), T("Veranstaltung löschen", "Delete class"));
    public static string Extra => Words.Pick(T("Zusätzliche Stunde", "Extra lesson"), T("Zusätzlicher Termin", "Extra class"));
    public static string Times => Words.Pick(T("Stundenzeiten", "Lesson times"), T("Zeitblöcke", "Time slots"));
    public static string Period(int number) => Words.Pick(F("{0}. Stunde", "Period {0}", number), F("Block {0}", "Slot {0}", number));
    public static string Periods(int from, int to) => from == to ? Period(from) : Words.Pick(F("{0}.–{1}. Stunde", "Periods {0}–{1}", from, to), F("Block {0}–{1}", "Slots {0}–{1}", from, to));
    public static string Outside(DateOnly from, DateOnly to) => Words.Pick(F("Unterricht ist vom {0} bis {1}.", "Lessons are from {0} to {1}.", Date(from), Date(to)), F("Veranstaltungen sind vom {0} bis {1}.", "Classes are from {0} to {1}.", Date(from), Date(to)));
    private static string Date(DateOnly day) => day.ToString(MatLanguage.IsGerman ? "d. MMMM yyyy" : "d MMMM yyyy", Culture);
}

/// <summary>When a lesson is: the periods it lasts, or a time of its own.</summary>
internal sealed class WhenField : Grid
{
    private readonly IReadOnlyList<Period> _periods;
    private readonly Choice<int?> _from, _to;
    private readonly TimeField _start, _end;
    private readonly Control _last, _own;
    private TimeOnly _before;

    public WhenField(MatFormFields fields, IReadOnlyList<Period> periods, TimeOnly start, TimeOnly end)
    {
        _periods = [.. periods.OrderBy(period => period.Number)];
        var (first, last) = Find(_periods, start, end);
        string Entry(Period period) => $"{LessonWords.Period(period.Number)} · {Words.Times(period.Start, period.End)}";
        string from = Words.Pick(T("Stunde", "Period"), T("Block", "Slot")), to = Words.Pick(T("Bis Stunde", "To period"), T("Bis Block", "To slot"));
        _from = new Choice<int?>(from, [.. _periods.Select(period => ((int?)period.Number, Entry(period))), (null, T("Eigene Zeit", "Own time"))], first);
        _to = new Choice<int?>(to, [(null, T("Einzeln", "Single")), .. _periods.Select(period => ((int?)period.Number, Entry(period)))], last == first ? null : last);
        _start = new TimeField(T("Von", "From"), start);
        _end = new TimeField(T("Bis", "To"), end);
        ColumnDefinitions = new ColumnDefinitions("*,16,*");
        var periodField = fields.Add("fromPeriod", from, _from);
        _last = fields.Add("end", to, _to);
        _own = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { fields.Add("start", T("Von", "From"), _start), fields.Add("end", T("Bis", "To"), _end) } };
        if (_periods.Count > 0) Children.Add(periodField);
        Children.AddRange([_last.Cell(0, 2), _own.Cell(0, _periods.Count > 0 ? 2 : 0)]);
        _from.SelectionChanged += (_, _) =>
        {
            if (_from.Chosen is { } number && _to.Chosen <= number) _to.Choose(null);
            Show();
        };
        _before = start;
        _start.LostFocus += (_, _) => MoveEnd();
        Show();
    }

    /// <summary>The periods of a time; null when it is none of them.</summary>
    public static (int? From, int? To) Find(IReadOnlyList<Period> periods, TimeOnly start, TimeOnly end) =>
        periods.FirstOrDefault(period => period.Start == start) is { } first && periods.FirstOrDefault(period => period.End == end) is { } last && last.Number >= first.Number ? (first.Number, last.Number) : (null, null);

    public (TimeOnly Start, TimeOnly End) Times
    {
        get
        {
            if (_from.Chosen is { } number) return (_periods.First(period => period.Number == number).Start, _periods.First(period => period.Number == (_to.Chosen ?? number)).End);
            // Enter saves from within the field.
            MoveEnd();
            return (_start.Time ?? throw new FormException("start", T("Gib eine Uhrzeit ein, zum Beispiel 08:00.", "Enter a time, for example 08:00.")), _end.Time ?? throw new FormException("end", T("Gib eine Uhrzeit ein, zum Beispiel 08:45.", "Enter a time, for example 08:45.")));
        }
    }

    /// <summary>With another start the lesson keeps its length.</summary>
    private void MoveEnd()
    {
        if (_start.Time is not { } now) return;
        if (_end.Time is { } till && now != _before && till > _before && now.ToTimeSpan() + (till - _before) < TimeSpan.FromDays(1)) _end.Text = Words.Time(now.Add(till - _before));
        _before = now;
    }

    private void Show() => (_last.IsVisible, _own.IsVisible) = (_from.Chosen is not null, _from.Chosen is null);
}

/// <summary>A form about a lesson: it asks for the subjects and the times first.</summary>
internal abstract class LessonFormPage : Page
{
    protected LessonFormPage(MainWindow window, string title, Action back) : base(window, title)
    {
        GoBack = back;
        Foot(back);
    }

    protected Action GoBack { get; }
    protected List<Subject> Subjects { get; private set; } = [];
    protected List<Period> Periods { get; private set; } = [];

    public override Task LoadAsync() => OnceAsync(async () =>
    {
        await AskAsync();
        return true;
    }, _ => Draw());

    protected virtual async Task AskAsync() => (Subjects, Periods) = (await KnownAsync(Study.Subjects()), await KnownAsync(Study.Periods()));
    protected abstract void Draw();

    /// <summary>When a new lesson begins as long as nobody says something else.</summary>
    protected (TimeOnly Start, TimeOnly End) Proposed(TimeOnly? start)
    {
        if ((start is null ? Periods.FirstOrDefault() : Periods.Find(period => period.Start == start)) is { } period) return (period.Start, period.End);
        var at = start ?? (Words.IsUniversity ? new TimeOnly(10, 0) : new TimeOnly(8, 0));
        var length = TimeSpan.FromMinutes(Words.IsUniversity ? 90 : 45);
        return (at, at.ToTimeSpan() + length < TimeSpan.FromDays(1) ? at.Add(length) : new TimeOnly(23, 59));
    }

    /// <summary>The subject of a new lesson has to be chosen: nobody means the first one of the list.</summary>
    protected static Choice<long?> Unchosen(Choice<long?> subject)
    {
        (subject.SelectedIndex, subject.PlaceholderText, subject.IsTextSearchEnabled) = (-1, T("Auswählen", "Choose"), true);
        return subject;
    }

    protected static long? Chosen(Choice<long?> subject) => subject.SelectedIndex >= 0 ? subject.Chosen : throw new FormException("subject", T("Bitte wähle etwas aus der Liste.", "Please choose something from the list."));

    /// <summary>Room and teacher; an empty field shows what the subject says.</summary>
    protected (TextBox Room, TextBox Teacher, Control Fields) Where(string? room, string? teacher)
    {
        var where = new TextBox { Text = room ?? "", MaxLength = 40 };
        var who = new TextBox { Text = teacher ?? "", MaxLength = 80 };
        return (where, who, MatFormFields.Pair(Fields.Add("room", T("Raum", "Room"), where), Fields.Add("teacher", Words.Teacher, who)));
    }

    protected void Propose(Choice<long?> subject, TextBox room, TextBox teacher)
    {
        void Show()
        {
            var chosen = subject.SelectedIndex >= 0 ? Subjects.Find(one => one.Id == subject.Chosen) : null;
            (room.Watermark, teacher.Watermark) = (chosen?.Room, chosen?.Teacher);
        }
        subject.SelectionChanged += (_, _) => Show();
        Show();
    }

    /// <summary>Only a university asks for it: “lesson” is the word of a school.</summary>
    protected static Choice<LessonKind> KindOf(LessonKind? chosen) =>
        new(T("Art", "Kind"), Enum.GetValues<LessonKind>().Where(kind => kind != LessonKind.Lesson || chosen == kind).Select(kind => (kind, Words.Of(kind))), chosen ?? LessonKind.Lecture);

    /// <summary>Homework that is due with a lesson that does not take place goes along, if the person wants it.</summary>
    internal static async Task MoveHomeworkAsync(MainWindow window, ChangeResult result, long subject, DateOnly date, CancellationToken cancellationToken)
    {
        if (result.HomeworkDue == 0) return;
        var words = result.HomeworkDue == 1 ? Words.Pick(T("1 Hausaufgabe war dafür fällig.", "1 homework was due with it."), T("1 Aufgabe war dafür fällig.", "1 assignment was due with it."))
            : Words.Pick(F("{0} Hausaufgaben waren dafür fällig.", "{0} pieces of homework were due with it.", result.HomeworkDue), F("{0} Aufgaben waren dafür fällig.", "{0} assignments were due with it.", result.HomeworkDue));
        if (await ConfirmDialog.AskAsync(window, Words.Pick(T("Auf die nächste Stunde verschieben?", "Move to the next lesson?"), T("Aufs nächste Mal verschieben?", "Move to the next class?")), words, T("Verschieben", "Move"), cancel: T("So lassen", "Leave it")))
            await window.Core.Study.MoveHomeworkAsync(subject, date, cancellationToken);
    }
}

/// <summary>A lesson of the plan: a new one, or one that is changed from a day on or always.</summary>
internal sealed class LessonPage : LessonFormPage
{
    private readonly Lesson? _lesson;
    private readonly DateOnly _day;
    private readonly Action _done;
    private List<Lesson> _lessons = [];
    private (int Weekday, TimeOnly? Start) _place;

    /// <param name="day">A new one: the day it is entered for. One that is there: the day it was opened on.</param>
    /// <param name="start">Of the empty place that was chosen.</param>
    /// <param name="done">Where it goes on once it is saved or deleted; null = back.</param>
    public LessonPage(MainWindow window, Lesson? lesson, DateOnly day, TimeOnly? start, Action back, Action? done = null) : base(window, lesson is null ? LessonWords.Add : LessonWords.Edit, back) =>
        (_lesson, _day, _done, _place) = (lesson, day, done ?? back, (WeekdayOf(day), start));

    private static int WeekdayOf(DateOnly day) => ((int)day.DayOfWeek + 6) % 7 + 1;

    protected override async Task AskAsync()
    {
        await base.AskAsync();
        _lessons = await KnownAsync(Study.Lessons());
    }

    protected override void Draw()
    {
        Fields.RemoveWhere(_ => true);
        var item = _lesson;
        // From this day on only when there are days before it.
        DateOnly? from = item is not null && _day > Term.Start && _day <= Term.End ? _day : null;
        var scope = new Choice<bool>(T("Gilt für", "Applies to"), [(true, F("Ab {0}", "From {0} on", Words.ShortDay(_day))), (false, T("Immer", "Always"))], from is not null);
        var subject = new Choice<long?>(Words.Subject, [.. Subjects.Select(one => ((long?)one.Id, one.Name)), (null, Words.NewSubject + " …")], item?.Subject ?? Subjects.FirstOrDefault()?.Id) { IsTextSearchEnabled = true };
        if (item is null && Subjects.Count > 0) Unchosen(subject);
        var name = new TextBox { MaxLength = 80 };
        var weekday = new Choice<int>(T("Wochentag", "Weekday"), Rule.Week.Select((day, at) => (at + 1, Culture.DateTimeFormat.GetDayName(day))), item?.Weekday ?? _place.Weekday);
        var (start, end) = item is null ? Proposed(_place.Start) : (item.Start, item.End);
        var when = new WhenField(Fields, Periods, start, end);
        List<Chip> weeks = [.. Enumerable.Range(1, Term.Weeks).Select(week => new Chip(F("Woche {0}", "Week {0}", Words.Letter(week)), new TextBlock { Text = Words.Letter(week) }, item is null || item.Weeks.Count == 0 || item.Weeks.Contains(week)) { MinWidth = 52 })];
        var (room, teacher, where) = Where(item?.Room, item?.Teacher);
        Propose(subject, room, teacher);
        var kind = KindOf(item?.Kind);
        var isLimited = new ToggleSwitch { IsChecked = item is not null && (item.From is not null || item.To is not null) };
        var first = new MatDateField(T("Erster Tag", "First day"), T("Offen", "Open"));
        var last = new MatDateField(T("Letzter Tag", "Last day"), T("Offen", "Open"));
        first.Show(item?.From);
        last.Show(item?.To);

        var form = new StackPanel { Spacing = 16 };
        if (from is not null) form.Children.Add(Fields.Add("fromDay", T("Gilt für", "Applies to"), scope));
        var newSubject = Fields.Add("newSubject", Words.NewSubject, name);
        form.Children.Add(MatFormFields.Pair(Subjects.Count > 0 ? Fields.Add("subject", Words.Subject, subject) : newSubject, Fields.Add("weekday", T("Wochentag", "Weekday"), weekday)));
        if (Subjects.Count > 0) form.Children.Add(newSubject);
        form.Children.Add(when);
        if (Term.Weeks > 1)
        {
            var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            chips.Children.AddRange(weeks);
            form.Children.Add(Fields.Add("weeks", T("Wochen", "Weeks"), chips));
        }
        form.Children.Add(where);
        if (Words.IsUniversity) form.Children.Add(Fields.Add("kind", T("Art", "Kind"), kind));
        var limits = MatFormFields.Pair(Fields.Add("validFrom", T("Erster Tag", "First day"), first), Fields.Add("validTo", T("Letzter Tag", "Last day"), last));
        form.Children.Add(MatFormFields.SwitchRow(T("Nur zeitweise", "Only for a time"), null, isLimited, isLast: true));
        form.Children.Add(limits);

        bool IsNew() => Subjects.Count == 0 || subject is { SelectedIndex: >= 0, Chosen: null };
        void Show()
        {
            if (Subjects.Count > 0) newSubject.IsVisible = IsNew();
            limits.IsVisible = isLimited.IsChecked == true;
        }
        subject.SelectionChanged += (_, _) =>
        {
            Show();
            if (IsNew()) Begin(name);
        };
        isLimited.IsCheckedChanged += (_, _) => Show();
        Show();

        async Task<Lesson> SaveAsync()
        {
            var isNew = IsNew();
            var chosen = weeks.Select((chip, at) => (chip, at)).Where(pair => pair.chip.IsOn).Select(pair => pair.at + 1).ToList();
            long? known = isNew ? null : Chosen(subject);
            if (isNew && Typed.Filled(name) is null) throw new FormException("newSubject", T("Bitte dieses Feld ausfüllen.", "Please fill in this field."));
            var (begin, till) = when.Times;
            if (Term.Weeks > 1 && chosen.Count == 0) throw new FormException("weeks", T("Wähle mindestens eine Woche.", "Choose at least one week."));
            var input = new LessonInput(known, isNew ? Typed.Filled(name) : null, weekday.Chosen, null, null, begin, till, Term.Weeks <= 1 ? item?.Weeks ?? [] : chosen.Count == Term.Weeks ? [] : chosen, Typed.Filled(room), Typed.Filled(teacher),
                Words.IsUniversity ? kind.Chosen : item?.Kind ?? LessonKind.Lesson, limits.IsVisible ? first.Value : null, limits.IsVisible ? last.Value : null, scope.Chosen ? from : null);
            var saved = await Study.SaveLessonAsync(item?.Id, input, Left);
            Window.Memory.TimetableDay = Words.Monday(_day).AddDays(saved.Weekday - 1);
            return saved;
        }

        Scroll(form);
        var save = Save(SaveAsync, _done);
        if (item is null)
        {
            // A timetable is typed in one go: the next lesson is on the next empty place.
            (int, TimeOnly)? place = null;
            var next = Save(async () =>
            {
                var saved = await SaveAsync();
                await AskAsync();
                place = After(saved);
                Frame.Message.Show(F("{0}, {1}, {2} ist eingetragen.", "{0}, {1}, {2} is entered.", Subjects.Find(one => one.Id == saved.Subject)?.Name ?? "", Culture.DateTimeFormat.GetDayName(Rule.Week[saved.Weekday - 1]), Words.Times(saved.Start, saved.End)), MatInfoSeverity.Success);
            }, () =>
            {
                if (place is not { } free) { _done(); return; }
                _place = free;
                Draw();
            }, T("Speichern und weiter", "Save and next"), "plus");
            (next.IsDefault, next.Theme) = (false, null);
            Frame.SetFooter(MatPage.FormActions(save, next, null, Back(GoBack)));
            Begin(Subjects.Count > 0 ? (Control)subject : name);
        }
        else Frame.SetFooter(MatPage.FormActions(save, Back(GoBack), Ui.Danger("trash", LessonWords.Delete, async () =>
        {
            var day = scope.Chosen ? from : null;
            if (await ConfirmDialog.AskAsync(Window, LessonWords.Delete + "?", day is { } since ? F("Ab {0} steht sie nicht mehr im Stundenplan.", "From {0} on it is not in the timetable any more.", Words.ShortDay(since)) : T("Sie verschwindet ganz aus dem Stundenplan.", "It disappears from the whole timetable."), T("Löschen", "Delete"), isDestructive: true)
                && await TryAsync(() => Study.DeleteLessonAsync(item.Id, day, Left))) _done();
        })));
    }

    /// <summary>The next empty period, of the same day or of the next ones; without periods right after this lesson. null after Friday.</summary>
    private (int Weekday, TimeOnly Start)? After(Lesson saved)
    {
        if (Periods.Count == 0) return (saved.Weekday, saved.End);
        for (var weekday = saved.Weekday; weekday <= 5; weekday++)
            foreach (var period in Periods)
                if ((weekday > saved.Weekday || period.Start >= saved.End) && !_lessons.Any(one => one.Weekday == weekday && one.Start < period.End && one.End > period.Start)) return (weekday, period.Start);
        return null;
    }
}

/// <summary>One lesson on one day: cancel, change, move, or as planned again.</summary>
internal sealed class SlotPage : Page
{
    private readonly Action _back;
    private readonly ContentControl _state = new() { VerticalAlignment = VerticalAlignment.Center };
    private Slot _slot;

    public SlotPage(MainWindow window, Slot slot, Action back) : base(window, slot.Subject.Name)
    {
        (_slot, _back) = (slot, back);
        Frame.AddHeaderButton(_state);
        Foot(back);
    }

    /// <summary>As it would be without a change.</summary>
    /// <param name="Day">The day it is planned for.</param>
    private sealed record Plan(Lesson Lesson, string Subject, DateOnly Day, string? Room, string? Teacher);

    public override Task LoadAsync() => TryAsync(async () =>
    {
        if (await FindAsync() is not { } slot)
        {
            _state.Content = null;
            Frame.Body = new MatEmptyState("calendar", T("Das ist nicht an diesem Tag", "It is not on this day"), Words.LongDay(_slot.Date), Back(_back));
            return;
        }
        _slot = slot;
        var periods = await KnownAsync(Study.Periods());
        // A lesson of another term than the one that is looked at has its plan there.
        var lesson = (await KnownAsync(Study.Lessons())).Find(one => one.Id == slot.Lesson);
        var subject = lesson is null ? null : (await KnownAsync(Study.Subjects())).Find(one => one.Id == lesson.Subject);
        var plan = lesson is null || subject is null ? null : new Plan(lesson, subject.Name, slot.PlannedDate, lesson.Room ?? subject.Room, lesson.Teacher ?? subject.Teacher);
        List<Homework> homework = Study.Has("homework") && (subject?.Id ?? slot.Subject.Id) is { } id ? [.. (await KnownAsync(Study.Homework(slot.PlannedDate, slot.PlannedDate))).Where(one => one.Subject?.Id == id)] : [];
        Draw(periods, plan, homework);
    }, isAsking: true);

    /// <summary>The lesson as it is now; one that was moved is shown where it takes place.</summary>
    private async Task<Slot?> FindAsync()
    {
        async Task<IEnumerable<Slot>> On(DateOnly day) => (await KnownAsync(Study.Timetable(day, day))).SelectMany(one => one.Lessons);
        if (_slot.Lesson is not { } lesson) return _slot.Change is { } change ? (await On(_slot.Date)).FirstOrDefault(one => one.Lesson is null && one.Change == change) : _slot;
        var planned = (await On(_slot.PlannedDate)).FirstOrDefault(one => one.Lesson == lesson && one.State != SlotState.MovedHere);
        return planned is { State: SlotState.MovedAway, OtherDate: { } day } ? (await On(day)).FirstOrDefault(one => one.Lesson == lesson && one.State == SlotState.MovedHere && one.PlannedDate == _slot.PlannedDate) : planned;
    }

    private void Draw(IReadOnlyList<Period> periods, Plan? plan, IReadOnlyList<Homework> homework)
    {
        static string With(string now, string? then) => then is { Length: > 0 } && now != then ? $"{now} ({F("geplant: {0}", "planned: {0}", then)})" : now;
        Frame.Title = _slot.Subject.Name;
        _state.Content = Rows.StateOf(_slot);
        var (from, to) = WhenField.Find(periods, _slot.Start, _slot.End);
        List<MatFact?> facts = [new(T("Wann", "When"), Words.LongDay(_slot.Date) + "\n" + Words.Times(_slot.Start, _slot.End) + (from is { } one && to is { } other ? ", " + LessonWords.Periods(one, other) : ""))];
        if (plan is not null && (plan.Day, plan.Lesson.Start, plan.Lesson.End) != (_slot.Date, _slot.Start, _slot.End))
            facts.Add(new MatFact(T("Geplant", "Planned"), (plan.Day == _slot.Date ? "" : Words.ShortDay(plan.Day) + ", ") + Words.Times(plan.Lesson.Start, plan.Lesson.End)));
        if (plan is not null && plan.Subject != _slot.Subject.Name) facts.Add(new MatFact(Words.Subject, With(_slot.Subject.Name, plan.Subject)));
        if (_slot.Room is { Length: > 0 } room) facts.Add(new MatFact(T("Raum", "Room"), With(room, plan?.Room)));
        if (_slot.Teacher is { Length: > 0 } teacher) facts.Add(new MatFact(Words.Teacher, With(teacher, plan?.Teacher)));
        if (_slot.Kind != LessonKind.Lesson) facts.Add(new MatFact(T("Art", "Kind"), Words.Of(_slot.Kind)));
        if (_slot.Note is { Length: > 0 } note) facts.Add(new MatFact(T("Notiz", "Note"), note));

        var what = new StackPanel { Spacing = 16, Children = { Facts(facts) } };
        if (Study.Has("homework") && (plan?.Lesson.Subject ?? _slot.Subject.Id) is { } subject)
        {
            // Due with this lesson when it is still to come, else with the next one.
            DateOnly? due = _slot.TakesPlace && _slot.Date > Words.Today ? _slot.Date : null;
            var add = Ui.Link(Words.NewHomework, () => Window.Open(Place.Homework, () => new HomeworkForm(Window, null, Again, subject, due)));
            what.Children.Add(Rows.Card("check-square", Words.Homework, homework.Count == 0 ? [Rows.Nothing(T("Nichts ist dafür fällig.", "Nothing is due with it."))] : homework.Select(item => Rows.Homework(item, done => Run(async () =>
            {
                await Study.CheckHomeworkAsync(item.Id, done);
                await LoadAsync();
            }), () => Window.Open(Place.Homework, () => new HomeworkView(Window, item.Id, Again)), showsDue: false)), add));
        }
        var ways = new StackPanel { Spacing = 16 };
        if (_slot.Lesson is { } lesson)
        {
            List<Control> day = [];
            // One that was moved stays moved, whatever else is different: its form has the day too.
            var isMoved = _slot.State == SlotState.MovedHere;
            if (_slot.State != SlotState.Cancelled) day.Add(Way("x-circle", T("Entfällt", "Cancelled"), T("Nur dieses eine Mal", "Only this one time"), () => Run(() => CancelAsync(lesson, plan))));
            day.Add(Way("edit", T("Etwas ist anders", "Something is different"), isMoved ? Words.Pick(T("Tag, Zeit, Raum, Lehrkraft", "Day, time, room, teacher"), T("Tag, Zeit, Raum, Dozent/in", "Day, time, room, lecturer"))
                : Words.Pick(T("Raum, Zeit, Lehrkraft, Fach", "Room, time, teacher, subject"), T("Raum, Zeit, Dozent/in, Modul", "Room, time, lecturer, module")), () => Change(isMoved ? ChangeKind.Moved : ChangeKind.Changed, plan)));
            if (!isMoved) day.Add(Way("repeat", T("Verschieben", "Move"), T("Auf einen anderen Tag oder eine andere Zeit", "To another day or time"), () => Change(ChangeKind.Moved, plan)));
            if (_slot.Change is { } change) day.Add(Way("undo", T("Wieder wie geplant", "As planned again"), T("Nimmt die Änderung zurück", "Takes the change back"), () => Run(async () =>
            {
                await Study.UndoChangeAsync(change, Left);
                _back();
            })));
            ways.Children.Add(Rows.Card("calendar", T("Diesen Tag ändern", "Change this day"), day));
            if (plan is not null) ways.Children.Add(Rows.Card("grid", T("Stundenplan", "Timetable"), [Way("sliders", LessonWords.Edit, T("Ab diesem Tag oder immer", "From this day on or always"), () => Window.Open(Place.Timetable, () => new LessonPage(Window, plan.Lesson, _slot.PlannedDate, null, Again, _back)))]));
        }
        else if (_slot.Change is { } extra)
        {
            ways.Children.Add(Rows.Card("calendar", LessonWords.Extra,
            [
                Way("edit", T("Bearbeiten", "Edit"), T("Tag, Zeit, Raum oder Notiz", "Day, time, room or note"), () => Window.Open(Place.Timetable, () => new ExtraLessonPage(Window, _slot.Date, _slot, Again, _back))),
                Way("trash", T("Löschen", "Delete"), T("Findet doch nicht statt", "Does not take place after all"), () => Run(async () =>
                {
                    if (!await ConfirmDialog.AskAsync(Window, Words.Pick(T("Stunde löschen?", "Delete lesson?"), T("Termin löschen?", "Delete class?")), Words.Pick(T("Sie verschwindet aus dem Stundenplan.", "It disappears from the timetable."), T("Er verschwindet aus dem Stundenplan.", "It disappears from the timetable.")), T("Löschen", "Delete"), isDestructive: true)) return;
                    await Study.UndoChangeAsync(extra, Left);
                    _back();
                }))
            ]));
        }
        Scroll(new SideBySide(what, ways, 660), Wide);
    }

    private void Again() => Window.Open(Place.Timetable, () => new SlotPage(Window, _slot, _back));
    private void Change(ChangeKind kind, Plan? plan) => Window.Open(Place.Timetable, () => new ChangePage(Window, _slot, kind, plan?.Lesson.Subject ?? _slot.Subject.Id, Again, _back));

    private async Task CancelAsync(long lesson, Plan? plan)
    {
        var result = await Study.ChangeLessonAsync(lesson, _slot.PlannedDate, new ChangeInput(ChangeKind.Cancelled, null, null, null, null, null, null, _slot.Note), Left);
        if ((plan?.Lesson.Subject ?? _slot.Subject.Id) is { } subject) await LessonFormPage.MoveHomeworkAsync(Window, result, subject, _slot.PlannedDate, Left);
        _back();
    }

    /// <summary>What can be done with it: a line with a word of what it is for.</summary>
    private static Control Way(string icon, string title, string details, Action go) => Rows.Press(new Grid
    {
        ColumnDefinitions = new ColumnDefinitions("Auto,*"),
        Children = { Ui.Glyph(icon), new StackPanel { Margin = new Thickness(14, 2, 0, 2), Spacing = 1, Children = { Ui.Text(title, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text"), Ui.Text(details, "MatText.Muted", wraps: false) } }.Cell(0, 1) }
    }, title, go);
}

/// <summary>What is different with a lesson on one day, or where it has moved to. The plan stays as it is.</summary>
internal sealed class ChangePage : LessonFormPage
{
    private readonly Slot _slot;
    private readonly ChangeKind _kind;
    private readonly long? _planned;
    private readonly Action _done;

    /// <param name="planned">The subject of the plan: homework is due with that one.</param>
    /// <param name="done">Where it goes on once it is saved.</param>
    public ChangePage(MainWindow window, Slot slot, ChangeKind kind, long? planned, Action back, Action done) : base(window, kind == ChangeKind.Moved && slot.State != SlotState.MovedHere ? F("{0} verschieben", "Move {0}", slot.Subject.Name) : F("{0}: Was ist anders?", "{0}: what is different?", slot.Subject.Name), back)
    {
        (_slot, _kind, _planned, _done) = (slot, kind, planned, done);
        Frame.Subtitle = $"{Words.LongDay(slot.Date)}, {Words.Times(slot.Start, slot.End)}";
    }

    protected override void Draw()
    {
        var subject = CommonChoices.Subject(Subjects, _slot.Subject.Id, null);
        var day = new MatDateField(T("Neuer Tag", "New day"));
        day.Show(_slot.Date);
        var when = new WhenField(Fields, Periods, _slot.Start, _slot.End);
        var (room, teacher, where) = Where(_slot.Room, _slot.Teacher);
        var note = new TextBox { Text = _slot.Note ?? "", MaxLength = 200 };
        var form = new StackPanel { Spacing = 16 };
        // A lesson of another term has a subject that is not in the list.
        var isKnown = Subjects.Exists(one => one.Id == _slot.Subject.Id);
        if (_kind == ChangeKind.Moved) form.Children.Add(Fields.Add("newDate", T("Neuer Tag", "New day"), day));
        else if (isKnown) form.Children.Add(Fields.Add("subject", Words.Subject, subject));
        form.Children.AddRange([when, where, Fields.Add("note", T("Notiz", "Note"), note)]);
        Scroll(form);
        Frame.SetFooter(MatPage.FormActions(Save(async () =>
        {
            var (start, end) = when.Times;
            var to = _kind == ChangeKind.Moved ? day.Value : null;
            var result = await Study.ChangeLessonAsync(_slot.Lesson!.Value, _slot.PlannedDate, new ChangeInput(_kind, to, start, end, _kind == ChangeKind.Changed && isKnown ? subject.Chosen : null, Typed.Filled(room), Typed.Filled(teacher), Typed.Filled(note)), Left);
            if (_planned is { } planned) await MoveHomeworkAsync(Window, result, planned, _slot.PlannedDate, Left);
            Window.Memory.TimetableDay = to ?? _slot.PlannedDate;
        }, _done), Back(GoBack)));
    }
}

/// <summary>A lesson that takes place only once.</summary>
internal sealed class ExtraLessonPage : LessonFormPage
{
    private readonly DateOnly _day;
    private readonly Slot? _slot;
    private readonly Action _done;

    /// <param name="slot">One that is there; null = a new one.</param>
    /// <param name="done">Where it goes on once it is saved; null = back.</param>
    public ExtraLessonPage(MainWindow window, DateOnly day, Slot? slot, Action back, Action? done = null) : base(window, LessonWords.Extra, back) => (_day, _slot, _done) = (day, slot, done ?? back);

    protected override void Draw()
    {
        var subject = CommonChoices.Subject(Subjects, _slot?.Subject.Id, null, _slot?.Subject);
        if (_slot is null) Unchosen(subject);
        var day = new MatDateField(T("Tag", "Day"));
        day.Show(_day);
        var (start, end) = _slot is { } there ? (there.Start, there.End) : Proposed(null);
        var when = new WhenField(Fields, Periods, start, end);
        // The day names the room and the teacher of the subject too; typed in they would stay with another subject.
        var own = Subjects.Find(one => one.Id == _slot?.Subject.Id);
        var (room, teacher, where) = Where(_slot?.Room == own?.Room ? null : _slot?.Room, _slot?.Teacher == own?.Teacher ? null : _slot?.Teacher);
        Propose(subject, room, teacher);
        var kind = KindOf(_slot?.Kind);
        var note = new TextBox { Text = _slot?.Note ?? "", MaxLength = 200 };
        var form = new StackPanel { Spacing = 16, Children = { MatFormFields.Pair(Fields.Add("subject", Words.Subject, subject), Fields.Add("date", T("Tag", "Day"), day)), when, where } };
        if (Words.IsUniversity) form.Children.Add(Fields.Add("lessonKind", T("Art", "Kind"), kind));
        form.Children.Add(Fields.Add("note", T("Notiz", "Note"), note));
        Scroll(form);
        Frame.SetFooter(MatPage.FormActions(Save(async () =>
        {
            var chosen = Chosen(subject);
            var (from, to) = when.Times;
            var result = await Study.SaveExtraAsync(_slot?.Change, new ExtraInput(day.Value ?? _day, from, to, chosen, Words.IsUniversity ? kind.Chosen : _slot?.Kind ?? LessonKind.Lesson, Typed.Filled(room), Typed.Filled(teacher), Typed.Filled(note)), Left);
            if (_slot?.Subject.Id is { } before) await MoveHomeworkAsync(Window, result, before, _slot.Date, Left);
            Window.Memory.TimetableDay = day.Value ?? _day;
        }, _done), Back(GoBack)));
        if (_slot is null) Begin(subject);
    }
}

/// <summary>When the lessons of a day begin and end, all of them on one form.</summary>
internal sealed class PeriodsPage : Page
{
    /// <summary>More than these the server does not take.</summary>
    private const int Most = 12;
    private static readonly (string Start, string End)[] School = [("08:00", "08:45"), ("08:50", "09:35"), ("09:55", "10:40"), ("10:45", "11:30"), ("11:45", "12:30"), ("12:35", "13:20")];
    private static readonly (string Start, string End)[] University = [("08:15", "09:45"), ("10:15", "11:45"), ("12:15", "13:45"), ("14:15", "15:45"), ("16:15", "17:45")];

    private readonly Action _back;
    private readonly StackPanel _list = new() { Spacing = 8 };
    private readonly Button _add;
    private readonly List<(MatFormField Line, TextBox Number, TimeField Start, TimeField End)> _rows = [];
    private int _next;

    public PeriodsPage(MainWindow window, Action back) : base(window, LessonWords.Times)
    {
        _back = back;
        _add = Ui.Button("plus", Words.Pick(T("Weitere Stunde", "Another lesson"), T("Weiterer Block", "Another slot")), Add).AtLeft();
        Foot(back);
    }

    public override Task LoadAsync() => OnceAsync(() => KnownAsync(Study.Periods()), Show);

    private void Show(List<Period> periods)
    {
        // Most schools and universities need to change little of these.
        if (periods.Count == 0) periods = [.. (Words.IsUniversity ? University : School).Select((one, at) => new Period(at + 1, TimeOnly.Parse(one.Start, System.Globalization.CultureInfo.InvariantCulture), TimeOnly.Parse(one.End, System.Globalization.CultureInfo.InvariantCulture)))];
        var head = Line(new TextBlock { Text = T("Nr.", "No.") }, new TextBlock { Text = T("Von", "From") }, new TextBlock { Text = T("Bis", "To") }, null);
        foreach (var text in head.Children.OfType<TextBlock>()) text.Themed("MatText.FieldLabel").Margin = new Thickness(2, 0, 0, 0);
        foreach (var period in periods) Put(period.Number, period.Start, period.End);
        var all = Fields.Add("periods", "", new StackPanel { Spacing = 10, Children = { _list, _add } }.Named(LessonWords.Times));
        Scroll(Ui.Card(new StackPanel { Spacing = 10, Children = { head, all } }, 20), 460);
        Frame.SetFooter(MatPage.FormActions(Save(SaveAsync, _back), Back(_back)));
    }

    private static Grid Line(Control number, Control start, Control end, Control? gone)
    {
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("64,16,100,16,100,*,Auto"), Children = { number, start.Cell(0, 2), end.Cell(0, 4) } };
        if (gone is not null) line.Children.Add(gone.Cell(0, 6));
        return line;
    }

    private void Put(int number, TimeOnly start, TimeOnly end)
    {
        var name = $"row{++_next}";
        var which = new TextBox { Text = number.ToString(Culture), MaxLength = 2 }.Named(F("Nummer {0}", "Number {0}", number));
        var (from, to) = (new TimeField(F("{0}, von", "{0}, from", LessonWords.Period(number)), start), new TimeField(F("{0}, bis", "{0}, to", LessonWords.Period(number)), end));
        var line = new MatFormField();
        line.Content = Line(which, from, to, Ui.Icon("trash", F("{0} entfernen", "Remove {0}", LessonWords.Period(number)), () =>
        {
            _rows.RemoveAll(row => row.Line == line);
            _list.Children.Remove(line);
            Fields.RemoveWhere(field => field == line);
            _add.IsVisible = true;
        }));
        Fields.Register(name, line);
        _rows.Add((line, which, from, to));
        _list.Children.Add(line);
        _add.IsVisible = _rows.Count < Most;
    }

    /// <summary>One more: as long as the last one, five minutes after it.</summary>
    private void Add()
    {
        var (number, start, end) = _rows.Count > 0 && _rows[^1] is var last && last.Start.Time is { } from && last.End.Time is { } to && to > from
            ? (NumberOf(last.Number) + 1 ?? _rows.Count + 1, to.AddMinutes(5), to.AddMinutes(5).Add(to - from)) : (_rows.Count + 1, new TimeOnly(8, 0), new TimeOnly(8, 45));
        if (end <= start) (start, end) = (new TimeOnly(23, 0), new TimeOnly(23, 45));
        Put(number, start, end);
        Begin(_rows[^1].Start);
    }

    private static int? NumberOf(TextBox box) => int.TryParse(box.Text, out var number) ? number : null;

    private Task SaveAsync()
    {
        List<(string Field, Period Period)> periods = [];
        foreach (var (line, number, start, end) in _rows)
        {
            var field = MatFormFields.GetField(line)!;
            if (NumberOf(number) is not { } which) throw new FormException(field, T("Gib eine Nummer ein.", "Enter a number."));
            if (start.Time is not { } from || end.Time is not { } to) throw new FormException(field, T("Gib zwei Uhrzeiten ein, zum Beispiel 08:00 und 08:45.", "Enter two times, for example 08:00 and 08:45."));
            periods.Add((field, new Period(which, from, to)));
        }
        // The server says the same, but not about which line.
        Period? above = null;
        foreach (var (field, period) in periods.OrderBy(one => one.Period.Number))
        {
            if (period.Number == above?.Number) throw new FormException(field, T("Diese Nummer gibt es zweimal.", "This number is there twice."));
            if (period.End <= period.Start) throw new FormException(field, T("Das Ende muss nach dem Anfang liegen.", "The end must be after the beginning."));
            if (period.Start < above?.End) throw new FormException(field, T("Beginnt, bevor die davor endet.", "Begins before the one above ends."));
            above = period;
        }
        return Study.SavePeriodsAsync([.. periods.Select(one => one.Period)], Left);
    }
}
