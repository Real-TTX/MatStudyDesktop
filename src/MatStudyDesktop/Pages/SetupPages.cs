using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>School or university: two buttons, one of them is always on.</summary>
internal sealed class KindChoice : Grid
{
    private readonly Chip _school = Make("book", T("Schule", "School")), _university = Make("presentation", T("Studium", "University"));

    public KindChoice(StudyKind kind)
    {
        ColumnDefinitions = new ColumnDefinitions("*,12,*");
        Children.AddRange([_school, _university.Cell(0, 2)]);
        this.Named(T("Was besuchst du?", "What do you attend?"));
        Show(kind);
        _school.Click += (_, _) => Take(StudyKind.School);
        _university.Click += (_, _) => Take(StudyKind.University);
    }

    /// <summary>The person chose the other one.</summary>
    public event Action<StudyKind>? Chosen;

    public StudyKind Kind { get; private set; }

    private void Show(StudyKind kind)
    {
        Kind = kind;
        (_school.IsChecked, _university.IsChecked) = (kind == StudyKind.School, kind == StudyKind.University);
    }

    private void Take(StudyKind kind)
    {
        var isOther = kind != Kind;
        Show(kind);
        if (isOther) Chosen?.Invoke(kind);
    }

    private static Chip Make(string icon, string words) => new(words, new MatIconLabel { Icon = icon, Text = words }, false) { MinHeight = 44, HorizontalAlignment = HorizontalAlignment.Stretch };
}

/// <summary>The first start: school or university, the term, the subjects.</summary>
internal sealed class StartPage : Page
{
    private static string[] Common => T("Deutsch, Mathe, Englisch, Französisch, Latein, Spanisch, Biologie, Chemie, Physik, Informatik, Geschichte, Erdkunde, Politik, Kunst, Musik, Sport, Religion, Ethik",
        "Maths, English, German, French, Spanish, Latin, Biology, Chemistry, Physics, Computer science, History, Geography, Politics, Art, Music, PE, Religion, Ethics").Split(", ");
    private readonly KindChoice _kind = new(StudyKind.School);
    private readonly Panel _rest = new();
    private Func<Task> _start = () => Task.CompletedTask;

    public StartPage(MainWindow window) : base(window, T("Los geht’s", "Start"), T("Alles lässt sich später ändern.", "You can change all of this later."))
    {
        _kind.Chosen += _ => Show();
        Show();
        Frame.Body = GradeViews.Scroll(new StackPanel { Spacing = 12, MaxWidth = 1040, HorizontalAlignment = HorizontalAlignment.Left, Children = { new MatFormField { Label = T("Was besuchst du?", "What do you attend?"), Content = _kind }, _rest } });
        Frame.SetFooter(new MatActionBar { Children = { Save(() => _start(), () => window.Go(Place.Today), T("Los geht’s", "Start")) } });
    }

    /// <summary>The term and the subjects, as they usually are there.</summary>
    private void Show()
    {
        var isUniversity = _kind.Kind == StudyKind.University;
        string Pick(string school, string university) => isUniversity ? university : school;
        Fields.RemoveWhere(_ => true);
        var usual = UsualTerm.Of(_kind.Kind, Words.Today);
        var term = new TermFields(Fields, usual.Name, usual.Start, usual.End, usual.LecturesFrom, usual.LecturesTo, isUniversity);
        var scales = Scales.Offered(Study, isUniversity).ToList();
        var scale = new Choice<string>(T("Skala", "Scale"), scales, scales.FirstOrDefault().Item1);
        var left = new StackPanel { Spacing = 16, Margin = new Thickness(10, 0, 10, 8), Children = { term, Fields.Add("scale", T("Skala", "Scale"), scale) } };

        var chips = Common.Select(name => new Chip(name, new TextBlock { Text = name }, false)).ToList();
        var common = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        common.Children.AddRange(chips);
        var more = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = isUniversity ? 220 : 84, MaxLength = 4000 };
        var right = new StackPanel { Spacing = 16, Margin = new Thickness(10, 0, 10, 8) };
        if (!isUniversity) right.Children.Add(new MatFormField { Label = T("Welche hast du?", "Which ones do you have?"), Content = common });
        right.Children.Add(Fields.Add("subjects", Pick(T("Weitere Fächer, eins pro Zeile", "More subjects, one per line"), T("Deine Module, eins pro Zeile", "Your modules, one per line")), more));

