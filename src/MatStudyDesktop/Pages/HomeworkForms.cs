using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>Homework that is new or changed.</summary>
internal sealed class HomeworkForm : WorkPage
{
    /// <summary>So many the server takes.</summary>
    private const int MostPhotos = 5;
    private enum When { Lesson, Day, None }
    private readonly Homework? _item;
    private readonly Action _back;
    private readonly long? _subject;
    private readonly DateOnly? _due;
    /// <summary>Sent twice, it is still one entry.</summary>
    private readonly Guid _key = Guid.NewGuid();

    public HomeworkForm(MainWindow window, Homework? item, Action back, long? subject = null, DateOnly? due = null) : base(window, TitleOf(item))
    {
        (_item, _back, _subject, _due) = (item, back, subject, due);
        Foot(back);
    }

    private static string TitleOf(Homework? item) => item is null ? Words.NewHomework : Words.Pick(T("Hausaufgabe bearbeiten", "Edit homework"), T("Aufgabe bearbeiten", "Edit assignment"));

    public override Task LoadAsync() => OnceAsync(async () => (Subjects: await KnownAsync(Subjects), Days: Study.Has("timetable") ? await KnownAsync(Study.Timetable(Words.Today, Words.Today.AddDays(60))) : []),
        known => Edit(known.Subjects, [.. known.Days.SelectMany(day => day.Lessons).Where(slot => slot.TakesPlace)]));

    private void Edit(List<Subject> subjects, List<Slot> lessons)
    {
        // The lesson that is on, or the last one of today: there it was given.
        var now = TimeOnly.FromDateTime(Words.Now);
        var running = lessons.LastOrDefault(slot => slot.Date == Words.Today && slot.Start <= now)?.Subject.Id;
        var subject = CommonChoices.Subject(subjects, _item is null ? _subject ?? running : _item.Subject?.Id, CommonChoices.None, _item?.Subject);
        var text = new TextBox { Text = _item?.Text ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 62, MaxLength = 500 };
        var notes = new TextBox { Text = _item?.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120, MaxHeight = 320, MaxLength = 5000 };
        var photos = new PhotoField(Window, Study, _item?.Photos ?? [], MostPhotos, "photos", Run);
        var share = ShareChoice(subjects, _item?.Shared, _item is null, subject);

        DateOnly? Next() => _item is { ForLesson: true } item && item.Subject?.Id == subject.Chosen ? item.Due : lessons.Find(slot => slot.Date > Words.Today && slot.Subject.Id == subject.Chosen)?.Date;
        When Proposed() => _due is not null || Words.IsUniversity || Next() is null ? When.Day : When.Lesson;
        var when = new Choice<When>(T("Fällig", "Due"), [(When.Lesson, Words.Pick(T("Nächste Stunde", "Next lesson"), T("Nächstes Mal", "Next class"))), (When.Day, T("An einem Datum", "On a date")), (When.None, T("Ohne Datum", "No date"))],
            _item is null ? Proposed() : _item.ForLesson ? When.Lesson : _item.Due is null ? When.None : When.Day);
        var day = new MatDateField(T("Datum", "Date"));
        day.Show(_item?.Due ?? _due);
        var time = new TimeField(T("Uhrzeit", "Time"), _item?.DueTime);
        var due = Fields.Add("due", T("Fällig", "Due"), when);
        var date = Fields.Add("date", T("Datum", "Date"), day);
        var at = Fields.Add("dueTime", T("Uhrzeit", "Time"), time);
        var dateAndTime = MatFormFields.Pair(date, at);

        void Show()
        {
            dateAndTime.IsVisible = when.Chosen == When.Day;
            due.Hint = when.Chosen != When.Lesson ? null : Next() is { } next ? Words.Day(next) : subject.Chosen is null
                ? Words.Pick(T("Wähle ein Fach oder ein Datum.", "Choose a subject or a date."), T("Wähle ein Modul oder ein Datum.", "Choose a module or a date."))
                : Words.Pick(T("Es folgt keine Stunde mehr. Wähle ein Datum.", "No lesson follows. Choose a date."), T("Es folgt kein Termin mehr. Wähle ein Datum.", "No class follows. Choose a date."));
        }
        var (isProposing, isChosen) = (false, _item is not null);
        when.SelectionChanged += (_, _) =>
        {
            isChosen |= !isProposing;
            Show();
        };
        subject.SelectionChanged += (_, _) =>
        {
            isProposing = true;
            if (!isChosen) when.Choose(Proposed());
            isProposing = false;
            Show();
        };
        Show();

        var left = new StackPanel { Spacing = 16, Children = { Fields.Add("text", T("Was ist zu tun?", "What do you have to do?"), text), MatFormFields.Pair(Fields.Add("subject", Words.Subject, subject), due), dateAndTime } };
        if (share is not null) left.Children.Add(Fields.Add("group", T("Teilen mit", "Share with"), share));
        var right = new StackPanel { Spacing = 16, Children = { Fields.Add("notes", T("Notizen", "Notes"), notes), Fields.Add("photos", T("Fotos", "Photos"), photos) } };
        photos.TakeDropsOn(Frame);
        Scroll(new SideBySide(left, right, gap: 32), Wide);

        Task SaveAsync()
        {
            if (when.Chosen == When.Day && day.Value is null) throw new FormException("date", T("Bitte ein Datum eingeben.", "Please enter a date."));
            var (on, hour) = when.Chosen == When.Day ? (day.Value, TimeOf(time, "dueTime")) : (null, null);
            return Study.SaveHomeworkAsync(_item?.Id, new HomeworkInput(text.Text ?? "", subject.Chosen, when.Chosen == When.Lesson, on, hour, notes.Text, share?.Chosen, ClientKey: _item is null ? _key : null), photos.Added, photos.Removed, Left);
        }
        // From reading it somebody came here; once it is deleted there is nothing to read.
        Frame.SetFooter(MatPage.FormActions(Save(SaveAsync, _back), Back(_back), _item is null ? null : Delete(Words.Pick(T("Hausaufgabe löschen", "Delete homework"), T("Aufgabe löschen", "Delete assignment")), DeleteQuestion(_item.Shared), () => Study.DeleteHomeworkAsync(_item.Id, Left), () => Window.Go(Place.Homework))));
        if (_item is null) Begin(text);
    }
}

