using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>The start: the lesson that runs and the next one, the lessons of the day, what is due, what comes. What runs goes along with the clock.</summary>
internal sealed class TodayPage : Page
{
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly ContentControl _now = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch }, _lessons = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private readonly DispatcherTimer _clock = new();
    /// <summary>What was checked off here stays where it was, so that a wrong click is taken back with another one.</summary>
    private readonly Dictionary<long, Homework> _checked = [];
    private Home? _home;
    private bool _needsTimes;

    public TodayPage(MainWindow window) : base(window, Words.LongDay(Words.Today))
    {
        var add = Ui.Button("plus", T("Neu", "New"), () => { }, isPrimary: true);
        add.Flyout = new MatFreshMenu(Ways) { Placement = PlacementMode.BottomEdgeAlignedRight };
        Frame.AddHeaderButton(add);
        Frame.Body = _scroll;
        _clock.Tick += (_, _) => Tick();
        Wait();
    }

    public override void New()
    {
        if (Study.Has("homework")) Open(Place.Homework, () => new HomeworkForm(Window, null, ToToday));
    }
    public override Task LoadAsync() => ShowAsync(Study.Home(), Show);

    public override void Leave()
    {
        _clock.Stop();
        base.Leave();
    }

    /// <summary>What one can write down, if the server knows it.</summary>
    internal IEnumerable<Control> Ways()
    {
        if (Study.Has("homework"))
        {
            yield return Ui.MenuItem("check-square", Words.Pick(T("Neue Hausaufgabe", "New homework"), T("Neue Aufgabe", "New assignment")), New);
            if (_home?.HasLessons == true) yield return Ui.MenuItem("list-checks", Words.Pick(T("Hausaufgaben vom ganzen Tag", "Homework of the whole day"), T("Aufgaben vom ganzen Tag", "Assignments of the whole day")), () => Open(Place.Homework, () => new HomeworkDayPage(Window, Words.Today, ToToday)));
        }
        if (Study.Has("exams")) yield return Ui.MenuItem("clipboard", Words.Pick(T("Neue Arbeit", "New test"), T("Neue Prüfung", "New exam")), () => Open(Place.Exams, () => new ExamForm(Window, null, ToToday)));
        if (Study.Has("calendar")) yield return Ui.MenuItem("calendar", T("Neuer Termin", "New event"), () => Open(Place.Calendar, () => new EventPage(Window, Words.Today, ToToday)));
        if (Study.Has("grades")) yield return Ui.MenuItem("bar-chart", T("Neue Note", "New grade"), () => Open(Place.Grades, () => new GradeForm(Window, null, null, null, ToToday)));
    }

    private void ToToday() => Window.Go(Place.Today);
    private void Open(Place place, Func<Page> make) => Window.Open(place, make);
    private void Open(Slot slot) => Open(Place.Timetable, () => slot.Lesson is null ? new ExtraLessonPage(Window, slot.Date, slot, ToToday) : new SlotPage(Window, slot, ToToday));

    // ---------------------------------------------------------------------------------------- the clock

    private void Wait()
    {
        _clock.Interval = TimeSpan.FromSeconds(60.5 - Words.Now.Second);
        _clock.Start();
    }

    /// <summary>Every minute. When the last lesson is over or a new day begins the server says what is next.</summary>
    internal void Tick()
    {
        Wait();
        if (_home is not { } home) return;
        if (home.Today != Words.Today || home.IsToday && Coming(home).Count == 0) _ = LoadAsync();
        else ShowNow(home);
    }

    /// <summary>The lessons of the shown day that are not over.</summary>
    private static List<Slot> Coming(Home home) => [.. (home.Day?.Lessons ?? []).Where(slot => slot.TakesPlace && (slot.Date > Words.Today || slot.End > TimeOnly.FromDateTime(Words.Now)))];

    // ---------------------------------------------------------------------------------------- the page

    private void Show(Home home)
    {
        _home = home;
        Frame.Title = Words.LongDay(home.Today);
        var page = new StackPanel { Spacing = 16, Margin = new Thickness(0, 0, 16, 8) };
        if (home.NextTerm is { } term) page.Children.Add(NextTerm(term));
        var (left, right) = (new StackPanel { Spacing = 16 }, new StackPanel { Spacing = 16 });
        // They were in the page before.
        foreach (var part in new[] { _now, _lessons }) (part.Parent as Panel)?.Children.Remove(part);
        page.Children.Add(_now);
        if (Study.Has("timetable")) left.Children.Add(_lessons);
        if (Study.Has("homework")) left.Children.Add(Homework(home));
        if (Study.Has("cards") && home.CardsDue > 0) right.Children.Add(Cards(home.CardsDue));
        if (home is { AskDaysOff: true, HasLessons: true }) right.Children.Add(DaysOff());
        if (home.Exams.Count + home.Deadlines.Count > 0)
            right.Children.Add(Rows.Card("clipboard", Words.Exams, [.. home.Deadlines.Select(Deadline), .. home.Exams.Select(exam => Rows.Exam(exam, () => Open(Place.Exams, () => new ExamPage(Window, exam.Id, ToToday))))], All(Place.Exams)));
        if (Lines(home.Soon, due => due > DueDay(home)) is { Count: > 0 } later) right.Children.Add(Rows.Card("list-checks", Words.Pick(T("Weitere Hausaufgaben", "More homework"), T("Weitere Aufgaben", "More assignments")), later.Select(item => Line(item, true))));
        if (Study.Has("calendar"))
            right.Children.Add(Rows.Card("calendar-days", T("Demnächst", "Coming up"), home.Events.Count == 0 ? [Rows.Nothing(T("In den nächsten Tagen steht nichts an.", "Nothing in the next days."))]
                : home.Events.Select(item => Rows.Event(item, home.Today, () => Open(Place.Calendar, () => new EventPage(Window, item.EventId, item.Date, ToToday)), showsDay: true)), Ui.Link(T("Kalender", "Calendar"), () => Window.Go(Place.Calendar))));
        page.Children.Add(new SideBySide(left, right, 640, 0.52, 16));
        ShowNow(home);
        _scroll.Content = page;
        if (!home.HasLessons && !Study.IsUniversity && Study.Has("timetable")) _ = ShowAsync(Study.Periods(), periods =>
        {
            if (_needsTimes == (periods.Count == 0)) return;
            _needsTimes = periods.Count == 0;
            _lessons.Content = Lessons(home);
        });
    }

    private Button All(Place place) => Ui.Link(T("Alle", "All"), () => Window.Go(place));

    private void ShowNow(Home home)
    {
        var coming = Study.Has("timetable") ? Coming(home) : [];
        var tiles = coming.Take(home.Free is null ? 2 : 1).Select((slot, at) => (Control)new LessonTile(slot, at == 0, () => Open(slot))).ToList();
        if (home.Free is { } free) tiles.Insert(0, FreeTile(free));
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions(tiles.Count > 1 ? "52*,16,48*" : "*") };
        for (var at = 0; at < tiles.Count; at++) row.Children.Add(tiles[at].Cell(0, at * 2));
        (_now.Content, _now.IsVisible) = (row, tiles.Count > 0);
        _lessons.Content = Lessons(home);
    }

    private static Border FreeTile(string name)
    {
        var words = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0), Children = { Ui.Text(T("Heute ist frei", "Free today"), "MatText.Muted", wraps: false), Ui.Text(name, wraps: false).Use(TextBlock.FontSizeProperty, "Mat.FontSize2xl") } };
        ((TextBlock)words.Children[1]).FontWeight = FontWeight.SemiBold;
        return new Border { Padding = new Thickness(22, 18), MinHeight = 120, Child = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { Ui.Glyph("sun", "Mat.AccentText", 40), words.Cell(0, 1) } } }
            .Use(Border.BackgroundProperty, "Mat.AccentSoft").Use(Border.CornerRadiusProperty, "Mat.RadiusLg");
    }

    // ---------------------------------------------------------------------------------------- the lessons

    private Border Lessons(Home home)
    {
        if (home is { HasLessons: false, NextTerm: null })
        {
            var add = _needsTimes ? Ui.Button("clock", T("Stundenzeiten eintragen", "Enter the lesson times"), () => Open(Place.Timetable, () => new PeriodsPage(Window, ToToday)), isPrimary: true)
                : Ui.Button("plus", Words.Pick(T("Stunde eintragen", "Add a lesson"), T("Veranstaltung eintragen", "Add a class")), () => Open(Place.Timetable, () => new LessonPage(Window, null, Words.Today, null, ToToday)), isPrimary: true);
            return Ui.Card(new MatEmptyState("grid", T("Dein Stundenplan ist noch leer", "Your timetable is empty"), _needsTimes ? T("Trag erst die Stundenzeiten ein, dann die Stunden.", "Enter the lesson times first, then the lessons.")
                : Words.Pick(T("Trag deine erste Stunde ein.", "Add your first lesson."), T("Trag deine erste Veranstaltung ein.", "Add your first class.")), add));
        }
        var end = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        if (home.Day is { } other && !home.IsToday && other.Date.DayNumber - Words.Today.DayNumber == 1) end.Children.Add(new MatStatePill(T("Morgen", "Tomorrow"), "calendar", MatTone.Accent));
        if (home.Day?.Week is { } week) end.Children.Add(new MatStatePill(F("Woche {0}", "Week {0}", week), "repeat", MatTone.Muted));
        end.Children.Add(Ui.Link(T("Stundenplan", "Timetable"), () =>
        {
            Window.Memory.TimetableDay = home.Day?.Date ?? Words.Today;
            Window.Go(Place.Timetable);
        }));
        return Rows.Card("grid", home.Day is null || home.IsToday ? T("Heute", "Today") : Words.ShortDay(home.Day.Date), home.Day is { } day ? day.Lessons.Select(slot => Lesson(slot, home.IsToday))
            : [Rows.Nothing(Words.Pick(T("In den nächsten Wochen ist kein Unterricht.", "No lessons in the next weeks."), T("In den nächsten Wochen ist keine Veranstaltung.", "No classes in the next weeks.")))], end);
    }

    /// <summary>A lesson with its times in front; the one that runs is tinted, those that are over are quiet.</summary>
    private Control Lesson(Slot slot, bool isToday)
    {
        var now = TimeOnly.FromDateTime(Words.Now);
        var (isOver, isNow) = (isToday && slot.End <= now, isToday && slot.TakesPlace && slot.Start <= now && now < slot.End);
        var times = new StackPanel { Width = 58, Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(Words.Time(slot.Start), wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text"), Ui.Text(Words.Time(slot.End), "MatText.Muted", wraps: false) } };
        ((TextBlock)times.Children[0]).FontWeight = FontWeight.SemiBold;
        List<string> details = [.. new[] { slot.Kind == LessonKind.Lesson ? null : Words.Of(slot.Kind), slot.Room, slot.Teacher, slot.Note }.OfType<string>().Where(text => text.Length > 0)];
        var words = new StackPanel { Margin = new Thickness(12, 0), Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        var name = Ui.Text(slot.Subject.Name, wraps: false).Use(TextBlock.ForegroundProperty, slot.TakesPlace ? "Mat.Text" : "Mat.TextFaint");
        name.FontWeight = isNow ? FontWeight.SemiBold : FontWeight.Medium;
        if (!slot.TakesPlace) name.TextDecorations = TextDecorations.Strikethrough;
        words.Children.Add(name);
        if (details.Count > 0)
        {
            var below = Ui.Text("", "MatText.Muted", wraps: false);
            below.Inlines = [];
            foreach (var text in details)
            {
                if (below.Inlines.Count > 0) below.Inlines.Add(new Run(" · "));
                var run = new Run(text);
                if (slot.RoomChanged && text == slot.Room || slot.TeacherChanged && text == slot.Teacher) run.Bind(TextElement.ForegroundProperty, below.GetResourceObservable("Mat.WarningText"));
                below.Inlines.Add(run);
            }
            words.Children.Add(below);
        }
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), Opacity = isOver ? 0.55 : 1,
            Children = { times, new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = Ui.Colour(slot.Subject.Color) }.Cell(0, 1), words.Cell(0, 2) }
        };
        if (Rows.StateOf(slot) is { } state) { state.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(state.Cell(0, 3)); }
        var line = Rows.Press(row, $"{Words.Times(slot.Start, slot.End)} {slot.Subject.Name}{string.Concat(details.Select(text => ", " + text))}", () => Open(slot));
        return isNow ? new Border { Child = line }.Use(Border.BackgroundProperty, "Mat.AccentSoft").Use(Border.CornerRadiusProperty, "Mat.Radius") : line;
    }

    // ---------------------------------------------------------------------------------------- what is due

    /// <summary>The day the open homework is for: the shown one, without lessons tomorrow.</summary>
    private static DateOnly DueDay(Home home) => home.Day?.Date ?? home.Today.AddDays(1);

    private List<Homework> Lines(IEnumerable<Homework> open, Func<DateOnly, bool> belongs) =>
        [.. open.Where(item => !_checked.ContainsKey(item.Id)).Concat(_checked.Values.Where(item => item.Due is { } due && belongs(due))).OrderBy(item => item.Due).ThenBy(item => item.DueTime).ThenByDescending(item => item.Id)];

    private Border Homework(Home home)
    {
        var due = DueDay(home);
        var lines = Lines(home.ForDay, day => day <= due);
        return Rows.Card("check-square", $"{Words.Homework} · {Words.Day(due)}", lines.Count == 0 ? [Rows.Nothing(T("Nichts offen.", "Nothing open."))] : lines.Select(item => Line(item, item.Due != due)), All(Place.Homework));
    }

    private Control Line(Homework item, bool showsDue) => Rows.Homework(item, done => Run(async () =>
    {
        var now = await Study.CheckHomeworkAsync(item.Id, done, Left);
        if (now.Done) _checked[item.Id] = now;
        else _checked.Remove(item.Id);
        await LoadAsync();
    }), () => Open(Place.Homework, () => new HomeworkView(Window, item.Id, ToToday)), showsDue);

    private Control Deadline(Deadline item) => Rows.Line(item.Subject?.Color, item.Title, item.Kind == DeadlineKind.Register ? F("Anmelden bis {0}", "Register by {0}", Words.ShortDay(item.Date)) : F("Abmelden bis {0}", "Withdraw by {0}", Words.ShortDay(item.Date)),
        () => Open(Place.Exams, () => new ExamPage(Window, item.Exam, ToToday)), new MatStatePill(Words.Until(item.Date), "bell", item.Date.DayNumber - Words.Today.DayNumber <= 3 ? MatTone.Warning : MatTone.Muted));

    private Border Cards(int due) => Hint("layers", due == 1 ? T("1 Karte ist fällig", "1 card is due") : F("{0} Karten sind fällig", "{0} cards are due", due), null,
        Ui.Button("play", T("Lernen", "Learn"), () => Open(Place.Cards, () => new LearnPage(Window, null, ToToday)), isPrimary: true));

    // ---------------------------------------------------------------------------------------- hints

    private Border DaysOff() => Hint("sun", Words.Pick(T("Ferien und freie Tage", "Holidays and days off"), T("Feiertage und freie Tage", "Public holidays and days off")), Words.Pick(T("Dann ist in den Ferien nichts fällig.", "Then no homework is due in the holidays."), T("Dann ist an freien Tagen nichts fällig.", "Then no assignment is due on a day off.")),
        Ui.Button("plus", T("Eintragen", "Add"), () => Open(Place.Subjects, () => new FreeDaysForm(Window, null, ToToday))));

    private Border NextTerm(TermHint term) => Hint("calendar-days", term.Name, Words.Pick(T("Fächer und Stundenplan werden übernommen.", "Subjects and timetable are taken over."), T("Danach trägst du die neuen Module ein.", "Then add your new modules.")),
        Ui.Button("check", Words.Pick(T("Übernehmen", "Take over"), T("Semester anlegen", "Add semester")), () => Run(async () =>
        {
            var made = await Study.NextTermAsync(Left);
            await LoadAsync();
            Frame.Message.Show(F("„{0}“ ist angelegt.", "“{0}” is ready.", made.Name), MatInfoSeverity.Success);
        }), isPrimary: true));

    private static Border Hint(string icon, string title, string? text, Button button)
    {
        var words = new StackPanel { Margin = new Thickness(14, 0), Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(title).Use(TextBlock.ForegroundProperty, "Mat.Text") } };
        ((TextBlock)words.Children[0]).FontWeight = FontWeight.SemiBold;
        if (text is not null) words.Children.Add(Ui.Text(text, "MatText.Muted"));
        return Ui.Card(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { Ui.Glyph(icon, "Mat.AccentText", 24), words.Cell(0, 1), button.Cell(0, 2) } }, 16);
    }
}