        _start = () => Study.StartAsync(_kind.Kind, term.Input(scale.Chosen, 0.25m, 1, true, null, null), [.. (isUniversity ? [] : chips.Where(chip => chip.IsOn).Select(chip => chip.Content).OfType<TextBlock>().Select(words => words.Text!)).Concat((more.Text ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))], Left);
        _rest.Children.Clear();
        _rest.Children.Add(new SideBySide(Rows.Card("calendar", Pick(T("Halbjahr", "Term"), T("Semester", "Semester")), [left]), Rows.Card("book", Pick(T("Fächer", "Subjects"), T("Module", "Modules")), [right]), 680, 0.46, 16));
    }
}

/// <summary>The name and the days of a term, which the first start and the form of a term ask for.</summary>
internal sealed class TermFields : StackPanel
{
    private readonly TextBox _name;
    private readonly MatDateField _start, _end;
    private readonly MatDateField? _from, _to;

    public TermFields(MatFormFields fields, string name, DateOnly start, DateOnly end, DateOnly? lecturesFrom, DateOnly? lecturesTo, bool hasLectures)
    {
        Spacing = 16;
        _name = new TextBox { Text = name, MaxLength = 80 };
        (_start, _end) = (Day(T("Von", "From"), start), Day(T("Bis", "To"), end));
        Children.Add(fields.Add("name", T("Name", "Name"), _name));
        Children.Add(MatFormFields.Pair(fields.Add("start", T("Von", "From"), _start), fields.Add("end", T("Bis", "To"), _end)));
        if (!hasLectures) return;
        (_from, _to) = (Day(T("Vorlesungen von", "Lectures from"), lecturesFrom, "–"), Day(T("Vorlesungen bis", "Lectures to"), lecturesTo, "–"));
        Children.Add(MatFormFields.Pair(fields.Add("lecturesFrom", T("Vorlesungen von", "Lectures from"), _from), fields.Add("lecturesTo", T("Vorlesungen bis", "Lectures to"), _to)));
    }

    public DateOnly Start => _start.Value!.Value;
    public DateOnly End => _end.Value!.Value;
    /// <summary>One of the two days is another one.</summary>
    public event Action? Changed;

    public TermInput Input(string scale, decimal tendency, int weeks, bool skipFree, int? thisWeek, long? copyFrom) => new(_name.Text ?? "", Start, End, _from?.Value, _to?.Value, scale, tendency, weeks, skipFree, thisWeek, copyFrom);

    private MatDateField Day(string label, DateOnly? day, string? none = null)
    {
        var field = new MatDateField(label, none) { MinWidth = 120, HorizontalAlignment = HorizontalAlignment.Stretch };
        field.Show(day);
        field.Chosen += _ => Changed?.Invoke();
        return field;
    }
}

/// <summary>The subjects of the term.</summary>
internal sealed class SubjectsPage : Page
{
    private readonly Button _new;

    public SubjectsPage(MainWindow window) : base(window, Words.Subjects)
    {
        Frame.AddHeaderButton(Ui.Button("sun", T("Freie Tage", "Days off"), () => window.Open(Place.Subjects, () => new FreeDaysPage(window, Here))));
        Frame.AddHeaderButton(Ui.Button("calendar", Words.Terms, () => window.Open(Place.Subjects, () => new TermsPage(window, Here))));
        Frame.AddHeaderButton(_new = Ui.Button("plus", Words.Pick(T("Neues Fach", "New subject"), T("Neues Modul", "New module")), New, isPrimary: true));
    }

    public override void New() => Window.Open(Place.Subjects, () => new SubjectForm(Window, null, Here));
    public override Task LoadAsync() => ShowAsync(Study.Subjects(), Show);

