using Avalonia.Controls;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>What comes and what is over.</summary>
internal sealed class ExamsPage : WorkPage
{
    private readonly ContentControl _subject = new() { IsVisible = false, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
    private readonly Dictionary<int, List<Exam>> _past = [];
    private List<Exam>? _coming;
    private int _pages = 1, _round;

    public ExamsPage(MainWindow window) : base(window, Words.Exams)
    {
        Frame.AddHeaderButton(NewButton());
        Frame.SetToolbar(_subject);
    }

    private long? Subject => Window.Memory.ExamsSubject;

    public override void New() => Window.Open(Place.Exams, () => new ExamForm(Window, null, ToList, Subject));

    public override async Task LoadAsync()
    {
        var filter = ShowFilterAsync(_subject, () => Subject, subject =>
        {
            if (subject == Subject) return;
            Window.Memory.ExamsSubject = subject;
            _round++;
            _past.Clear();
            (_coming, _pages) = (null, 1);
            _ = ShowListsAsync();
        });
        await ShowListsAsync();
        await filter;
    }

    private Task ShowListsAsync()
    {
        var round = _round;
        Action<List<Exam>> Taken(Action<List<Exam>> take) => list =>
        {
            if (round != _round) return;
            take(list);
            Show();
        };
        return Task.WhenAll([ShowAsync(Study.Exams(false, Subject), Taken(list => _coming = list)), .. Enumerable.Range(1, _pages).Select(page => ShowAsync(Study.Exams(true, Subject, page), Taken(list => _past[page] = list)))]);
    }

    private void Show()
    {
        if (_coming is not { } coming || !_past.ContainsKey(1)) return;
        var past = _past.OrderBy(page => page.Key).SelectMany(page => page.Value).ToList();
        if (coming.Count + past.Count == 0)
        {
            Frame.Body = Subject is null
                ? new MatEmptyState("clipboard", Words.Pick(T("Keine Arbeit in Sicht", "No test coming up"), T("Keine Prüfung in Sicht", "No exam coming up")), T("Trag die nächste ein und lass dich rechtzeitig erinnern.", "Enter the next one and get a reminder in time."), NewButton())
                : new MatEmptyState("search", T("Nichts gefunden", "Nothing found"), T("Ändere den Filter.", "Change the filter."), Ui.Button("undo", AllSubjects, () =>
                {
                    Window.Memory.ExamsSubject = null;
                    ToList();
                }));
            return;
        }
        var left = new StackPanel { Spacing = 16, Children = { Card("clipboard", T("Anstehend", "Coming up"), coming, Words.Pick(T("Keine Arbeit in Sicht", "No test coming up"), T("Keine Prüfung in Sicht", "No exam coming up"))) } };
        if (Deadlines(coming) is { Count: > 0 } deadlines) left.Children.Insert(0, Rows.Card("clock", T("Fristen", "Deadlines"), deadlines));
        var right = new StackPanel { Spacing = 16 };
        if (past.Count > 0) right.Children.Add(Card("check", T("Vorbei", "Past"), past, ""));
        if (_past.GetValueOrDefault(_pages)?.Count == Study.PageSize)
            right.Children.Add(Ui.Button("chevron-down", T("Mehr laden", "Load more"), () =>
            {
                _pages++;
                Run(ShowListsAsync);
            }).AtLeft());
        var offset = (Frame.Body as ScrollViewer)?.Offset ?? default;
        var body = past.Count > 0 ? Wide(new SideBySide(left, right, share: 0.56, gap: 16)) : Wide(left, 760);
        Frame.Body = body;
        body.Offset = offset;
    }

    private Border Card(string icon, string title, List<Exam> exams, string nothing) => Rows.Card(icon, title, exams.Count == 0 ? [Rows.Nothing(nothing)] : exams.Select(item => Rows.Exam(item, () => Open(item.Id))));

    /// <summary>The last days to register and, once that is done, to withdraw.</summary>
    private List<Control> Deadlines(List<Exam> coming) => [.. coming.Select(item => (Item: item, Day: item.Registered ? item.WithdrawBy : item.RegisterBy)).Where(one => one.Day >= Words.Today).OrderBy(one => one.Day).Select(one =>
        Rows.Line(one.Item.Subject?.Color, one.Item.Title, (one.Item.Registered ? F("Abmelden bis {0}", "Withdraw by {0}", Words.Day(one.Day!.Value)) : F("Anmelden bis {0}", "Register by {0}", Words.Day(one.Day!.Value))), () => Open(one.Item.Id), Rest(one.Day.Value)))];

    private static MatStatePill Rest(DateOnly day) => new(Words.Until(day), "clock", day.DayNumber - Words.Today.DayNumber <= 3 ? MatTone.Warning : MatTone.Muted);

    private void Open(long id) => Window.Open(Place.Exams, () => new ExamPage(Window, id, ToList));
    private void ToList() => Window.Go(Place.Exams);
    private Button NewButton() => Ui.Button("plus", ExamForm.NewTitle, New, isPrimary: true);
}

/// <summary>One exam: the topics to check off, the deadlines, cards and grade.</summary>
internal sealed class ExamPage : WorkPage
{
    private readonly long _id;
    private readonly Action _back;
    private readonly ContentControl _grade = new() { IsVisible = false }, _decks = new() { IsVisible = false };

