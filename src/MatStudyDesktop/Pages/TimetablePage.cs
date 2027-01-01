using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>The week as it really is: lessons, what is different, days off.</summary>
internal sealed class TimetablePage : Page
{
    private readonly ContentControl _week = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly TextBlock _dates = new() { VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold, Margin = new Thickness(10, 0, 4, 0) };
    private readonly ContentControl _letter = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _ways;
    private readonly Button _today, _add;
    private List<Period>? _periods;
    private List<Lesson>? _lessons;
    private List<PlanDay>? _days;

    public TimetablePage(MainWindow window) : base(window, T("Stundenplan", "Timetable"))
    {
        _today = Ui.Button("calendar-today", T("Heute", "Today"), () => Turn(Words.Today));
        _ways = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { Ui.Icon("chevron-left", T("Vorherige Woche", "Previous week"), () => Turn(Monday.AddDays(-7))), _today, Ui.Icon("chevron-right", T("Nächste Woche", "Next week"), () => Turn(Monday.AddDays(7))), _dates, _letter }
        };
        _add = Ui.Button("plus", LessonWords.Add, New, isPrimary: true);
        var more = Ui.Icon("more-vertical", T("Mehr", "More"), () => { });
        more.Flyout = new MatFreshMenu(More) { Placement = PlacementMode.BottomEdgeAlignedRight };
        Frame.AddHeaderButton(_add);
        Frame.AddHeaderButton(more);
        Frame.Body = _week;
    }

    private DateOnly Day
    {
        get => Window.Memory.TimetableDay;
        set => Window.Memory.TimetableDay = value;
    }

    private DateOnly Monday => Words.Monday(Day);
    /// <summary>The first and the last day with lessons.</summary>
    private (DateOnly From, DateOnly To) Lectures => (Term.LecturesFrom ?? Term.Start, Term.LecturesTo ?? Term.End);
    /// <summary>For tests.</summary>
    internal WeekGrid? Grid => _week.Content as WeekGrid;

    public override void New()
    {
        // In this week it begins with today, in another one with its Monday.
        var day = Monday == Words.Monday(Words.Today) ? Words.Today : Monday;
        Add(day, null);
    }

    private void Back() => Window.Go(Place.Timetable);
    private void Add(DateOnly day, TimeOnly? start) => Window.Open(Place.Timetable, () => new LessonPage(Window, null, day, start, Back));
    private void Times() => Window.Open(Place.Timetable, () => new PeriodsPage(Window, Back));

    private IEnumerable<Control> More()
    {
        yield return Ui.MenuItem("plus", LessonWords.Extra, () => Window.Open(Place.Timetable, () => new ExtraLessonPage(Window, Day, null, Back)));
        yield return Ui.MenuItem("clock", LessonWords.Times, Times);
        if (Study.Has("setup")) yield return Ui.MenuItem("sun", T("Freie Tage", "Days off"), () => Window.Open(Place.Timetable, () => new FreeDaysPage(Window, Back)));
        yield return new Separator();
        yield return Ui.MenuItem("external", T("Im Browser importieren", "Import in the browser"), () => OpenPage(ImportPage));
    }

    /// <summary>A file is only read there.</summary>
    private string ImportPage => Window.Core.Settings.Read() is { Host: StudyHost.Cloud } cloud ? cloud.Server.TrimEnd('/') + "/Study/Import" : Window.Core.Settings.Read().Server.TrimEnd('/') + "/Import";
    /// <summary>A test looks at the address instead.</summary>
    internal static Action<string> OpenPage { get; set; } = Ui.OpenPage;

    public override async Task LoadAsync()
    {
        // Before the lessons begin and after they have ended it opens where they are.
        if (Day == Words.Today) Day = Day < Lectures.From ? Lectures.From : Day > Lectures.To ? Lectures.To : Day;
        var monday = Monday;
        await Task.WhenAll(
            ShowAsync(Study.Periods(), periods => { _periods = periods; Draw(); }),
            ShowAsync(Study.Lessons(), lessons => { _lessons = lessons; Draw(); }),
            // Somebody may have gone on to another week meanwhile.
            ShowAsync(Study.Timetable(monday, monday.AddDays(6)), days => { if (monday == Monday) { _days = days; Draw(); } }));
        if (monday != Monday || Left.IsCancellationRequested || _periods is not null && _lessons is not null && _days is not null) return;
        _week.Content = new MatEmptyState("calendar", T("Diese Woche fehlt", "This week is missing"), T("Sie ließ sich nicht laden.", "It could not be loaded."), Ui.Button("refresh", T("Noch einmal", "Try again"), () => _ = LoadAsync()));
    }

    private void Turn(DateOnly day)
    {
        Day = day;
        _days = null;
        Head(Monday.AddDays(4), null);
        _ = LoadAsync();
    }

    private void Draw()
    {
        if (_periods is not { } periods || _lessons is not { } lessons || _days is not { Count: > 0 } days) return;
        var shown = WeekGrid.Shown(days);
        // On a weekend without lessons the next ones are on Monday.
        if (Day == Words.Today && Day >= Monday.AddDays(5) && shown.Count == 5 && Monday.AddDays(7) <= Lectures.To) { Turn(Monday.AddDays(7)); return; }
        var isEmpty = lessons.Count == 0 && days.All(day => day.Lessons.Count == 0);
        Frame.SetToolbar(isEmpty ? null : _ways);
        _add.IsVisible = !isEmpty;
        Head(shown[^1].Date, days.Select(day => day.Week).FirstOrDefault(week => week is not null));
        if (isEmpty) Frame.Subtitle = null;
        _week.Content = !isEmpty ? new WeekGrid(days, periods, slot => Window.Open(Place.Timetable, () => new SlotPage(Window, slot, Back)), (day, start) => Add(day, start), day => day >= Lectures.From && day <= Lectures.To)
            : new MatEmptyState("grid", Words.Pick(T("Noch kein Stundenplan", "No timetable yet"), T("Noch keine Veranstaltungen", "No classes yet")),
                periods.Count == 0 && !Words.IsUniversity ? T("Trag erst die Stundenzeiten ein, dann die Stunden.", "Enter the lesson times first, then the lessons.") : Words.Pick(T("Trag deine erste Stunde ein.", "Enter your first lesson."), T("Trag deine erste Veranstaltung ein.", "Enter your first class.")),
                periods.Count == 0 && !Words.IsUniversity ? Ui.Button("clock", LessonWords.Times, Times, isPrimary: true) : Ui.Button("plus", LessonWords.Add, New, isPrimary: true));
    }

    /// <summary>Which week it is, its letter, and whether there are lessons in it at all.</summary>
    private void Head(DateOnly last, string? letter)
    {
        _dates.Text = $"{Words.Brief(Monday)} – {Words.Brief(last)}" + (last.Year == Words.Today.Year ? "" : " " + last.Year.ToString(Culture));
        _letter.Content = letter is null ? null : new MatStatePill(F("Woche {0}", "Week {0}", letter), "repeat", MatTone.Accent);
        _today.IsVisible = Words.Today >= Lectures.From && Words.Today <= Lectures.To;
        Frame.Subtitle = last >= Lectures.From && Monday <= Lectures.To ? null : LessonWords.Outside(Lectures.From, Lectures.To);
    }
}