    private void Here() => Window.Go(Place.Subjects);

    private void Show(List<Subject> subjects)
    {
        _new.IsVisible = subjects.Count > 0;
        if (subjects.Count == 0)
        {
            Frame.Body = new MatEmptyState("book", Words.Pick(T("Noch keine Fächer", "No subjects yet"), T("Noch keine Module", "No modules yet")), Words.Pick(T("Trag die Fächer dieses Halbjahrs ein.", "Add the subjects of this term."), T("Trag die Module dieses Semesters ein.", "Add the modules of this semester.")),
                Ui.Button("plus", Words.Pick(T("Neues Fach", "New subject"), T("Neues Modul", "New module")), New, isPrimary: true));
            return;
        }
        var cards = new CardGrid(264);
        cards.Children.AddRange(subjects.Select(Card));
        Frame.Body = GradeViews.Scroll(cards);
    }

    private Control Card(Subject item)
    {
        var mark = new Border { Width = 46, Height = 46, CornerRadius = new CornerRadius(12), Background = Ui.Colour(item.Color), Child = new TextBlock { Text = item.Short, Foreground = Brushes.White, FontWeight = FontWeight.SemiBold, FontSize = item.Short.Length > 3 ? 10.5 : 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis } };
        List<string> details = [.. new[] { item.Teacher, item.Room, item.Credits is { } credits ? F("{0} ECTS", "{0} credits", Typed.Text(credits)) : null }.Where(words => !string.IsNullOrEmpty(words)).OfType<string>()];
        var head = GradeViews.Row(mark, item.Name, string.Join(" · ", details));
        var open = Rows.Press(head, details.Count == 0 ? item.Name : $"{item.Name}, {string.Join(", ", details)}", () => Window.Open(Place.Subjects, () => new SubjectForm(Window, item, Here)));
        var card = new StackPanel { Spacing = 2, Children = { open } };
        if (Study.Has("grades")) card.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(67, 0, 0, 4), Children =
            {
                Way(T("Noten", "Grades"), item, () => Window.Open(Place.Grades, () => new SubjectGradesPage(Window, item.Id, Here))), Way(T("Gewichte", "Weights"), item, () => Window.Open(Place.Subjects, () => new WeightsPage(Window, item, Here)))
            }
        });
        return Ui.Card(card, 6);
    }

    private static Button Way(string words, Subject item, Action open) => Ui.Link(words, open).Named($"{item.Name}: {words}");
}

/// <summary>A subject that is new or changed.</summary>
internal sealed class SubjectForm : Page
{
    private readonly Subject? _item;
    private readonly Action _back;
    private bool _isShown;