    public ExamPage(MainWindow window, long id, Action back) : base(window, Words.Pick(T("Arbeit", "Test"), T("Prüfung", "Exam")))
    {
        (_id, _back) = (id, back);
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    private void Here() => Window.Open(Place.Exams, () => new ExamPage(Window, _id, _back));

    public override Task LoadAsync() => ShowAsync(Study.Exam(_id), item =>
    {
        Show(item);
        if (Study.Has("cards")) _ = ShowAsync(Study.Decks(), decks => ShowDecks(item, decks));
        if (Study.Has("grades") && item.Date <= Words.Today && item.Subject?.Id is { } subject) _ = ShowAsync(Study.SubjectGrades(subject), grades => ShowGrade(item, grades.Grades.FirstOrDefault(grade => grade.Exam == _id)));
    });

    private void Show(Exam item)
    {
        Frame.Title = item.Title;
        Frame.Subtitle = item.Date >= Words.Today ? $"{Words.LongDay(item.Date)} · {Words.Until(item.Date)}" : Words.LongDay(item.Date);
        List<MatFact?> facts = [new MatFact(Words.Subject, item.Subject?.Name ?? "–"), new MatFact(T("Art", "Kind"), Words.Of(item.Kind)), item.Start is { } start ? new MatFact(T("Uhrzeit", "Time"), Words.Times(start, item.End)) : null,
            item.Room is { Length: > 0 } room ? new MatFact(T("Raum", "Room"), room) : null, item.Date >= Words.Today ? new MatFact(T("Erinnerung", "Reminder"), Words.Reminder(item.ReminderDays * 1440)) : null, SharedFact(item.Shared)];
        var left = new StackPanel { Spacing = 16, Children = { Ui.Card(new MatFacts { LabelWidth = 110, Facts = [.. facts.OfType<MatFact>()] }) } };
        if (item.RegisterBy is not null || item.WithdrawBy is not null || Words.IsUniversity) left.Children.Add(Registration(item));
        if (item.Notes is { Length: > 0 } notes) left.Children.Add(Ui.Card(new StackPanel { Spacing = 8, Children = { Ui.Text(T("Notizen", "Notes"), "MatText.SectionTitle"), new SelectableTextBlock { Text = notes, TextWrapping = TextWrapping.Wrap } } }));
        var right = new StackPanel { Spacing = 16 };
        if (item.Topics.Count > 0) right.Children.Add(Topics(item));
        // What the other areas have said stays while a topic is checked off.
        foreach (var place in new[] { _decks, _grade })
        {
            (place.Parent as Panel)?.Children.Remove(place);
            right.Children.Add(place);
        }
        Frame.Body = Wide(new SideBySide(left, right, gap: 16));

        List<Button> more = item.CanEdit ? [Ui.Button("edit", T("Bearbeiten", "Edit"), () => Window.Open(Place.Exams, () => new ExamForm(Window, item, Here)))] : [];
        more.AddRange(ShareButtons(item.Shared, item.CanEdit, () => Study.UnshareExamAsync(_id, Left), () => Study.HideExamAsync(_id, Left), _back));
        var bar = new MatActionBar { Children = { Back(_back) } };
        bar.Children.AddRange(more);
        Frame.SetFooter(bar);
    }

    private Border Topics(Exam item)
    {
        var done = item.Topics.Count(topic => topic.Done);
        var bar = new ProgressBar { Maximum = item.Topics.Count, Value = done, Margin = new Avalonia.Thickness(10, 0, 10, 8) }.Themed("MatProgress").Named(F("{0} von {1} gelernt", "{0} of {1} learned", done, item.Topics.Count));
        return Rows.Card("list-checks", T("Themen", "Topics"), [bar, .. item.Topics.Select(topic =>
        {
            var words = Ui.Text(topic.Text).Use(TextBlock.ForegroundProperty, topic.Done ? "Mat.TextFaint" : "Mat.Text");
            (words.VerticalAlignment, words.Margin) = (Avalonia.Layout.VerticalAlignment.Center, new Avalonia.Thickness(8, 6, 10, 6));
            return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { new CheckRound(topic.Done, topic.Text, isDone => Change(item, () => Study.CheckTopicAsync(topic.Id, isDone, Left))), words.Cell(0, 1) } };
        })], Count(F("{0} von {1} gelernt", "{0} of {1} learned", done, item.Topics.Count)));
    }