/// <summary>Homework to read, with its photos.</summary>
internal sealed class HomeworkView : WorkPage
{
    private readonly long _id;
    private readonly Action _back;

    public HomeworkView(MainWindow window, long id, Action back) : base(window, Words.Pick(T("Hausaufgabe", "Homework"), T("Aufgabe", "Assignment")))
    {
        (_id, _back) = (id, back);
        Foot(back);
    }

    public override Task LoadAsync() => ShowAsync(Study.OneHomework(_id), Show);

    private void Here() => Window.Open(Place.Homework, () => new HomeworkView(Window, _id, _back));

    private void Show(Homework item)
    {
        var isLate = !item.Done && item.Due < Words.Today;
        List<MatFact?> facts = [new MatFact(Words.Subject, item.Subject?.Name ?? "–"), new MatFact(T("Fällig", "Due"), item.Due is { } due ? Words.LongDay(due) + (item.DueTime is { } at ? ", " + Words.Time(at) : "") : T("Ohne Datum", "No date")),
            new MatFact(T("Aufgegeben", "Given"), Words.LongDay(item.Given)), item.DoneAt is { } done ? new MatFact(T("Erledigt", "Done"), Words.When(done)) : null, SharedFact(item.Shared)];
        var words = new StackPanel { Spacing = 12, Children = { new SelectableTextBlock { Text = item.Text, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold }.Use(TextBlock.FontSizeProperty, "Mat.FontSizeLg") } };
        if (item.Notes is { Length: > 0 } notes) words.Children.Add(new SelectableTextBlock { Text = notes, TextWrapping = TextWrapping.Wrap });
        if (item.Done || isLate || item.Due is { } day && day.DayNumber - Words.Today.DayNumber is >= 0 and <= 1)
            words.Children.Insert(0, (item.Done ? new MatStatePill(T("Erledigt", "Done"), "check", MatTone.Success) : isLate ? new MatStatePill(T("Überfällig", "Overdue"), "alert", MatTone.Danger) : new MatStatePill(Words.Day(item.Due!.Value), "clock", MatTone.Warning)).AtLeft());
        var left = new StackPanel { Spacing = 16, Children = { Ui.Card(words) } };
        if (item.Photos.Count > 0) left.Children.Add(Pictures(item));
        Scroll(new SideBySide(left, Facts(facts), share: 0.6), Wide);

        List<Button?> more = item.CanEdit ? [Ui.Button("edit", T("Bearbeiten", "Edit"), () => Window.Open(Place.Homework, () => new HomeworkForm(Window, item, Here)))] : [];
        more.AddRange(ShareButtons(item.Shared, item.CanEdit, () => Study.UnshareHomeworkAsync(_id, Left), () => Study.HideHomeworkAsync(_id, Left), _back));
        var check = Ui.Button(item.Done ? "undo" : "check", item.Done ? T("Wieder öffnen", "Open again") : T("Erledigt", "Done"), () => Run(async () => Show(await Study.CheckHomeworkAsync(_id, !item.Done))), isPrimary: !item.Done);
        Frame.SetFooter(MatPage.FormActions(check, Back(_back), null, [.. more.OfType<Button>()]));
    }