    public SubjectForm(MainWindow window, Subject? item, Action back) : base(window, item is null ? Words.Pick(T("Neues Fach", "New subject"), T("Neues Modul", "New module")) : Words.Pick(T("Fach bearbeiten", "Edit subject"), T("Modul bearbeiten", "Edit module")))
    {
        (_item, _back) = (item, back);
        if (item is not null) Edit(null);
        else Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    /// <summary>A new one gets the colour that is used least in the term.</summary>
    public override Task LoadAsync() => _item is not null || _isShown ? Task.CompletedTask : TryAsync(async () =>
    {
        var taken = (await KnownAsync(Study.Subjects())).Select(subject => subject.Color).ToList();
        _isShown = true;
        Edit(Study.Colors.MinBy(colour => taken.Count(one => string.Equals(one, colour, StringComparison.OrdinalIgnoreCase))));
    }, isAsking: true);

    private void Edit(string? freeColour)
    {
        var isUniversity = Words.IsUniversity;
        var name = new TextBox { Text = _item?.Name ?? "", MaxLength = 80 };
        var brief = new TextBox { Text = _item?.Short ?? "", MaxLength = 8 };
        var colour = new ColourChoice(Study.Colors, _item?.Color ?? freeColour);
        var teacher = new TextBox { Text = _item?.Teacher ?? "", MaxLength = 80 };
        var room = new TextBox { Text = _item?.Room ?? "", MaxLength = 40 };
        var credits = new TextBox { Text = Typed.Text(_item?.Credits), MaxLength = 6 };
        var attempts = new TextBox { Text = Typed.Text(_item?.MaxAttempts), MaxLength = 2 };
        var target = new TextBox { Text = _item?.Target ?? "", MaxLength = 10 };
        var factor = new TextBox { Text = Typed.Text(_item?.Factor ?? 1), MaxLength = 6 };
        var counts = new ToggleSwitch { IsChecked = _item?.Counts ?? true };
        var group = Controls.Choices.Group(Study, _item?.Group);
        var notes = new TextBox { Text = _item?.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 84, MaxLength = 5000 };

        var teacherField = Fields.Add("teacher", Words.Pick(T("Lehrkraft", "Teacher"), T("Dozent/in", "Lecturer")), teacher);
        var form = new StackPanel { Spacing = 16, Children =
        {
            MatFormFields.Pair(Fields.Add("name", T("Name", "Name"), name), Fields.Add("short", T("Kürzel", "Short name"), brief)), Fields.Add("color", T("Farbe", "Colour"), colour), MatFormFields.Pair(teacherField, Fields.Add("room", T("Raum", "Room"), room))
        } };
        if (isUniversity) form.Children.Add(MatFormFields.Pair(Fields.Add("credits", T("ECTS", "Credits"), credits), Fields.Add("maxAttempts", T("Erlaubte Versuche", "Attempts allowed"), attempts)));
        form.Children.Add(MatFormFields.Pair(Fields.Add("target", T("Wunschnote", "Target grade"), target, Scales.TargetHint(Term.Scale)), Fields.Add("factor", T("Gewicht", "Weight"), factor, T("2 zählt doppelt.", "2 counts twice."))));
        form.Children.Add(MatFormFields.SwitchRow(Words.Pick(T("Zählt im Gesamtschnitt", "Counts for the overall average"), T("Zählt für die Abschlussnote", "Counts for the final grade")), null, counts, isLast: true));
        if (group.ItemCount > 1) form.Children.Add(Fields.Add("group", T("Teilen mit", "Share with"), group, Words.Pick(T("Vorschlag für neue Hausaufgaben und Arbeiten", "Proposed for new homework and tests"), T("Vorschlag für neue Aufgaben und Prüfungen", "Proposed for new assignments and exams"))));
        form.Children.Add(Fields.Add("notes", T("Notizen", "Notes"), notes));

        Task SaveAsync() => Study.SaveSubjectAsync(_item?.Id, new SubjectInput(_item?.Term ?? Term.Id, name.Text ?? "", brief.Text, colour.Chosen, teacher.Text, room.Text, notes.Text, group.Chosen, Typed.Number(factor, "factor") ?? 1, counts.IsChecked == true,
            target.Text, isUniversity ? Typed.Number(credits, "credits") : _item?.Credits, isUniversity ? Typed.Whole(attempts, "maxAttempts") : _item?.MaxAttempts), Left);

        Frame.Body = MatPage.FormBody(form);
        Frame.SetFooter(_item is null ? MatPage.FormActions(Save(SaveAsync, _back), Back(_back)) : MatPage.FormActions(Save(SaveAsync, _back), Back(_back), Delete(Words.Pick(T("Fach löschen", "Delete subject"), T("Modul löschen", "Delete module")),
            Words.Pick(F("„{0}“ mit Stunden und Noten löschen? Hausaufgaben und Arbeiten bleiben.", "Delete “{0}” with its lessons and grades? Homework and tests stay.", _item.Name), F("„{0}“ mit Terminen und Noten löschen? Aufgaben und Prüfungen bleiben.", "Delete “{0}” with its classes and grades? Assignments and exams stay.", _item.Name)),
            () => Study.DeleteSubjectAsync(_item.Id, Left), _back)));
        if (_item is null) Ui.Post(() => name.Focus());
    }
}

/// <summary>All terms.</summary>
internal sealed class TermsPage : Page
{
    private readonly Action _back;
    private readonly Button _next;