    private Border Registration(Exam item)
    {
        var toggle = new ToggleSwitch { IsChecked = item.Registered };
        toggle.IsCheckedChanged += (_, _) => Change(item, () => Study.RegisterAsync(_id, toggle.IsChecked == true, Left));
        string By(DateOnly day) => day >= Words.Today ? $"{Words.ShortDay(day)} ({Words.Until(day)})" : Words.ShortDay(day);
        var lines = new StackPanel { Spacing = 4, Children = { Ui.Text(T("Anmeldung", "Registration"), "MatText.SectionTitle") } };
        lines.Children.Add(MatFormFields.SwitchRow(T("Angemeldet", "Registered"), item.RegisterBy is { } first ? F("Anmelden bis {0}", "Register by {0}", By(first)) : null, toggle, isLast: true));
        if (item.WithdrawBy is { } last) lines.Children.Add(Ui.Text(F("Abmelden bis {0}", "Withdraw by {0}", By(last)), "MatText.Muted"));
        return Ui.Card(lines);
    }

    /// <summary>The answer has the exam as it is now; without one it stays as it was.</summary>
    private async void Change(Exam item, Func<Task<Exam>> work)
    {
        var now = item;
        await TryAsync(async () => now = await work());
        if (!Left.IsCancellationRequested) Show(now);
    }

    private void ShowDecks(Exam item, List<Deck> decks)
    {
        var mine = decks.Where(deck => deck.Exam == _id).ToList();
        var isOver = item.Date < Words.Today;
        var add = isOver ? null : Ui.Link(T("Neuer Stapel", "New deck"), () => Window.Open(Place.Cards, () => new DeckForm(Window, null, Here, item.Subject?.Id, _id)));
        _decks.Content = Rows.Card("layers", T("Karteikarten", "Flashcards"), mine.Count == 0 ? [Rows.Nothing(T("Noch keine Stapel", "No decks yet"))] : mine.Select(deck =>
            Rows.Line(deck.Subject?.Color, deck.Name, deck.Cards == 1 ? T("1 Karte", "1 card") : F("{0} Karten", "{0} cards", deck.Cards), () => Window.Open(Place.Cards, () => new DeckPage(Window, deck.Id, Here)), deck.Due + deck.New > 0 ? Count(F("{0} fällig", "{0} due", deck.Due + deck.New)) : null)), add);
        _decks.IsVisible = mine.Count > 0 || !isOver;
    }

    private void ShowGrade(Exam item, Grade? grade)
    {
        _grade.Content = grade is null
            ? Rows.Card("bar-chart", T("Note", "Grade"), [Rows.Nothing(T("Noch keine Note", "No grade yet"))], Ui.Link(T("Note eintragen", "Enter the grade"), () => Window.Open(Place.Grades, () => new GradeForm(Window, null, item.Subject?.Id, item, Here))))
            : Rows.Card("bar-chart", T("Note", "Grade"), [Rows.Line(item.Subject?.Color, grade.Value, Words.ShortDay(grade.Date), () => Window.Open(Place.Grades, () => new GradeForm(Window, grade, item.Subject?.Id, null, Here)))]);
        _grade.IsVisible = true;
    }

    private static TextBlock Count(string words)
    {
        var text = Ui.Text(words, "MatText.Muted", wraps: false);
        text.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        return text;
    }
}

/// <summary>An exam that is new or changed.</summary>
internal sealed class ExamForm : WorkPage
{
    private static readonly int[] Reminders = [1, 3, 7, 14];
    private readonly Exam? _item;
    private readonly Action _back;
    private readonly long? _subject;
    private readonly DateOnly? _day;
    private bool _isShown;

