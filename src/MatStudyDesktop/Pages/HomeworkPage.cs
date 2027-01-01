using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>Open homework by day, and what is done.</summary>
internal sealed class HomeworkPage : WorkPage
{
    private readonly MatListToolbar _tools = new(T("Suchen", "Search"));
    private readonly ContentControl _subject = new() { IsVisible = false };
    private readonly CheckBox _showsDone;
    private readonly Button _new;
    private readonly DispatcherTimer _typing = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Dictionary<(HomeworkShow Show, int Page), List<Homework>> _pages = [];
    private int _open = 1, _done = 1;
    /// <summary>Another search is another list; what still comes for the one before is not shown.</summary>
    private int _round;

    public HomeworkPage(MainWindow window) : base(window, Words.Homework)
    {
        if (Study.Has("timetable")) Frame.AddHeaderButton(Ui.Button("list-checks", T("Ganzer Tag", "Whole day"), () => window.Open(Place.Homework, () => new HomeworkDayPage(window, Words.Today, ToList))));
        Frame.AddHeaderButton(_new = NewButton());
        _tools.SearchBox.Text = Memory.HomeworkSearch;
        _tools.AddItem(_subject);
        _showsDone = _tools.AddSwitch(T("Erledigte zeigen", "Show done"), Memory.ShowsDoneHomework);
        _showsDone.IsCheckedChanged += (_, _) =>
        {
            (Memory.ShowsDoneHomework, _done) = (_showsDone.IsChecked == true, 1);
            if (!Memory.ShowsDoneHomework) Show();
            else _ = LoadAsync(isAnew: false);
        };
        _tools.SearchBox.TextChanged += (_, _) =>
        {
            _typing.Stop();
            _typing.Start();
        };
        _typing.Tick += (_, _) =>
        {
            _typing.Stop();
            if (_tools.SearchText == Memory.HomeworkSearch) return;
            Memory.HomeworkSearch = _tools.SearchText;
            Anew();
        };
        Frame.SetToolbar(_tools);
    }

    private Memory Memory => Window.Memory;
    private bool IsFiltered => Memory.HomeworkSearch.Length > 0 || Memory.HomeworkSubject is not null;

    public override void New() => Window.Open(Place.Homework, () => new HomeworkForm(Window, null, ToList, Memory.HomeworkSubject));

    public override void Leave()
    {
        base.Leave();
        _typing.Stop();
    }

    public override async Task LoadAsync()
    {
        var filter = ShowFilterAsync(_subject, () => Memory.HomeworkSubject, subject =>
        {
            if (subject == Memory.HomeworkSubject) return;
            Memory.HomeworkSubject = subject;
            Anew();
        });
        await LoadAsync(isAnew: false);
        await filter;
    }

    private async Task LoadAsync(bool isAnew)
    {
        var round = _round;
        List<(HomeworkShow Show, int Page)> wanted = [.. Enumerable.Range(1, _open).Select(page => (HomeworkShow.Open, page))];
        if (Memory.ShowsDoneHomework) wanted.AddRange(Enumerable.Range(1, _done).Select(page => (HomeworkShow.Done, page)));
        await Task.WhenAll(wanted.Select(part => AskAsync(Study.Homework(part.Show, Memory.HomeworkSubject, Memory.HomeworkSearch, part.Page), list =>
        {
            if (round != _round) return;
            _pages[part] = list;
            Show();
        }, isAnew)));
        if (round != _round || Left.IsCancellationRequested) return;
        if (!_pages.ContainsKey((HomeworkShow.Open, 1))) Frame.Body = Missing("check-square", Words.Homework);
        else if (Memory.ShowsDoneHomework && !_pages.ContainsKey((HomeworkShow.Done, 1))) Show(withoutDone: true);
    }

    private void Anew()
    {
        _round++;
        _pages.Clear();
        (_open, _done) = (1, 1);
        _ = LoadAsync(isAnew: false);
    }

    private List<Homework> Of(HomeworkShow show, int pages) => [.. Enumerable.Range(1, pages).SelectMany(page => _pages.GetValueOrDefault((show, page)) ?? [])];