    public TermsPage(MainWindow window, Action back) : base(window, Words.Terms)
    {
        _back = back;
        Frame.AddHeaderButton(_next = Ui.Button("arrow-right", Words.Pick(T("Nächstes Halbjahr", "Next term"), T("Nächstes Semester", "Next semester")), () => Run(async () =>
        {
            await Study.NextTermAsync(Left);
            await LoadAsync();
        })));
        _next.IsVisible = false;
        ToolTip.SetTip(_next, Words.Pick(T("Mit Fächern, Stundenplan und Zeiten, ohne Noten", "With subjects, timetable and lesson times, without grades"), T("Ein leeres Semester gleich nach dem letzten", "An empty semester right after the last one")));
        Frame.AddHeaderButton(Ui.Button("plus", Words.Pick(T("Neues Halbjahr", "New term"), T("Neues Semester", "New semester")), New, isPrimary: true));
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    public override void New() => Window.Open(Place.Subjects, () => new TermForm(Window, null, Here));
    public override Task LoadAsync() => ShowAsync(Study.Terms(), Show);

    private void Here() => Window.Open(Place.Subjects, () => new TermsPage(Window, _back));

    private void Show(List<Term> terms)
    {
        var lines = new StackPanel();
        lines.Children.AddRange(Enumerable.Reverse(terms).Select(Line));
        // The server refuses it while the last one has not begun.
        _next.IsVisible = terms[^1].Start <= Words.Today;
        var kind = new KindChoice(Words.IsUniversity ? StudyKind.University : StudyKind.School);
        kind.Chosen += chosen => Run(async () =>
        {
            await Study.SaveKindAsync(chosen, Left);
            // The words of the whole page are others now.
            Window.Refresh();
            Here();
        });
        var right = new StackPanel { Spacing = 10, Margin = new Thickness(10, 0, 10, 8), Children = { kind, Ui.Text(T("Ändert die Wörter und die Vorschläge. Deine Einträge bleiben.", "Changes the words and what is proposed. Your entries stay."), "MatText.Muted") } };
        Frame.Body = GradeViews.Scroll(new SideBySide(Ui.Card(lines, 10), Rows.Card("user", T("Was besuchst du?", "What do you attend?"), [right]), 660, 0.6, 16));
    }

    /// <summary>"1 Aug 2026": a list of terms goes over years.</summary>
    private static string Day(DateOnly day) => day.ToString(MatLanguage.IsGerman ? "d. MMM yyyy" : "d MMM yyyy", Culture);

    private Control Line(Term item)
    {
        var isShown = item.Id == Study.Term?.Id;
        List<string> details = [$"{Day(item.Start)} – {Day(item.End)}"];
        if (item.ThisWeek is { } week && item.Running) details.Add(F("Woche {0}", "Week {0}", Words.Letter(week)));
        var row = GradeViews.Row(Ui.Glyph(isShown ? "check-circle" : "calendar", isShown ? "Mat.AccentText" : "Mat.TextMuted"), item.Name, string.Join(" · ", details), item.Running ? new MatStatePill(T("Läuft", "Running"), "clock", MatTone.Success) : null);
        var open = Rows.Press(row, $"{item.Name}, {string.Join(", ", details)}", () => Window.Open(Place.Subjects, () => new TermForm(Window, item, Here)));
        if (isShown) return open;
        var show = Ui.Link(T("Ansehen", "Show"), () => Run(() => Study.ChooseTermAsync(item.Id, Left))).Named(F("{0} ansehen", "Show {0}", item.Name));
        show.Margin = new Thickness(0, 0, 10, 0);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { open, show.Cell(0, 1) } };
    }
}

/// <summary>A term that is new or changed.</summary>
internal sealed class TermForm : Page
{
    private static readonly decimal[] Tendencies = [0.25m, 0.3m, 0];
    private readonly Term? _item;
    private readonly Action _back;
    private bool _isShown;