/// <summary>The lesson that runs or comes next, large and in the colour of its subject; the one after it beside it on a quiet card.</summary>
internal sealed class LessonTile : Button
{
    public LessonTile(Slot slot, bool isFirst, Action open)
    {
        var (now, isToday) = (TimeOnly.FromDateTime(Words.Now), slot.Date == Words.Today);
        var isNow = isToday && slot.Start <= now;
        var label = isNow ? T("Jetzt", "Now") : !isFirst ? T("Danach", "Then") : isToday ? T("Als Nächstes", "Next") : Words.Day(slot.Date);
        var wait = !isToday ? "" : isNow ? F("noch {0}", "{0} left", Span(slot.End - now)) : F("in {0}", "in {0}", Span(slot.Start - now));
        var details = string.Join(" · ", new[] { isNow ? F("bis {0}", "until {0}", Words.Time(slot.End)) : Words.Times(slot.Start, slot.End), slot.Room, slot.Teacher }.Where(text => text is { Length: > 0 }));

        TextBlock Line(string text, string size, FontWeight weight, double opacity = 1)
        {
            var line = Ui.Text(text, wraps: false).Use(TextBlock.FontSizeProperty, size);
            (line.FontWeight, line.VerticalAlignment) = (weight, VerticalAlignment.Center);
            if (isFirst) (line.Foreground, line.Opacity) = (Brushes.White, opacity);
            else line.Use(TextBlock.ForegroundProperty, opacity < 1 ? "Mat.TextMuted" : "Mat.Text");
            return line;
        }
        var column = new StackPanel
        {
            Spacing = 5,
            Children = { new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { Line(label, "Mat.FontSize", FontWeight.SemiBold, 0.9), Line(wait, "Mat.FontSize", FontWeight.SemiBold, isNow ? 1 : 0.9).Cell(0, 1) } }, Line(slot.Subject.Name, isFirst ? "Mat.FontSize3xl" : "Mat.FontSize2xl", FontWeight.Bold), Line(details, "Mat.FontSize", FontWeight.Normal, 0.9) }
        };
        if (slot.Note is { Length: > 0 } note) column.Children.Add(Line(note, "Mat.FontSize", FontWeight.Normal, 0.9));
        if (isNow)
        {
            var (done, all) = ((now - slot.Start).TotalMinutes, (slot.End - slot.Start).TotalMinutes);
            var bar = new Grid { ColumnDefinitions = [new ColumnDefinition(done, GridUnitType.Star), new ColumnDefinition(all - done, GridUnitType.Star)], Height = 6, Margin = new Thickness(0, 7, 0, 0) };
            var behind = new Border { CornerRadius = new CornerRadius(3), Background = Brushes.White, Opacity = 0.3 }.Cell(0, 0);
            Grid.SetColumnSpan(behind, 2);
            bar.Children.AddRange([behind, new Border { CornerRadius = new CornerRadius(3), Background = Brushes.White }.Cell(0, 0)]);
            column.Children.Add(bar);
        }
        var frame = new Border { Child = column, Padding = new Thickness(20, 16), BorderThickness = new Thickness(isFirst ? 0 : 1), MinHeight = 120 }.Use(Border.CornerRadiusProperty, "Mat.RadiusLg");
        if (isFirst) frame.Background = Ui.Colour(slot.Subject.Color);
        else frame.Use(Border.BackgroundProperty, "Mat.Surface").Use(Border.BorderBrushProperty, "Mat.Border");
        (Template, Cursor) = (new FuncControlTemplate<LessonTile>((_, _) => frame), new Cursor(StandardCursorType.Hand));
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch);
        this.Named(string.Join(", ", new[] { label, slot.Subject.Name, details, wait }.Where(text => text.Length > 0)));
        PointerEntered += (_, _) => frame.Opacity = 0.93;
        PointerExited += (_, _) => frame.Opacity = 1;
        Click += (_, _) => open();
    }

    /// <summary>"15 min", "1 h 20 min".</summary>
    private static string Span(TimeSpan span)
    {
        var minutes = (int)Math.Ceiling(span.TotalMinutes);
        return minutes < 60 ? F("{0} Min.", "{0} min", minutes) : minutes % 60 == 0 ? F("{0} Std.", "{0} h", minutes / 60) : F("{0} Std. {1} Min.", "{0} h {1} min", minutes / 60, minutes % 60);
    }
}
