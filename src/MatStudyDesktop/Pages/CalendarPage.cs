using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Dialogs;

namespace MatStudyDesktop.Pages;

/// <summary>A month with what is on its days, and beside it everything of the chosen day.</summary>
internal sealed class CalendarPage : Page
{
    private readonly ContentControl _month = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly ScrollViewer _day = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Border _side;
    private List<CalendarEntry> _entries = [];

    public CalendarPage(MainWindow window) : base(window, "")
    {
        var show = new Choice<CalendarShow>(T("Was?", "What?"), [(CalendarShow.All, T("Alles", "Everything")), (CalendarShow.Exams, Words.Exams), (CalendarShow.Homework, Words.Homework), (CalendarShow.Events, T("Termine", "Events"))], window.Memory.CalendarShow) { MinWidth = 150, Margin = new Thickness(10, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        show.SelectionChanged += (_, _) =>
        {
            window.Memory.CalendarShow = show.Chosen;
            _ = LoadAsync();
        };
        Frame.SetToolbar(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children =
            {
                Ui.Icon("chevron-left", T("Vorheriger Monat", "Previous month"), () => Move(-1)), Ui.Button("calendar-today", T("Heute", "Today"), () => Turn(Words.Today)),
                Ui.Icon("chevron-right", T("Nächster Monat", "Next month"), () => Move(1)), show
            }
        });
        Frame.AddHeaderButton(Ui.Button("link", T("Kalender-Abo", "Subscription"), () => Window.Open(Place.Calendar, () => new FeedPage(Window, ToCalendar))));
        Frame.AddHeaderButton(Ui.Button("plus", T("Neuer Termin", "New event"), New, isPrimary: true));
        _side = new Border { Width = 300, Margin = new Thickness(16, 26, 0, 2), Child = _day };
        Frame.Body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { _month, _side.Cell(0, 1) } };
        SizeChanged += (_, e) => _side.Width = e.NewSize.Width < 860 ? 230 : 300;
    }

    private DateOnly Day
    {
        get => Window.Memory.CalendarDay;
        set => Window.Memory.CalendarDay = value;
    }

    /// <summary>For tests.</summary>
    internal MonthGrid? Grid => _month.Content as MonthGrid;

    public override void New() => Add(Day);
    private void ToCalendar() => Window.Go(Place.Calendar);
    private void Add(DateOnly day) => Window.Open(Place.Calendar, () => new EventPage(Window, day, ToCalendar));

    private void Open(CalendarEntry item) => Window.Open(Place.Calendar, () => item.Kind switch
    {
        EntryKind.Exam or EntryKind.Deadline => new ExamPage(Window, item.Id, ToCalendar),
        EntryKind.Homework => new HomeworkView(Window, item.Id, ToCalendar),
        EntryKind.Free => new FreeDaysPage(Window, ToCalendar),
        _ => new EventPage(Window, item.Id, item.Date, ToCalendar)
    });

    public override Task LoadAsync()
    {
        var (month, show) = (new DateOnly(Day.Year, Day.Month, 1), Window.Memory.CalendarShow);
        Frame.Title = Words.Month(Day);
        var (from, weeks) = MonthGrid.Range(Day);
        return ShowAsync(Study.Calendar(from, from.AddDays(weeks * 7 - 1), show), entries =>
        {
            // Somebody has gone on to another month or chosen something else meanwhile.
            if (new DateOnly(Day.Year, Day.Month, 1) != month || Window.Memory.CalendarShow != show) return;
            _entries = entries;
            Draw();
        });
    }

    private void Move(int months)
    {
        var to = new DateOnly(Day.Year, Day.Month, 1).AddMonths(months);
        Turn(to.Year == Words.Today.Year && to.Month == Words.Today.Month ? Words.Today : to);
    }

    internal void Turn(DateOnly day)
    {
        var isSame = day.Year == Day.Year && day.Month == Day.Month;
        Day = day;
        if (!isSame) _entries = [];
        Draw();
        if (!isSame) _ = LoadAsync();
    }

    private void Draw()
    {
        var grid = new MonthGrid(Day, Day, _entries);
        grid.Chosen += day =>
        {
            // A day at the edge belongs to another month: the grid stays, or a second click would land elsewhere.
            Day = day;
            Frame.Title = Words.Month(day);
            DrawDay();
        };
        grid.Adding += Add;
        grid.Opening += Open;
        Frame.Title = Words.Month(Day);
        _month.Content = grid;
        DrawDay();
    }