    public TermForm(MainWindow window, Term? item, Action back) : base(window, item?.Name ?? Words.Pick(T("Neues Halbjahr", "New term"), T("Neues Semester", "New semester")))
    {
        (_item, _back) = (item, back);
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    public override Task LoadAsync() => _isShown ? Task.CompletedTask : TryAsync(async () =>
    {
        var terms = await KnownAsync(Study.Terms());
        var hasGrades = _item is not null && (await KnownAsync(Study.Grades(_item.Id))).Subjects.Any(subject => subject.Count > 0);
        // Only those of the term that is shown can be asked for.
        var lettered = _item is not null && _item.Id == Study.Term?.Id && Study.Has("timetable") ? (await KnownAsync(Study.Lessons())).Count(lesson => lesson.Weeks.Count > 0) : 0;
        _isShown = true;
        Edit(terms, hasGrades, lettered);
    }, isAsking: true);

    /// <param name="lettered">How many lessons are only in the weeks of some letters.</param>
    private void Edit(List<Term> terms, bool hasGrades, int lettered)
    {
        var isUniversity = Words.IsUniversity;
        var last = terms.MaxBy(term => term.End);
        // A new one begins as the last one was.
        var like = _item ?? last;
        var usual = last is null ? UsualTerm.Of(Kind, Words.Today) : UsualTerm.Next(Kind, last.End, Words.Today);
        var days = _item is null ? new TermFields(Fields, usual.Name, usual.Start, usual.End, usual.LecturesFrom, usual.LecturesTo, isUniversity) : new TermFields(Fields, _item.Name, _item.Start, _item.End, _item.LecturesFrom, _item.LecturesTo, isUniversity || _item.LecturesFrom is not null);
        var scales = Scales.Offered(Study, isUniversity, like?.Scale).ToList();
        var scale = new Choice<string>(T("Skala", "Scale"), scales, like?.Scale ?? scales[0].Item1) { IsEnabled = !hasGrades };
        var tendency = new Choice<decimal>(T("So viel zählen + und −", "What + and − are worth"), Tendencies.Append(like?.Tendency ?? 0).Distinct().Select(value => (value, value == 0 ? T("nichts", "nothing") : Typed.Text(value))), like?.Tendency ?? Tendencies[0]);
        var weeks = new Choice<int>(T("Wechselnde Wochen", "Alternating weeks"), [(1, T("Jede Woche gleich", "The same every week")), (2, T("A und B", "A and B")), (3, T("A, B und C", "A, B and C")), (4, T("A, B, C und D", "A, B, C and D"))], like?.Weeks ?? 1);
        var letter = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var skipsFree = new ToggleSwitch { IsChecked = like?.SkipFree ?? true };
        var copies = new Choice<long?>(T("Übernehmen aus", "Take over from"), [(null, T("Nichts", "Nothing")), .. Enumerable.Reverse(terms).Select(term => ((long?)term.Id, term.Name))], isUniversity ? null : last?.Id);

        var tendencyField = Fields.Add("tendency", T("So viel zählen + und −", "What + and − are worth"), tendency);
        var letterField = Fields.Add("thisWeek", _item?.WeekMonday is { } monday ? F("Die Woche ab {0} ist", "The week of {0} is", Words.Brief(monday)) : T("Diese oder die erste Woche ist", "This week, or the first one, is"), letter);
        var skipsRow = MatFormFields.SwitchRow(T("Freie Wochen zählen nicht mit", "Weeks off do not count"), null, skipsFree, isLast: true);
        void ShowWeeks()
        {
            var isOver = days.End < Words.Today;
            (letterField.IsVisible, skipsRow.IsVisible) = (weeks.Chosen > 1 && !isOver, weeks.Chosen > 1);
            var letters = Enumerable.Range(1, weeks.Chosen).Select(week => ((int?)week, Words.Letter(week)));
            // After a term with letters a new one goes on in turn.
            letter.Content = new Choice<int?>(letterField.Label, _item is null && last is { Weeks: > 1 } ? letters.Prepend((null, T("die nächste der Reihe", "the next in turn"))) : letters, _item?.ThisWeek);
        }
        void ShowScale() => tendencyField.IsVisible = scale.Chosen == Scales.German;
        weeks.SelectionChanged += (_, _) => ShowWeeks();
        days.Changed += ShowWeeks;
        scale.SelectionChanged += (_, _) => ShowScale();
        ShowWeeks();
        ShowScale();

        var form = new StackPanel { Spacing = 16, Children =
        {
            days, MatFormFields.Pair(Fields.Add("scale", T("Skala", "Scale"), scale, hasGrades ? T("Mit eingetragenen Noten bleibt die Skala, wie sie ist.", "The scale stays as it is once there are grades.") : null), tendencyField),
            MatFormFields.Pair(Fields.Add("weeks", T("Wechselnde Wochen", "Alternating weeks"), weeks), letterField), skipsRow
        } };
        if (_item is null && terms.Count > 0) form.Children.Insert(1, Fields.Add("copyFrom", T("Übernehmen aus", "Take over from"), copies, Words.Pick(T("Fächer, Stundenplan und Zeiten. Keine Noten.", "Subjects, timetable and lesson times. No grades."), T("Module, Stundenplan und Zeiten. Keine Noten.", "Modules, timetable and times. No grades."))));

        async Task SaveAsync()
        {
            if (lettered > 0 && weeks.Chosen != _item!.Weeks && !await Dialogs.ConfirmDialog.AskAsync(Window, T("Wechselnde Wochen", "Alternating weeks"),
                Words.Pick(F("Stunden nur in manchen Wochen: {0}. Prüfe sie danach im Stundenplan.", "Lessons only in some weeks: {0}. Check them in the timetable afterwards.", lettered), F("Termine nur in manchen Wochen: {0}. Prüfe sie danach im Stundenplan.", "Classes only in some weeks: {0}. Check them in the timetable afterwards.", lettered)),
                T("Wochen trotzdem ändern", "Change the weeks anyway"), isDestructive: false)) throw new OperationCanceledException();
            await Study.SaveTermAsync(_item?.Id, days.Input(scale.Chosen, tendency.Chosen, weeks.Chosen, skipsFree.IsChecked == true, letterField.IsVisible ? ((Choice<int?>)letter.Content!).Chosen : null, _item is null ? copies.Chosen : null), Left);
        }
        Frame.Body = MatPage.FormBody(form);
        Frame.SetFooter(MatPage.FormActions(Save(SaveAsync, _back), Back(_back), _item is null || terms.Count < 2 ? null : Delete(Words.Pick(T("Halbjahr löschen", "Delete term"), T("Semester löschen", "Delete semester")),
            Words.Pick(F("„{0}“ mit allen Fächern, Stunden und Noten löschen?", "Delete “{0}” with all its subjects, lessons and grades?", _item.Name), F("„{0}“ mit allen Modulen, Terminen und Noten löschen?", "Delete “{0}” with all its modules, classes and grades?", _item.Name)), () => Study.DeleteTermAsync(_item.Id, Left), _back)));
    }

    private static StudyKind Kind => Words.IsUniversity ? StudyKind.University : StudyKind.School;
}

/// <summary>Holidays and other days off.</summary>
internal sealed class FreeDaysPage : Page
{
    private readonly Action _back;
    private readonly Chip _past;
    private readonly Button _new;