    /// <summary>A single photo keeps its shape, several stand beside each other.</summary>
    private Control Pictures(Homework item)
    {
        var grid = new CardGrid(200);
        foreach (var (photo, at) in item.Photos.Select((photo, at) => (photo, at)))
        {
            var view = new PhotoView(Study, photo.Id, item.Photos.Count == 1 ? 1000 : 600, F("Foto {0}", "Photo {0}", at + 1));
            var open = new Button { Content = view, Padding = default, CornerRadius = new CornerRadius(8), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch }.Themed("MatButton.Ghost").Named(F("Foto {0} öffnen", "Open photo {0}", at + 1));
            open.Click += (_, _) => Window.Open(Place.Homework, () => new HomeworkPhotoPage(Window, item, at, Here));
            if (item.Photos.Count > 1)
            {
                view.Height = 220;
                grid.Children.Add(open);
                continue;
            }
            var (width, height) = (Math.Max(1d, photo.Width), Math.Max(1d, photo.Height));
            var scale = Math.Min(520 / width, 440 / height);
            (view.Width, view.Height) = (width * scale, height * scale);
            return open.AtLeft();
        }
        return grid;
    }
}

/// <summary>A photo of some homework as large as the window.</summary>
internal sealed class HomeworkPhotoPage : Page
{
    private readonly Homework _item;
    private readonly Action _back;
    private readonly ContentControl _view = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch, Focusable = true };
    private int _at;

    public HomeworkPhotoPage(MainWindow window, Homework item, int at, Action back) : base(window, item.Text.ReplaceLineEndings(" "))
    {
        (_item, _at, _back) = (item, at, back);
        if (item.Photos.Count > 1)
        {
            Frame.AddHeaderButton(Ui.Icon("chevron-left", T("Vorheriges Foto", "Previous photo"), () => Turn(-1)));
            Frame.AddHeaderButton(Ui.Icon("chevron-right", T("Nächstes Foto", "Next photo"), () => Turn(1)));
        }
        Frame.Body = _view;
        Foot(back, Ui.Button("save", T("Speichern unter …", "Save as …"), () => Run(KeepAsync)));
        Begin(_view);
        Turn(0);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key == Key.Left) Turn(-1);
        else if (e.Key == Key.Right) Turn(1);
        else if (e.Key == Key.Escape) _back();
        else return;
        e.Handled = true;
    }

    private void Turn(int by)
    {
        _at = (_at + by + _item.Photos.Count) % _item.Photos.Count;
        var name = F("Foto {0} von {1}", "Photo {0} of {1}", _at + 1, _item.Photos.Count);
        if (_item.Photos.Count > 1) Frame.Subtitle = name;
        _view.Content = new PhotoView(Study, _item.Photos[_at].Id, 2048, name, Stretch.Uniform);
    }

    private async Task KeepAsync()
    {
        var photo = _item.Photos[_at];
        var end = photo.ContentType switch { "image/png" => "png", "image/webp" => "webp", "image/gif" => "gif", _ => "jpg" };
        var file = await Window.StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions { SuggestedFileName = $"MatStudy {_item.Given:yyyy-MM-dd} {_at + 1}.{end}", DefaultExtension = end });
        if (file is null) return;
        var data = await Study.PhotoAsync(photo.Id, Left);
        await using var stream = await file.OpenWriteAsync();
        await stream.WriteAsync(data, Left);
    }
}

/// <summary>Everything that was given on one day, a field for each lesson.</summary>
internal sealed class HomeworkDayPage : WorkPage
{
    private readonly Action _back;
    private readonly MatDateField _date = new(T("Tag", "Day"));
    private readonly TextBlock _weekday = Ui.WayWords();
    private readonly ToggleSwitch _share = new() { IsChecked = true };
    /// <summary>What is typed stays when somebody looks at another day.</summary>
    private readonly Dictionary<long, TextBox> _texts = [];
    private readonly Button _save;
    private DateOnly _day;
    private List<Subject>? _subjects;
    private List<PlanDay>? _days;
    private List<Given> _given = [];

    /// <summary>What a field shows: the subject, and when its next lesson is.</summary>
    private sealed record Given(long Id, string Name, string Color, long? Group, DateOnly? Next);

    public HomeworkDayPage(MainWindow window, DateOnly day, Action back) : base(window, T("Ganzer Tag", "Whole day"))
    {
        (_day, _back) = (day, back);
        _date.Chosen += value => Go((value ?? Words.Today).DayNumber - _day.DayNumber);
        Frame.SetToolbar(Ui.Ways(T("Tag davor", "Day before"), T("Tag danach", "Day after"), Go, Ui.Today(() => Go(Words.Today.DayNumber - _day.DayNumber)), _date, _weekday));
        _save = Save(SaveAsync, back);
        Frame.SetFooter(MatPage.FormActions(_save, Back(back)));
        Mark();
    }