    private void DrawDay()
    {
        var heading = Ui.Text(Words.LongDay(Day), "MatText.SectionTitle");
        heading.Margin = new Thickness(10, 0, 0, 8);
        var column = new StackPanel { Children = { heading } };
        var lines = MonthGrid.On(_entries, Day).Select(Line).ToList();
        column.Children.AddRange(lines.Count == 0 ? [Rows.Nothing(T("An diesem Tag ist nichts.", "Nothing on this day."))] : lines);
        _day.Content = column;
    }

    private Control Line(CalendarEntry item)
    {
        var kind = item.Kind switch
        {
            EntryKind.Exam => Words.Pick(T("Arbeit", "Test"), T("Prüfung", "Exam")), EntryKind.Homework => Words.Pick(T("Hausaufgabe", "Homework"), T("Aufgabe", "Assignment")), EntryKind.Deadline => T("Frist", "Deadline"), EntryKind.Free => T("Frei", "Day off"),
            _ => T("Termin", "Event")
        };
        var details = item.Time is { } time && item.Date == Day ? $"{Words.Time(time)} · {kind}" : item.End > item.Date ? F("{0} · bis {1}", "{0} · until {1}", kind, Words.Brief(item.End)) : kind;
        // Of no subject and no group: the colour it has in the month.
        return Rows.Line(item.Color ?? (item.Kind == EntryKind.Free ? null : App.Accent), item.Title, details, () => Open(item), Ui.Glyph(MonthGrid.IconOf(item.Kind), size: 15));
    }
}

/// <summary>The address under which another calendar shows what is in this one.</summary>
internal sealed class FeedPage : Page
{
    public FeedPage(MainWindow window, Action back) : base(window, T("Kalender-Abo", "Calendar subscription"), T("Zeigt alles mit Datum in einem anderen Kalender, etwa auf dem iPhone oder bei Google.", "Shows everything with a date in another calendar, for example on your iPhone or in Google."))
    {
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
        Ask();
    }

    private void Ask() => Frame.Body = MatPage.FormBody(Ui.Button("link", T("Adresse erstellen", "Create address"), () => Run(async () => Show(await Study.FeedAsync(cancellationToken: Left))), isPrimary: true).AtLeft(), 680);

    private void Show(string url)
    {
        var address = new TextBox { Text = url, IsReadOnly = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var form = new StackPanel { Spacing = 16, Children = { Fields.Add("url", T("Adresse", "Address"), address, T("Wer diese Adresse hat, kann deinen Kalender lesen, nie deine Noten.", "Whoever has this address can read your calendar, never your grades.")), Ui.Button("copy", T("Kopieren", "Copy"), () => Copy(url), isPrimary: true).AtLeft() } };
        if (Study.Has("timetable"))
        {
            // The server does not say how it is now: nothing is chosen until the person does.
            var lessons = new Choice<bool?>(T("Stundenplan", "Timetable"), [(null, T("Wie bisher", "As before")), (true, T("Mit Stundenplan", "With the timetable")), (false, T("Ohne Stundenplan", "Without the timetable"))], null);
            lessons.SelectionChanged += (_, _) => { if (lessons.Chosen is { } on) Run(() => Study.FeedAsync(on, cancellationToken: Left)); };
            form.Children.Add(Fields.Add("lessons", T("Stundenplan", "Timetable"), lessons));
        }
        form.Children.Add(new MatActionBar { Margin = new Thickness(0, 8, 0, 0), Children = { Ui.Button("refresh", T("Neue Adresse", "New address"), () => _ = RenewAsync()), Ui.Danger("x", T("Abo beenden", "End subscription"), () => _ = EndAsync()) } });
        Frame.Body = MatPage.FormBody(form, 680);
    }

    private async Task RenewAsync()
    {
        if (await ConfirmDialog.AskAsync(Window, T("Neue Adresse erstellen?", "Create a new address?"), T("Die alte geht dann nicht mehr.", "The old one stops working."), T("Neue Adresse", "New address"), isDestructive: true))
            await TryAsync(async () => Show(await Study.FeedAsync(renew: true, cancellationToken: Left)));
    }

    private async Task EndAsync()
    {
        if (!await ConfirmDialog.AskAsync(Window, T("Abo beenden?", "End the subscription?"), T("Die Adresse geht dann nicht mehr.", "The address stops working."), T("Beenden", "End"), isDestructive: true) || !await TryAsync(() => Study.EndFeedAsync(Left))) return;
        Ask();
        Frame.Message.Show(T("Das Abo ist beendet.", "The subscription has ended."), MatInfoSeverity.Success);
    }
}