    public ExamForm(MainWindow window, Exam? item, Action back, long? subject = null, DateOnly? day = null) : base(window, item is null ? NewTitle : Words.Pick(T("Arbeit bearbeiten", "Edit test"), T("Prüfung bearbeiten", "Edit exam")))
    {
        (_item, _back, _subject, _day) = (item, back, subject, day);
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    public static string NewTitle => Words.Pick(T("Neue Arbeit", "New test"), T("Neue Prüfung", "New exam"));

    // Once it is shown it belongs to whoever types in it.
    public override Task LoadAsync() => _isShown ? Task.CompletedTask : TryAsync(async () =>
    {
        var subjects = await KnownAsync(Subjects);
        if (_isShown) return;
        _isShown = true;
        Edit(subjects);
    }, isAsking: true);

    private void Edit(List<Subject> subjects)
    {
        var subject = SubjectChoice(subjects, _item?.Subject, _item is null ? _subject : _item.Subject?.Id);
        var kind = new Choice<ExamKind>(T("Art", "Kind"), Enum.GetValues<ExamKind>().Select(one => (one, Words.Of(one))), _item?.Kind ?? ExamKind.Written);
        // The title the server makes when there is none.
        string Made() => (subjects.Find(one => one.Id == subject.Chosen)?.Name ?? _item?.Subject?.Name) is { } name && subject.Chosen is not null ? $"{name}: {Words.Of(kind.Chosen)}" : "";
        var title = new TextBox { Text = _item is null || _item.Title == Made() ? "" : _item.Title, Watermark = Made(), MaxLength = 200 };
        subject.SelectionChanged += (_, _) => title.Watermark = Made();
        kind.SelectionChanged += (_, _) => title.Watermark = Made();
        var day = new MatDateField(T("Datum", "Date"));
        day.Show(_item?.Date ?? _day);
        var start = new TimeField(T("Beginn", "Start"), _item?.Start);
        var end = new TimeField(T("Ende", "End"), _item?.End);
        var room = new TextBox { Text = _item?.Room ?? "", MaxLength = 80 };
        var reminder = new Choice<int?>(T("Erinnerung", "Reminder"), Reminders.Append(_item?.ReminderDays ?? 7).Distinct().Order().Select(days => ((int?)days, Words.Reminder(days * 1440))).Prepend((null, Words.Reminder(null))), _item is null ? 7 : _item.ReminderDays);
        var topics = new TextBox { Text = string.Join(Environment.NewLine, _item?.Topics.Select(topic => topic.Text) ?? []), AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 130, MaxHeight = 320 };
        var notes = new TextBox { Text = _item?.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 90, MaxHeight = 320, MaxLength = 5000 };
        var share = ShareChoice(subjects, _item?.Shared, _item is null, subject);
        var registerBy = new MatDateField(T("Anmelden bis", "Register by"), T("Ohne Frist", "No deadline"));
        var withdrawBy = new MatDateField(T("Abmelden bis", "Withdraw by"), T("Ohne Frist", "No deadline"));
        registerBy.Show(_item?.RegisterBy);
        withdrawBy.Show(_item?.WithdrawBy);

        var left = new StackPanel { Spacing = 16, Children =
        {
            MatFormFields.Pair(Fields.Add("subject", Words.Subject, subject), Fields.Add("kind", T("Art", "Kind"), kind)), Fields.Add("title", T("Titel", "Title"), title),
            MatFormFields.Pair(Fields.Add("date", T("Datum", "Date"), day), MatFormFields.Pair(Fields.Add("start", T("Beginn", "Start"), start), Fields.Add("end", T("Ende", "End"), end))),
            MatFormFields.Pair(Fields.Add("room", T("Raum", "Room"), room), Fields.Add("reminderDays", T("Erinnerung", "Reminder"), reminder))
        } };
        // A school has no such deadlines; one that is there can be changed.
        if (Words.IsUniversity || _item is { RegisterBy: not null } or { WithdrawBy: not null })
            left.Children.Add(MatFormFields.Pair(Fields.Add("registerBy", T("Anmelden bis", "Register by"), registerBy), Fields.Add("withdrawBy", T("Abmelden bis", "Withdraw by"), withdrawBy)));
        if (share is not null) left.Children.Add(Fields.Add("group", T("Teilen mit", "Share with"), share));
        var right = new StackPanel { Spacing = 16, Children = { Fields.Add("topics", T("Themen", "Topics"), topics, T("Ein Thema pro Zeile", "One topic per line")), Fields.Add("notes", T("Notizen", "Notes"), notes) } };
        Frame.Body = Wide(new SideBySide(left, right, gap: 32));

        Task SaveAsync()
        {
            if (day.Value is not { } on) throw new FormException("date", T("Bitte ein Datum eingeben.", "Please enter a date."));
            var lines = (topics.Text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            return Study.SaveExamAsync(_item?.Id, new ExamInput(title.Text, subject.Chosen, kind.Chosen, on, TimeOf(start, "start"), TimeOf(end, "end"), room.Text, lines, notes.Text, registerBy.Value, withdrawBy.Value, reminder.Chosen, share?.Chosen), Left);
        }
        Frame.SetFooter(MatPage.FormActions(Save(SaveAsync, _back), Back(_back), _item is null ? null : Delete(Words.Pick(T("Arbeit löschen", "Delete test"), T("Prüfung löschen", "Delete exam")), DeleteQuestion(_item.Shared), () => Study.DeleteExamAsync(_item.Id, Left), () => Window.Go(Place.Exams))));
        if (_item is null) Ui.Post(() => subject.Focus());
    }
}