    /// <param name="withoutDone">What is done could not be loaded.</param>
    private void Show(bool withoutDone = false)
    {
        var isDoneShown = Memory.ShowsDoneHomework;
        // Not before both lists have answered, or the page jumps.
        if (!_pages.ContainsKey((HomeworkShow.Open, 1)) || isDoneShown && !withoutDone && !_pages.ContainsKey((HomeworkShow.Done, 1))) return;
        var (open, done) = (Of(HomeworkShow.Open, _open), isDoneShown ? Of(HomeworkShow.Done, _done) : []);
        // The button of the empty page is the only one then.
        _new.IsVisible = open.Count + done.Count > 0 || IsFiltered;
        if (open.Count + done.Count == 0 && !withoutDone)
        {
            Frame.Body = IsFiltered
                ? new MatEmptyState("search", T("Nichts gefunden", "Nothing found"), T("Ändere die Suche oder den Filter.", "Change the search or the filter."), Ui.Button("undo", T("Zurücksetzen", "Reset"), Reset))
                : new MatEmptyState("check-square", T("Nichts offen", "Nothing open"), Words.Pick(T("Schreib auf, was du aufhast.", "Write down what you have to do."), T("Schreib auf, was zu tun ist.", "Write down what you have to do.")), NewButton());
            return;
        }
        var groups = open.GroupBy(item => GroupOf(item.Due)).OrderBy(group => group.Key).Select(group => (group.Key, Card: Card(group.Key, [.. group]))).ToList();
        // What presses at the left, what has time at the right.
        var (soon, later) = (Column(groups.Where(group => group.Key <= DueGroup.Tomorrow).Select(group => group.Card)), Column(groups.Where(group => group.Key > DueGroup.Tomorrow).Select(group => group.Card)));
        var page = new StackPanel { Spacing = 16 };
        var isBoard = soon.Children.Count > 0 && later.Children.Count > 0;
        if (isBoard) page.Children.Add(new SideBySide(soon, later));
        else if (groups.Count > 0) page.Children.Add(soon.Children.Count > 0 ? soon : later);
        else page.Children.Add(Rows.Card("check-square", T("Offen", "Open"), [Rows.Nothing(T("Nichts offen", "Nothing open"))]));
        if (HasMore(HomeworkShow.Open, _open)) page.Children.Add(More(() => _open++));
        if (isDoneShown)
        {
            page.Children.Add(Rows.Card("check", T("Erledigt", "Done"), withoutDone ? [Rows.Nothing(T("Nicht geladen", "Not loaded"))] : done.Count == 0 ? [Rows.Nothing(T("Noch nichts hier", "Nothing here yet"))] : done.Select(item => Line(item, showsDue: true))));
            if (HasMore(HomeworkShow.Done, _done)) page.Children.Add(More(() => _done++));
        }
        Scroll(page, isBoard ? Wide : Narrow);
    }

    private bool HasMore(HomeworkShow show, int pages) => _pages.GetValueOrDefault((show, pages))?.Count == Study.PageSize;

    private Button More(Action on) => Ui.Button("chevron-down", T("Mehr laden", "Load more"), () =>
    {
        on();
        _ = LoadAsync(isAnew: false);
    }).AtLeft();

    private static StackPanel Column(IEnumerable<Control> cards)
    {
        var column = new StackPanel { Spacing = 16 };
        column.Children.AddRange(cards);
        return column;
    }

    private Control Card(DueGroup group, IReadOnlyList<Homework> items)
    {
        var (icon, title) = group switch
        {
            DueGroup.Overdue => ("alert", T("Überfällig", "Overdue")), DueGroup.Today => ("calendar-today", T("Heute", "Today")), DueGroup.Tomorrow => ("calendar", T("Morgen", "Tomorrow")), DueGroup.ThisWeek => ("calendar", T("Diese Woche", "This week")),
            DueGroup.NextWeek => ("calendar", T("Nächste Woche", "Next week")), DueGroup.Later => ("calendar", T("Später", "Later")), _ => ("clipboard", T("Ohne Datum", "No date"))
        };
        return Rows.Card(icon, title, items.Select(item => Line(item, showsDue: group is not (DueGroup.Today or DueGroup.Tomorrow))));
    }

    private Control Line(Homework item, bool showsDue) => Rows.Homework(item, done => Check(item, done), () => Window.Open(Place.Homework, () => new HomeworkView(Window, item.Id, ToList)), showsDue);

    private async void Check(Homework item, bool done)
    {
        if (await TryAsync(() => Study.CheckHomeworkAsync(item.Id, done))) await LoadAsync(isAnew: true);
        // The round has shown it already; it did not happen.
        else if (!Left.IsCancellationRequested) Show();
    }

    private void Reset()
    {
        (Memory.HomeworkSearch, Memory.HomeworkSubject) = ("", null);
        ToList();
    }

    private void ToList() => Window.Go(Place.Homework);
    private Button NewButton() => Ui.Button("plus", Words.NewHomework, New, isPrimary: true);

    private enum DueGroup { Overdue, Today, Tomorrow, ThisWeek, NextWeek, Later, None }

    private static DueGroup GroupOf(DateOnly? due)
    {
        var (today, monday) = (Words.Today, Words.Monday(Words.Today));
        return due switch
        {
            null => DueGroup.None, { } day when day < today => DueGroup.Overdue, { } day when day == today => DueGroup.Today, { } day when day == today.AddDays(1) => DueGroup.Tomorrow,
            { } day when day < monday.AddDays(7) => DueGroup.ThisWeek, { } day when day < monday.AddDays(14) => DueGroup.NextWeek, _ => DueGroup.Later
        };
    }
}