    private void Go(int days)
    {
        if (days == 0) return;
        _day = _day.AddDays(days);
        // The fields are of the other day, and saved now they would become homework of this one.
        (_days, _given, Frame.Body, _save.IsVisible) = (null, [], null, false);
        Mark();
        _ = LoadAsync();
    }

    private void Mark()
    {
        _date.Show(_day);
        _weekday.Text = Culture.DateTimeFormat.GetDayName(_day.DayOfWeek);
    }

    public override async Task LoadAsync()
    {
        var day = _day;
        await Task.WhenAll(
            ShowAsync(Subjects, subjects => { _subjects = subjects; Show(); }),
            ShowAsync(Study.Timetable(day, day.AddDays(60)), days => { if (day == _day) { _days = days; Show(); } }));
        if (day == _day && !Left.IsCancellationRequested && (_subjects is null || _days is null)) Frame.Body = Missing("calendar", T("Tag", "Day"));
    }

    private void Show()
    {
        if (_subjects is not { } subjects || _days is not { } days) return;
        bool IsOn(Subject subject, PlanDay one) => one.Lessons.Any(slot => slot.TakesPlace && slot.Subject.Id == subject.Id);
        var today = days[0];
        // In the order of the lessons, a double lesson once.
        List<Given> given = [.. today.Lessons.Where(slot => slot.TakesPlace).Select(slot => subjects.Find(subject => subject.Id == slot.Subject.Id)).OfType<Subject>().DistinctBy(subject => subject.Id)
            .Select(subject => new Given(subject.Id, subject.Name, subject.Color, subject.Group, days.Skip(1).FirstOrDefault(one => IsOn(subject, one))?.Date))];
        // The same fields stay as they are, also the cursor in one of them.
        if (given.Count > 0 && given.SequenceEqual(_given)) return;
        _given = given;
        _save.IsVisible = given.Count > 0;
        if (given.Count == 0)
        {
            Frame.Body = new MatEmptyState("sun", Words.Pick(T("An diesem Tag ist kein Unterricht", "No lessons on this day"), T("An diesem Tag ist keine Veranstaltung", "No classes on this day")), today.Free ?? "");
            return;
        }
        var cards = new CardGrid(320, 3);
        foreach (var subject in given)
        {
            if (!_texts.TryGetValue(subject.Id, out var text)) _texts[subject.Id] = text = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 62, MaxLength = 500 }.Named(subject.Name);
            (text.Parent as Panel)?.Children.Remove(text);
            var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Children = { new Border { Width = 4, Height = 16, CornerRadius = new CornerRadius(2), Background = Ui.Colour(subject.Color), Margin = new Thickness(0, 0, 10, 0) }, Heading(subject.Name).Cell(0, 1), Ui.Text(subject.Next is { } due ? F("fällig {0}", "due {0}", due == Words.Today.AddDays(1) ? Words.Until(due) : Words.Day(due)) : T("Ohne Datum", "No date"), "MatText.Muted", wraps: false).Cell(0, 2) } };
            cards.Children.Add(Ui.Card(new StackPanel { Spacing = 10, Children = { head, text } }, 14));
        }
        var page = new StackPanel { Spacing = 16, Children = { cards } };
        if (Groups.ToList() is { Count: > 0 } groups)
        {
            (_share.Parent as MatSettingRow)?.ClearValue(ContentControl.ContentProperty);
            page.Children.Add(MatFormFields.SwitchRow(F("Mit {0} teilen", "Share with {0}", Words.Names(groups.Select(group => group.Name))), null, _share, isLast: true));
        }
        Scroll(page, Wide);
    }

    private static TextBlock Heading(string name)
    {
        var words = Ui.Text(name, wraps: false);
        words.FontWeight = FontWeight.SemiBold;
        return words;
    }

    /// <summary>Those the subjects of this day are shared with.</summary>
    private IEnumerable<Group> Groups => Study.ShareGroups.Where(group => _given.Any(subject => subject.Group == group.Id));

    private Task SaveAsync()
    {
        var entries = _given.Select(subject => new DayEntry(subject.Id, (_texts[subject.Id].Text ?? "").Trim(), _share.IsChecked == true && Groups.Any(group => group.Id == subject.Group) ? subject.Group : null)).Where(entry => entry.Text.Length > 0).ToList();
        if (entries.Count == 0) throw new InvalidOperationException(T("Fülle mindestens ein Feld aus.", "Fill in at least one field."));
        return Study.AddDayAsync(_day, entries, Left);
    }
}