    public FreeDaysPage(MainWindow window, Action back) : base(window, T("Freie Tage", "Days off"))
    {
        _back = back;
        _past = new Chip(T("Vergangene", "Past"), new MatIconLabel { Icon = "clock", Text = T("Vergangene", "Past") }, window.Memory.ShowsPastFree);
        _past.IsCheckedChanged += (_, _) =>
        {
            window.Memory.ShowsPastFree = _past.IsOn;
            _ = LoadAsync();
        };
        Frame.AddHeaderButton(_past);
        Frame.AddHeaderButton(_new = Ui.Button("plus", T("Freie Tage eintragen", "Add days off"), New, isPrimary: true));
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    public override void New() => Open(null);

    public override Task LoadAsync()
    {
        var isPast = _past.IsOn;
        return ShowAsync(Study.Free(isPast), all => { if (isPast == _past.IsOn) Show(all, isPast); });
    }

    private void Open(FreeDays? item) => Window.Open(Place.Subjects, () => new FreeDaysForm(Window, item, () => Window.Open(Place.Subjects, () => new FreeDaysPage(Window, _back))));

    private void Show(List<FreeDays> all, bool isPast)
    {
        _new.IsVisible = all.Count > 0 || isPast;
        if (all.Count == 0)
        {
            Frame.Body = isPast ? new MatEmptyState("sun", T("Hier ist nichts.", "Nothing here."), "", null) : new MatEmptyState("sun", T("Noch keine freien Tage", "No days off yet"),
                Words.Pick(T("Trag die Ferien ein, damit die nächste Stunde stimmt.", "Add holidays, so that the next lesson is right."), T("Trag freie Tage ein, damit der nächste Termin stimmt.", "Add days off, so that the next class is right.")), Ui.Button("plus", T("Freie Tage eintragen", "Add days off"), New, isPrimary: true));
            return;
        }
        var lines = new StackPanel();
        lines.Children.AddRange(all.Select(Line));
        var card = Ui.Card(lines, 10);
        card.VerticalAlignment = VerticalAlignment.Top;
        Frame.Body = MatPage.FormBody(card);
    }

    private Control Line(FreeDays item)
    {
        var days = item.Start == item.End ? Words.ShortDay(item.Start) : $"{Words.ShortDay(item.Start)} – {Words.ShortDay(item.End)}";
        var row = GradeViews.Row(Ui.Glyph("sun"), item.Name, days, item.Start <= Words.Today && Words.Today <= item.End ? new MatStatePill(T("Jetzt", "Now"), "sun", MatTone.Success) : Ui.Glyph("chevron-right", size: 16));
        return Rows.Press(row, $"{item.Name}, {days}", () => Open(item));
    }
}

/// <summary>Days off that are new or changed.</summary>
internal sealed class FreeDaysForm : Page
{
    public FreeDaysForm(MainWindow window, FreeDays? item, Action back) : base(window, item is null ? T("Freie Tage eintragen", "Add days off") : T("Freie Tage bearbeiten", "Edit days off"))
    {
        var name = new TextBox { Text = item?.Name ?? "", MaxLength = 80, Watermark = Words.Pick(T("Osterferien", "Easter holidays"), T("Weihnachtspause", "Christmas break")) };
        var (first, last) = (new MatDateField(T("Erster Tag", "First day")), new MatDateField(T("Letzter Tag", "Last day")));
        first.Show(item?.Start ?? Words.Today);
        last.Show(item?.End ?? Words.Today);
        // They keep their length.
        var before = first.Value!.Value;
        first.Chosen += day =>
        {
            if (day is not { } to) return;
            last.Show(last.Value!.Value.AddDays(to.DayNumber - before.DayNumber));
            before = to;
        };

        Task SaveAsync() => Study.SaveFreeAsync(item?.Id, new FreeInput(name.Text ?? "", first.Value!.Value, last.Value), Left);
        Frame.Body = MatPage.FormBody(new StackPanel { Spacing = 16, Children = { Fields.Add("name", T("Name", "Name"), name), MatFormFields.Pair(Fields.Add("start", T("Erster Tag", "First day"), first), Fields.Add("end", T("Letzter Tag", "Last day"), last)) } });
        Frame.SetFooter(item is null
            ? MatPage.FormActions(Save(SaveAsync, back), Back(back), null, Ui.Button("plus", T("Speichern und weiter", "Save and next"), () => Run(async () =>
            {
                await SaveAsync();
                name.Text = "";
                name.Focus();
            })))
            : MatPage.FormActions(Save(SaveAsync, back), Back(back), Delete(T("Freie Tage löschen", "Delete days off"), F("„{0}“ löschen?", "Delete “{0}”?", item.Name), () => Study.DeleteFreeAsync(item.Id, Left), back)));
        if (item is null) AttachedToVisualTree += (_, _) => Ui.Post(() => name.Focus());
    }
}
