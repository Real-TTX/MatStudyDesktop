using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>An event: a new one, or one that is changed; whoever only looks reads it here.</summary>
internal sealed class EventPage : Page
{
    private static readonly int[] Reminders = [0, 10, 30, 60, 120, 1440, 2880, 10080];
    private readonly long? _id;
    private readonly Action _back;
    private readonly DateOnly _day;
    private bool _isShown;

    /// <summary>A new one.</summary>
    public EventPage(MainWindow window, DateOnly day, Action back) : base(window, T("Neuer Termin", "New event")) => (_day, _back) = (day, back);

    /// <param name="date">Of a series: the time that was opened.</param>
    public EventPage(MainWindow window, long id, DateOnly date, Action back) : base(window, T("Termin", "Event"))
    {
        (_id, _day, _back) = (id, date, back);
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    // Once it is shown it belongs to whoever types in it.
    public override Task LoadAsync() => _isShown ? Task.CompletedTask : TryAsync(async () =>
    {
        var item = _id is { } id ? await KnownAsync(Study.Event(id)) : null;
        if (item is { CanEdit: false }) { Read(item); return; }
        var subjects = await KnownAsync(Study.Subjects());
        if (_isShown) return;
        _isShown = true;
        Edit(item, subjects);
    }, isAsking: _id is null);

    /// <summary>The first and the last day of the time that was opened.</summary>
    private (DateOnly First, DateOnly Last) DaysOf(EventDetail item)
    {
        var first = item.Rule is null ? item.Start : _day;
        return (first, first.AddDays(item.End.DayNumber - item.Start.DayNumber));
    }

    private void Read(EventDetail item)
    {
        var (first, last) = DaysOf(item);
        static string At(DateOnly day, TimeOnly? time) => time is { } at ? $"{Words.LongDay(day)}, {Words.Time(at)}" : Words.LongDay(day);
        List<MatFact> facts = [new(T("Wann", "When"), first == last ? At(first, item.StartTime) + (item.EndTime is { } end && end != item.StartTime ? " – " + Words.Time(end) : "") : $"{At(first, item.StartTime)} – {At(last, item.EndTime)}")];
        if (item.RuleText is { Length: > 0 } rule) facts.Add(new MatFact(T("Wiederholen", "Repeat"), rule));
        if (item.Location is { Length: > 0 } place) facts.Add(new MatFact(T("Wo", "Where"), place));
        if (item.Subject is { } subject) facts.Add(new MatFact(Words.Subject, subject.Name));
        if (item.Reminder is not null) facts.Add(new MatFact(T("Erinnerung", "Reminder"), Words.Reminder(item.Reminder)));
        if (item.Shared is { } shared) facts.Add(new MatFact(T("Gruppe", "Group"), F("{0}, von {1}", "{0}, by {1}", shared.GroupName, shared.Name)));
        if (item.Notes is { Length: > 0 } notes) facts.Add(new MatFact(T("Notizen", "Notes"), notes));
        Frame.Title = item.Title;
        var card = Ui.Card(new MatFacts { LabelWidth = 120, Facts = facts });
        card.VerticalAlignment = VerticalAlignment.Top;
        Frame.Body = MatPage.FormBody(card, 680);
        Frame.SetFooter(new MatActionBar { Children = { Back(_back) } }, item.Shared is { CanUnshare: true } group ? Unshare(item.Id, group) : null);
    }

    private Button Unshare(long id, SharedBy group) => Delete(T("Aus der Gruppe nehmen", "Remove from the group"), F("In „{0}“ sieht ihn dann niemand mehr.", "Nobody sees it in “{0}” any more.", group.GroupName), () => Study.UnshareEventAsync(id, Left), _back, T("Herausnehmen", "Remove"));

    private void Edit(EventDetail? item, List<Subject> subjects)
    {
        var (first, last) = item is null ? (_day, _day) : DaysOf(item);
        var hour = _day == Words.Today ? Math.Min(Words.Now.Hour + 1, 22) : 15;
        var title = new TextBox { Text = item?.Title ?? "", MaxLength = 200 };
        var isAllDay = new ToggleSwitch { IsChecked = item is { StartTime: null } };
        var start = new MatDateField(T("Beginn", "Start"));
        var end = new MatDateField(T("Ende", "End"));
        start.Show(first);
        end.Show(last);
        var startTime = new TimeField(T("Beginn, Uhrzeit", "Start, time"), item is null ? new TimeOnly(hour, 0) : item.StartTime ?? new TimeOnly(15, 0));
        var endTime = new TimeField(T("Ende, Uhrzeit", "End, time"), item is null ? new TimeOnly(hour + 1, 0) : item.StartTime is null ? new TimeOnly(16, 0) : item.EndTime);
        var place = new TextBox { Text = item?.Location ?? "", MaxLength = 200 };
        var notes = new TextBox { Text = item?.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 84, MaxLength = 4000 };
        var rule = new RuleField(item?.Rule, first);
        var reminder = new Choice<int?>(T("Erinnerung", "Reminder"), Reminders.Append(item?.Reminder ?? 0).Distinct().Order().Select(minutes => ((int?)minutes, Words.Reminder(minutes))).Prepend((null, Words.Reminder(null))), item is null ? 60 : item.Reminder);
        // The subject of another term is none of the list, and stays.
        List<(long?, string)> choices = [(null, T("Keins", "None")), .. subjects.Select(subject => ((long?)subject.Id, subject.Name))];
        if (item?.Subject is { Id: var chosen } known && subjects.TrueForAll(subject => subject.Id != chosen)) choices.Add((chosen, known.Name));
        var about = new Choice<long?>(Words.Subject, choices, item?.Subject?.Id);
        var group = Controls.Choices.Group(Study, item?.Shared?.Group);
        var isSeries = item?.Rule is not null;
        var scope = new Choice<SeriesScope>(T("Gilt für", "Applies to"),
            [(SeriesScope.One, T("Nur diesen Termin", "Only this event")), (SeriesScope.Following, T("Diesen und alle folgenden", "This and the following")), (SeriesScope.All, T("Die ganze Serie", "All of the series"))], SeriesScope.One);

        static StackPanel When(MatDateField day, TimeField time) => new() { Orientation = Orientation.Horizontal, Spacing = 10, Children = { day, time } };
        var form = new StackPanel { Spacing = 16, Children = { Fields.Add("title", T("Was?", "What?"), title) } };
        if (isSeries) form.Children.Add(Fields.Add("scope", T("Gilt für", "Applies to"), scope));
        form.Children.Add(MatFormFields.Pair(Fields.Add("start", T("Beginn", "Start"), When(start, startTime)), Fields.Add("end", T("Ende", "End"), When(end, endTime))));
        form.Children.Add(MatFormFields.SwitchRow(T("Ganztägig", "All day"), null, isAllDay, isLast: true));
        form.Children.Add(rule);
        form.Children.Add(MatFormFields.Pair(Fields.Add("location", T("Wo?", "Where?"), place), Fields.Add("reminder", T("Erinnerung", "Reminder"), reminder)));
        var hasGroups = group.ItemCount > 1;
        var subjectField = Fields.Add("subject", Words.Subject, about);
        form.Children.Add(hasGroups ? MatFormFields.Pair(subjectField, Fields.Add("group", T("Teilen mit", "Share with"), group)) : subjectField);
        form.Children.Add(Fields.Add("notes", T("Notizen", "Notes"), notes));

        void Show()
        {
            (startTime.IsVisible, endTime.IsVisible) = (isAllDay.IsChecked != true, isAllDay.IsChecked != true);
            rule.IsVisible = !isSeries || scope.Chosen != SeriesScope.One;
        }
        isAllDay.IsCheckedChanged += (_, _) => Show();
        scope.SelectionChanged += (_, _) => Show();
        // The event keeps its length.
        var before = first;
        start.Chosen += day =>
        {
            if (day is not { } to) return;
            end.Show((end.Value ?? to).AddDays(to.DayNumber - before.DayNumber));
            before = to;
            rule.Starts(to);
        };
        var beforeTime = startTime.Time;
        startTime.LostFocus += (_, _) =>
        {
            if (startTime.Time is { } to && beforeTime is { } from && endTime.Time is { } till && to != from && start.Value == end.Value)
            {
                var length = till - from;
                endTime.Text = Words.Time(to.ToTimeSpan() + length < TimeSpan.FromDays(1) ? to.Add(length) : new TimeOnly(23, 59));
            }
            beforeTime = startTime.Time ?? beforeTime;
        };
        Show();

        async Task SaveAsync()
        {
            var isTimed = isAllDay.IsChecked != true;
            if (isTimed && startTime.Time is null) throw new FormException("start", T("Gib eine Uhrzeit ein, zum Beispiel 17:00.", "Enter a time, for example 17:00."));
            if (isTimed && !endTime.IsValid) throw new FormException("end", T("Gib eine Uhrzeit ein, zum Beispiel 18:30.", "Enter a time, for example 18:30."));
            var input = new EventInput(title.Text ?? "", start.Value ?? first, isTimed ? startTime.Time : null, end.Value, isTimed ? endTime.Time : null, place.Text ?? "", notes.Text ?? "", rule.Text, about.Chosen, group.Chosen, reminder.Chosen);
            if (item is null) await Study.AddEventAsync(input, Left);
            else await Study.SaveEventAsync(item.Id, input, _day, isSeries ? scope.Chosen : SeriesScope.All, Left);
            Window.Memory.CalendarDay = input.Start;
        }

        Frame.Title = item is null ? T("Neuer Termin", "New event") : T("Termin bearbeiten", "Edit event");
        Frame.Body = MatPage.FormBody(form);
        Frame.SetFooter(MatPage.FormActions(Save(SaveAsync, _back), Back(_back), item is null ? null : Delete(T("Termin löschen", "Delete event"),
            isSeries ? T("Gelöscht wird, was oben unter „Gilt für“ gewählt ist.", "What is chosen above under “Applies to” is deleted.") : item.Shared is null ? T("Er ist dann weg.", "It is gone then.") : T("Er verschwindet bei allen.", "It disappears for everybody."),
            () => Study.DeleteEventAsync(item.Id, _day, isSeries ? scope.Chosen : SeriesScope.All, Left), _back)));
        if (item is null) Ui.Post(() => title.Focus());
    }
}
