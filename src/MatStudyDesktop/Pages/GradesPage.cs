using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>The scales of grades: which ones are offered, what they take and how a grade is said.</summary>
internal static class Scales
{
    private static readonly string[] School = ["de16", "points15", "at15", "ch61"], University = ["uni", "at15", "ch61"];

    /// <summary>A module with such a grade is passed or failed without a number.</summary>
    public const string Uni = "uni";
    /// <summary>The only one with + and −.</summary>
    public const string German = "de16";

    /// <param name="current">The one a term has stays, whatever it is.</param>
    public static IEnumerable<(string, string)> Offered(Study study, bool isUniversity, string? current = null) =>
        (study.Me?.Scales ?? []).Where(scale => (isUniversity ? University : School).Contains(scale.Scale) || scale.Scale == current).Select(scale => (scale.Scale, scale.Name));

    public static string Hint(string scale) => scale switch
    {
        Uni => T("1,0 bis 4,0 oder 5,0; ohne Note: bestanden, nicht bestanden", "1.0 to 4.0 or 5.0; without a grade: passed, not passed"), "points15" => T("0 bis 15 Punkte", "0 to 15 points"), "at15" => T("1 bis 5", "1 to 5"),
        "ch61" => T("1 bis 6, auch 4,5 oder 4,25", "1 to 6, also 4.5 or 4.25"), _ => T("1 bis 6, auch 2+, 2- oder 2-3", "1 to 6, also 2+, 2- or 2-3")
    };

    /// <summary>A target has to be passed.</summary>
    public static string TargetHint(string scale) => scale == Uni ? T("1,0 bis 4,0", "1.0 to 4.0") : Hint(scale);

    public static string Say(string value) => value switch { "passed" => T("Bestanden", "Passed"), "failed" => T("Nicht bestanden", "Not passed"), _ => value };
}

/// <summary>Numbers as a person types them: "1,5" or "1.5".</summary>
internal static class Typed
{
    /// <returns>null for an empty field.</returns>
    public static decimal? Number(TextBox box, string field)
    {
        var typed = (box.Text ?? "").Trim().Replace(',', '.');
        if (typed.Length == 0) return null;
        return decimal.TryParse(typed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) ? number : throw new FormException(field, T("Bitte eine Zahl eingeben.", "Please enter a number."));
    }

    public static int? Whole(TextBox box, string field) => Number(box, field) is not { } number ? null : number == Math.Floor(number) && number < 10000 ? (int)number : throw new FormException(field, T("Bitte eine ganze Zahl eingeben.", "Please enter a whole number."));
    public static string Text(decimal? number) => number?.ToString("0.##", Culture) ?? "";
}

/// <summary>What the pages about grades have in common.</summary>
internal static class GradeViews
{
    public static TextBlock Big(string text, double size = MatTokens.Type.Fs3xl) => new TextBlock { Text = text, FontSize = size, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center }.Use(TextBlock.ForegroundProperty, "Mat.Text");

    /// <summary>An average as the server writes it, or a quiet line for none.</summary>
    public static TextBlock Average(string? average, double size, string colour = "Mat.Text") => average is null ? Big("–", MatTokens.Type.FsXl).Use(TextBlock.ForegroundProperty, "Mat.TextFaint") : Big(average, size).Use(TextBlock.ForegroundProperty, colour);

    /// <summary>Something in front, a title, a quiet line below and something at the end, for a line one can press.</summary>
    public static Grid Row(Control lead, string title, string details, Control? end = null)
    {
        var row = Ui.Row(lead, title, details, end);
        row.Margin = default;
        ((TextBlock)((Panel)row.Children[1]).Children[0]).Use(TextBlock.ForegroundProperty, "Mat.Text").FontWeight = FontWeight.Medium;
        return row;
    }

    /// <summary>What there is to say about a subject: passed or not, and the target.</summary>
    public static IEnumerable<Control> Pills(SubjectAverage item)
    {
        if (item.State is { } state) yield return state switch
        {
            ModuleState.Passed => new MatStatePill(Scales.Say("passed"), "check", MatTone.Success), ModuleState.Failed => new MatStatePill(Scales.Say("failed"), "x-circle", MatTone.Danger), _ => new MatStatePill(T("Offen", "Open"), "clock", MatTone.Muted)
        };
        if (item.Target is { } target) yield return item.Reached == true ? new MatStatePill(F("Wunschnote {0} erreicht", "Target grade {0} reached", target), "check", MatTone.Success) : new MatStatePill(F("Wunschnote {0}", "Target grade {0}", target), "star", item.Reached == false ? MatTone.Warning : MatTone.Muted);
    }

    public static string Details(SubjectAverage item)
    {
        List<string> details = [item.Count == 0 ? T("noch keine Note", "no grade yet") : F("Noten: {0}", "Grades: {0}", item.Count)];
        if (item.Attempts is > 0 and var attempts) details.Add(item.MaxAttempts is { } most ? F("Versuch {0} von {1}", "attempt {0} of {1}", attempts, most) : F("Versuch {0}", "attempt {0}", attempts));
        return string.Join(" · ", details);
    }

    public static ScrollViewer Scroll(Control content)
    {
        content.Margin = new Thickness(0, 0, 16, 8);
        return new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = content };
    }

    /// <summary>The credits of a degree, its average and what is needed for the target.</summary>
    public static StackPanel Degree(Degree degree)
    {
        var credits = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Big(Typed.Text(degree.Earned)), Ui.Text(degree.Goal is { } goal ? F("von {0} ECTS", "of {0} credits", goal) : T("ECTS", "credits"), "MatText.Muted", wraps: false) } };
        credits.Children[1].VerticalAlignment = VerticalAlignment.Center;
        var average = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Ui.Text(T("Gesamt", "Overall"), "MatText.Muted", wraps: false), Average(degree.Average, MatTokens.Type.Fs3xl) } };
        average.Children[0].VerticalAlignment = VerticalAlignment.Center;
        var all = new StackPanel { Spacing = 8, Margin = new Thickness(10, 0, 10, 8), Children = { new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { credits, average.Cell(0, 1) } } } };
        if (degree.Goal is { } most) all.Children.Add(new ProgressBar { Minimum = 0, Maximum = most, Value = (double)Math.Min(degree.Earned, most), Height = 8, MinHeight = 8, CornerRadius = new CornerRadius(4) }.Use(TemplatedControl.BackgroundProperty, "Mat.Surface3").Named(F("{0} von {1} ECTS", "{0} of {1} credits", Typed.Text(degree.Earned), most)));
        if (degree.Running > 0) all.Children.Add(Ui.Text(F("{0} laufen", "{0} running", Typed.Text(degree.Running)), "MatText.Muted"));
        if (Chance(degree) is { } chance) all.Children.Add(Ui.Text(chance).Use(TextBlock.ForegroundProperty, "Mat.Text"));
        return all;
    }

    private static string? Chance(Degree degree) => (degree.Target, degree.Need) switch
    {
        (null, _) or (_, null) => null,
        (var target, { Value: null } need) => need.Kind == NeedKind.AlreadySafe ? F("Du hast deine Wunschnote {0} erreicht.", "You have reached your target grade {0}.", target) : F("Alle ECTS sind geschafft, die Wunschnote {0} ist verfehlt.", "All credits are earned, the target grade {0} is missed.", target),
        (var target, { Kind: NeedKind.AlreadySafe }) => F("Für {0} reicht es, den Rest zu bestehen.", "Passing the rest is enough for {0}.", target),
        (var target, { Kind: NeedKind.OutOfReach } need) => F("{0} ist nicht mehr zu schaffen. Bestenfalls wird es {1}.", "{0} is out of reach. The best possible is {1}.", target, need.Average),
        var (target, need) => F("Für {0} brauchst du ab jetzt im Schnitt {1}.", "For {0} you need {1} on average from now on.", target, need.Value)
    };
}

/// <summary>The averages of a term, by subject.</summary>
internal sealed class GradesPage : Page
{
    private TermGrades? _grades;
    private Degree? _degree;

    public GradesPage(MainWindow window) : base(window, T("Noten", "Grades")) => Frame.AddHeaderButton(Ui.Button("plus", T("Neue Note", "New grade"), New, isPrimary: true));

    public override void New()
    {
        if (_grades is { Subjects.Count: > 0 }) Window.Open(Place.Grades, () => new GradeForm(Window, null, null, null, Here));
    }

    public override async Task LoadAsync()
    {
        await ShowAsync(Study.Grades(), grades =>
        {
            _grades = grades;
            Draw();
        });
        if (Words.IsUniversity) await ShowAsync(Study.Degree(), degree =>
        {
            _degree = degree;
            Draw();
        });
    }

    private void Here() => Window.Go(Place.Grades);

    private void Draw()
    {
        if (_grades is not { } grades) return;
        Frame.ShowTools(grades.Subjects.Count > 0);
        var isEmpty = grades.Subjects.All(subject => subject.Count == 0);
        if (grades.Subjects.Count == 0)
        {
            Frame.Body = new MatEmptyState("book", Words.Pick(T("Noch keine Fächer", "No subjects yet"), T("Noch keine Module", "No modules yet")), Words.Pick(T("Jede Note gehört zu einem Fach.", "Every grade belongs to a subject."), T("Jede Note gehört zu einem Modul.", "Every grade belongs to a module.")),
                Ui.Button("plus", Words.Pick(T("Neues Fach", "New subject"), T("Neues Modul", "New module")), () => Window.Open(Place.Subjects, () => new SubjectForm(Window, null, Here)), isPrimary: true));
            return;
        }
        if (isEmpty && !Words.IsUniversity)
        {
            // The button of the empty page is the only one then.
            Frame.ShowTools(false);
            Frame.Body = new MatEmptyState("bar-chart", T("Noch keine Noten", "No grades yet"), T("Trag eine ein, dann siehst du deinen Schnitt.", "Enter one to see your average."), Ui.Button("plus", T("Neue Note", "New grade"), New, isPrimary: true));
            return;
        }

        var cards = new CardGrid(232);
        cards.Children.AddRange(grades.Subjects.Select(Card));
        var top = new CardGrid(300, 16, _degree is null ? 1 : 2) { Children = { Average(grades, isEmpty) } };
        if (_degree is { } degree)
        {
            var change = Ui.Link(degree.Goal is null ? T("Ziel setzen", "Set a goal") : T("Ziel ändern", "Change the goal"), () => Window.Open(Place.Grades, () => new DegreePage(Window, Here)));
            top.Children.Add(Rows.Card("book", T("Studium", "Degree"), [GradeViews.Degree(degree)], change));
        }
        Frame.Body = GradeViews.Scroll(new StackPanel { Spacing = 16, Children = { top, cards } });
    }

    private static Border Average(TermGrades grades, bool isEmpty)
    {
        var words = Ui.Text(isEmpty ? T("Trag eine Note ein, dann siehst du deinen Schnitt.", "Enter a grade to see your average.") : Words.Pick(T("Aus den gerundeten Noten deiner Fächer.", "From the rounded grades of your subjects."), T("Aus den bestandenen Modulen.", "From the modules you have passed.")), "MatText.Muted");
        var number = GradeViews.Average(grades.Average, 44, "Mat.AccentText").AtLeft();
        if (Words.IsUniversity) return Rows.Card("bar-chart", T("Dieses Semester", "This semester"), [new StackPanel { Spacing = 2, Margin = new Thickness(10, 0, 10, 8), Children = { number, words } }]);
        var beside = new StackPanel { Spacing = 2, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(T("Schnitt", "Average"), "MatText.SectionTitle", wraps: false), words } };
        return Ui.Card(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(10, 0), Children = { number, beside.Cell(0, 1) } }, 10);
    }

    private Control Card(SubjectAverage item)
    {
        var dot = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Background = Ui.Colour(item.Subject.Color), VerticalAlignment = VerticalAlignment.Center };
        var name = Ui.Text(item.Subject.Name, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        (name.FontWeight, name.Margin, name.VerticalAlignment) = (FontWeight.SemiBold, new Thickness(10, 0), VerticalAlignment.Center);
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 36, Children = { dot, name.Cell(0, 1), GradeViews.Average(item.Average, MatTokens.Type.Fs2xl).Cell(0, 2) } };
        // A module has more to say: that goes below.
        var pills = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, MinHeight = 26, Margin = new Thickness(0, Words.IsUniversity ? 6 : 0, 0, 0) };
        pills.Children.AddRange(GradeViews.Pills(item));
        var details = GradeViews.Details(item);
        var quiet = Ui.Text(details, "MatText.Muted", wraps: false);
        quiet.VerticalAlignment = VerticalAlignment.Center;
        Panel below = Words.IsUniversity ? new StackPanel { Children = { quiet, pills } } : new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { quiet, pills.Cell(0, 1) } };
        var words = $"{item.Subject.Name}: {item.Average ?? "–"}, {string.Join(", ", pills.Children.OfType<MatStatePill>().Select(pill => pill.Text).Prepend(details))}";
        var open = Rows.Press(new StackPanel { Spacing = 2, Children = { head, below } }, words, () => Window.Open(Place.Grades, () => new SubjectGradesPage(Window, item.Subject.Id!.Value, Here)));
        return Ui.Card(open, 5);
    }
}

/// <summary>The grades of a subject, its average and what is needed for a target.</summary>
internal sealed class SubjectGradesPage : Page
{
    private readonly long _id;
    private readonly Action _back;
    private Control? _need;
    private Action _askAgain = () => { };
    private SubjectGrades? _shown;

    public SubjectGradesPage(MainWindow window, long subject, Action back) : base(window, T("Noten", "Grades"))
    {
        (_id, _back) = (subject, back);
        Frame.AddHeaderButton(Ui.Button("plus", T("Neue Note", "New grade"), New, isPrimary: true));
        Frame.SetFooter(new MatActionBar { Children = { Back(back), Ui.Button("sliders", T("Wunschnote und Gewichte", "Target grade and weights"), () => Run(async () =>
        {
            var item = await KnownAsync(Study.Subject(_id));
            Window.Open(Place.Grades, () => new WeightsPage(Window, item, Here));
        })) } });
    }

    public override void New() => Window.Open(Place.Grades, () => new GradeForm(Window, null, _id, null, Here));

    public override Task LoadAsync() => ShowAsync(Study.SubjectGrades(_id), Show);

    private void Here() => Window.Open(Place.Grades, () => new SubjectGradesPage(Window, _id, _back));

    private void Show(SubjectGrades all)
    {
        var (before, item) = (_shown, all.Summary);
        _shown = all;
        Frame.Title = item.Subject.Name;

        var left = new StackPanel { Spacing = 16 };
        // Only where more is better: an axis begins at nothing, and a better German grade would be a falling line.
        var numbers = all.Grades.Where(grade => grade.Number is not null).Reverse().ToList();
        if (Term.Scale is "points15" or "ch61" && numbers.Count >= 3)
            left.Children.Add(Rows.Card("chart-line", T("Verlauf", "Over time"), [new MatChart(T("Verlauf", "Over time"))
            {
                PlotHeight = 150, OffersTable = false, Margin = new Thickness(10, 0, 10, 6), Data = new MatChartData(MatChartKind.Line, [.. numbers.Select(grade => Words.Brief(grade.Date))], [new MatChartSeries(T("Note", "Grade"), [.. numbers.Select(grade => grade.Number!.Value)], [.. numbers.Select(grade => grade.Value)])])
            }]));
        left.Children.Insert(0, Rows.Card("list", T("Noten", "Grades"), all.Grades.Count == 0 ? [Rows.Nothing(T("Trag eine ein, dann siehst du deinen Schnitt.", "Enter one to see your average."))] : all.Grades.Select(grade => Line(grade, all.Categories))));

        var pills = new WrapPanel { ItemSpacing = 6, LineSpacing = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        pills.Children.AddRange(GradeViews.Pills(item));
        var number = GradeViews.Average(item.Average, 44, "Mat.AccentText");
        var summary = new List<Control> { new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(10, 0), Children = { number, pills.Cell(0, 1) } } };
        var details = GradeViews.Details(item);
        summary.Add(Rows.Nothing(item.Final is { } final && item.State is null ? F("Gerundet {0} · {1}", "Rounded {0} · {1}", final, details) : details));
        if (all.Categories.Any(category => category.Id is not null)) summary.AddRange(all.Categories.Select(Part));
        var right = new StackPanel { Spacing = 16, Children = { Rows.Card("bar-chart", T("Schnitt", "Average"), summary) } };
        if (item.State != ModuleState.Passed)
        {
            // What is typed there stays while the grades change; another grade means another answer.
            if (_need is null || !before!.Categories.Select(part => (part.Id, part.Name)).SequenceEqual(all.Categories.Select(part => (part.Id, part.Name)))) _need = Need(item, all.Categories);
            else _askAgain();
            (_need.Parent as Panel)?.Children.Remove(_need);
            right.Children.Add(_need);
        }
        Frame.Body = GradeViews.Scroll(new SideBySide(left, right, 660, 0.56, 16));
    }

    private Control Line(Grade grade, IReadOnlyList<CategoryAverage> categories)
    {
        var part = categories.FirstOrDefault(category => category.Id is not null && category.Id == grade.Category)?.Name;
        List<string> details = [Words.ShortDay(grade.Date)];
        if (grade.Title is { Length: > 0 } && part is not null) details.Add(part);
        if (grade.Weight != 1) details.Add(F("zählt {0}×", "counts {0}×", Typed.Text(grade.Weight)));
        if (!grade.Counts) details.Add(T("zählt nicht", "does not count"));
        Control value = grade.Value is "passed" or "failed" ? new MatIcon { Icon = grade.Value == "passed" ? "check" : "x-circle", Size = 20, HorizontalAlignment = HorizontalAlignment.Center }.Use(MatIcon.ForegroundProperty, grade.Value == "passed" ? "Mat.SuccessText" : "Mat.DangerText") : new TextBlock { Text = grade.Value, FontSize = MatTokens.Type.FsLg, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center }.Use(TextBlock.ForegroundProperty, grade.Counts ? "Mat.Text" : "Mat.TextFaint");
        value.VerticalAlignment = VerticalAlignment.Center;
        var box = new Border { MinWidth = 52, Height = 40, CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 0), Child = value, Background = Ui.Colour(_shown!.Summary.Subject.Color, 0.16) };
        var title = grade.Title is { Length: > 0 } words ? words : part ?? T("Note", "Grade");
        var row = GradeViews.Row(box, title, string.Join(" · ", details), Ui.Glyph("chevron-right", size: 16));
        return Rows.Press(row, $"{Scales.Say(grade.Value)}: {title}, {string.Join(", ", details)}", () => Window.Open(Place.Grades, () => new GradeForm(Window, grade, _id, null, Here)));
    }

    private static Border Part(CategoryAverage part)
    {
        var name = Ui.Text(part.Name ?? T("Ohne Bereich", "Without a part"), wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,64"), Margin = new Thickness(0, 9), Children = { name, Ui.Text(F("zählt {0}×", "counts {0}×", Typed.Text(part.Weight)), "MatText.Muted", wraps: false).Cell(0, 1), new TextBlock { Text = part.Average ?? "–", FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Right }.Use(TextBlock.ForegroundProperty, "Mat.Text").Cell(0, 2) } };
        return new Border { Child = row, Margin = new Thickness(10, 0), BorderThickness = new Thickness(0, 1, 0, 0) }.Use(Border.BorderBrushProperty, "Mat.Border");
    }

    /// <summary>Asks the server which grade is needed; at once when the subject has a target.</summary>
    private Border Need(SubjectAverage item, IReadOnlyList<CategoryAverage> categories)
    {
        Fields.RemoveWhere(_ => true);
        var target = new TextBox { Text = item.Target ?? "", MaxLength = 10 };
        var weight = new TextBox { Text = "1", MaxLength = 10 };
        var parts = categories.Where(category => category.Id is not null).ToList();
        var part = new Choice<long?>(T("Die nächste Note ist", "The next grade is"), parts.Select(category => (category.Id, category.Name ?? "")), parts.FirstOrDefault()?.Id);

        var answer = new ContentControl();

        async Task AskAsync()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(target.Text)) throw new FormException("target", T("Bitte ausfüllen.", "Please fill this in."));
                answer.Content = Answer(await KnownAsync(Study.Need(_id, Typed.Number(weight, "weight") ?? 1, parts.Count > 0 ? part.Chosen : null, target.Text)));
            }
            catch
            {
                answer.Content = null;
                throw;
            }
        }
        _askAgain = () => { if (answer.Content is not null) Run(AskAsync); };
        var form = new StackPanel { Spacing = 14, Margin = new Thickness(10, 0, 10, 8) };
        form.Children.Add(MatFormFields.Pair(Fields.Add("target", T("Wunschnote", "Target grade"), target, Scales.TargetHint(Term.Scale)), Fields.Add("weight", T("Gewicht", "Weight"), weight, T("2 zählt doppelt.", "2 counts twice."))));
        var go = Ui.Button("calculator", T("Berechnen", "Calculate"), () => Run(AskAsync)).AtLeft();
        if (parts.Count > 0)
        {
            // Beside the field, at the height of its box.
            (go.VerticalAlignment, go.Margin) = (VerticalAlignment.Top, new Thickness(12, 23, 0, 0));
            form.Children.Add(new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { Fields.Add("category", T("Die nächste Note ist", "The next grade is"), part), go.Cell(0, 1) } });
        }
        else form.Children.Add(go);
        form.Children.Add(answer);
        foreach (var box in new[] { target, weight }) box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Run(AskAsync); };
        part.SelectionChanged += (_, _) => _askAgain();
        if (item.Target is not null) Run(AskAsync);
        return Rows.Card("help-circle", T("Was brauche ich?", "What do I need?"), [form]);
    }

    private static Border Answer(Need need)
    {
        var (title, colour) = need.Kind switch
        {
            NeedKind.AlreadySafe => (Words.Pick(T("Jede Note reicht", "Any grade is enough"), T("Bestehen reicht", "Any pass is enough")), MatTone.Success), NeedKind.OutOfReach => (T("Mit einer Note nicht zu schaffen", "Not possible with one grade"), MatTone.Warning),
            _ => (T("Du brauchst mindestens", "You need at least"), MatTone.Info)
        };
        var words = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(title), Ui.Text(need.Kind == NeedKind.Need ? F("Dein Schnitt ist dann {0}.", "Your average is then {0}.", need.Average) : F("Mit einer {0} ist dein Schnitt {1}.", "With a {0} your average is {1}.", need.Value, need.Average), "MatText.Muted") } };
        ((TextBlock)words.Children[0]).FontWeight = FontWeight.SemiBold;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { words } };
        if (need.Kind == NeedKind.Need) row.Children.Add(GradeViews.Big(need.Value ?? "").Cell(0, 1));
        foreach (var text in words.Children.OfType<TextBlock>().Concat(row.Children.OfType<TextBlock>())) text.Use(TextBlock.ForegroundProperty, MatTones.Text(colour));
        var card = new Border { Child = row, Padding = new Thickness(14, 10), CornerRadius = new CornerRadius(10) }.Use(Border.BackgroundProperty, MatTones.Background(colour));
        Avalonia.Automation.AutomationProperties.SetLiveSetting(card, Avalonia.Automation.AutomationLiveSetting.Polite);
        return card;
    }
}

/// <summary>A grade that is new or changed.</summary>
internal sealed class GradeForm : Page
{
    private readonly Grade? _item;
    private readonly long? _subject;
    private readonly Exam? _exam;
    private readonly Action _back;
    private bool _isShown;

    /// <param name="subject">The one a new grade belongs to.</param>
    /// <param name="exam">The one a new grade is for.</param>
    public GradeForm(MainWindow window, Grade? item, long? subject, Exam? exam, Action back) : base(window, item is null ? T("Neue Note", "New grade") : T("Note bearbeiten", "Edit grade"))
    {
        (_item, _subject, _exam, _back) = (item, item?.Subject ?? exam?.Subject?.Id ?? subject, exam, back);
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    public override Task LoadAsync() => _isShown ? Task.CompletedTask : TryAsync(async () =>
    {
        var subjects = await KnownAsync(Study.Subjects());
        List<Exam> exams = [];
        if (Study.Has("exams") && Term.Start <= Words.Today) exams = [.. (await KnownAsync(Study.Exams(Term.Start, Words.Today))).OrderByDescending(exam => exam.Date)];
        if (_exam is not null && exams.All(exam => exam.Id != _exam.Id)) exams.Insert(0, _exam);
        _isShown = true;
        Edit(subjects, exams);
    }, isAsking: true);

    private void Edit(List<Subject> subjects, List<Exam> exams)
    {
        var isUniversity = Words.IsUniversity;
        var subject = Controls.Choices.Subject(subjects, _subject, subjects.Exists(one => one.Id == _subject) ? null : T("Bitte wählen", "Please choose"));
        var value = new TextBox { Text = _item is null ? "" : _item.Value is "passed" or "failed" ? Scales.Say(_item.Value) : _item.Value, MaxLength = 20 };
        var part = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        var weight = new TextBox { Text = Typed.Text(_item?.Weight ?? 1), MaxLength = 10 };
        var date = new MatDateField(T("Datum", "Date"));
        date.Show(_item?.Date ?? (_exam?.Date < Words.Today ? _exam.Date : Words.Today));
        var title = new TextBox { Text = _item?.Title ?? (_exam?.Title is { Length: > 120 } words ? words[..120] : _exam?.Title) ?? "", MaxLength = 120, Watermark = Words.Pick(T("z. B. Vokabeltest", "e.g. vocabulary test"), T("z. B. Klausur", "e.g. written exam")) };
        var set = _item?.Exam ?? _exam?.Id;
        // An exam of another time is not in the list; the grade keeps it.
        var choices = exams.Select(exam => ((long?)exam.Id, $"{exam.Title} ({Words.Brief(exam.Date)})")).ToList();
        if (set is not null && exams.TrueForAll(exam => exam.Id != set)) choices.Insert(0, (set, _item?.Title ?? T("Frühere", "Earlier one")));
        var exam = new Choice<long?>(Words.Pick(T("Arbeit", "Test"), T("Prüfung", "Exam")), choices.Prepend((null, T("Keine", "None"))), set);
        var counts = new ToggleSwitch { IsChecked = _item?.Counts ?? true };
        var isAttempt = new ToggleSwitch { IsChecked = _item?.IsAttempt ?? true };
        var notes = new TextBox { Text = _item?.Notes ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 84, MaxLength = 2000 };

        var partField = Fields.Add("category", T("Zählt zu", "Counts for"), part);
        var weightField = Fields.Add("weight", T("Gewicht", "Weight"), weight, T("2 zählt doppelt.", "2 counts twice."));
        var parts = MatFormFields.Pair(partField, weightField);
        void ShowParts()
        {
            var categories = subjects.Find(one => one.Id == subject.Chosen)?.Categories ?? [];
            part.Content = new Choice<long?>(T("Zählt zu", "Counts for"), [.. categories.Select(category => ((long?)category.Id, category.Name)), .. _item is { Category: null } ? new (long?, string)[] { (null, T("Ohne Bereich", "Without a part")) } : []], _item is { } old && old.Subject == subject.Chosen ? old.Category : categories.FirstOrDefault()?.Id);
            partField.IsVisible = categories.Count > 0;
            Grid.SetColumn(weightField, categories.Count > 0 ? 2 : 0);
        }
        subject.SelectionChanged += (_, _) => ShowParts();
        ShowParts();

        var form = new StackPanel { Spacing = 16, Children = { MatFormFields.Pair(Fields.Add("subject", Words.Subject, subject), Fields.Add("value", T("Note", "Grade"), value, Scales.Hint(Term.Scale))), parts, MatFormFields.Pair(Fields.Add("title", T("Wofür", "What for"), title), Fields.Add("date", T("Datum", "Date"), date)) } };
        if (choices.Count > 0) form.Children.Add(Fields.Add("exam", Words.Pick(T("Arbeit", "Test"), T("Prüfung", "Exam")), exam));
        var switches = new StackPanel { Children = { MatFormFields.SwitchRow(T("Zählt für den Schnitt", "Counts for the average"), null, counts, isLast: !isUniversity) } };
        if (isUniversity) switches.Children.Add(MatFormFields.SwitchRow(T("Zählt als Versuch", "Counts as an attempt"), null, isAttempt, isLast: true));
        form.Children.Add(switches);
        form.Children.Add(Fields.Add("notes", T("Notizen", "Notes"), notes));

        Task SaveAsync()
        {
            var of = subject.Chosen ?? throw new FormException("subject", T("Bitte wähle etwas aus der Liste.", "Choose something from the list."));
            var category = partField.IsVisible ? ((Choice<long?>)part.Content!).Chosen : null;
            return Study.SaveGradeAsync(_item?.Id, new GradeInput(of, category, value.Text ?? "", Typed.Number(weight, "weight") ?? 1, counts.IsChecked == true, isUniversity && isAttempt.IsChecked == true, title.Text, date.Value ?? Words.Today, exam.Chosen, notes.Text), Left);
        }

        Frame.Body = MatPage.FormBody(form);
        Frame.SetFooter(MatPage.FormActions(Save(SaveAsync, _back), Back(_back), _item is null ? null : Delete(T("Note löschen", "Delete grade"), T("Der Schnitt ändert sich.", "The average changes."), () => Study.DeleteGradeAsync(_item.Id, Left), _back)));
        if (_item is null) Ui.Post(() => (subject.Chosen is null ? (Control)subject : value).Focus());
    }
}

/// <summary>What the written and the oral grades of a subject are worth, and its target.</summary>
internal sealed class WeightsPage : Page
{
    private const int Most = 6;
    private readonly StackPanel _rows = new() { Spacing = 8 };
    private readonly Button _add;

    public WeightsPage(MainWindow window, Subject subject, Action back) : base(window, T("Gewichte", "Weights"), subject.Name)
    {
        var target = new TextBox { Text = subject.Target ?? "", MaxLength = 10, Width = 180 }.AtLeft();
        _add = Ui.Button("plus", T("Bereich hinzufügen", "Add a part"), () =>
        {
            Add(null, "", null);
            _rows.Children[^1].GetLogicalDescendants().OfType<TextBox>().First().Focus();
        }).AtLeft();
        foreach (var category in subject.Categories) Add(category.Id, category.Name, category.Weight);
        ShowAdd();

        async Task SaveAsync()
        {
            var parts = _rows.Children.Select(row => (Id: (long?)row.Tag, Boxes: row.GetLogicalDescendants().OfType<TextBox>().ToList())).Where(row => row.Boxes.Any(box => !string.IsNullOrWhiteSpace(box.Text)))
                .Select(row => new CategoryInput(row.Id, row.Boxes[0].Text ?? "", Typed.Number(row.Boxes[1], "categories") ?? 1)).ToList();
            var wanted = string.IsNullOrWhiteSpace(target.Text) ? null : target.Text.Trim();
            if (wanted != subject.Target) await Study.SaveSubjectAsync(subject.Id, new SubjectInput(subject.Term, subject.Name, subject.Short, subject.Color, subject.Teacher, subject.Room, subject.Notes, subject.Group, subject.Factor, subject.Counts, wanted, subject.Credits, subject.MaxAttempts), Left);
            await Study.SaveCategoriesAsync(subject.Id, parts, Left);
        }

        var hint = Words.Pick(T("Zum Beispiel Schriftlich 2 und Mündlich 1: Schriftlich zählt doppelt.", "For example Written 2 and Oral 1: written counts twice."), T("Zum Beispiel Klausur 60 und Hausarbeit 40. Jeder Teil muss bestanden sein.", "For example Exam 60 and Paper 40. Each part has to be passed."));
        Frame.Body = MatPage.FormBody(new StackPanel { Spacing = 20, Children = { Fields.Add("target", T("Wunschnote", "Target grade"), target, Scales.TargetHint(Term.Scale)), new StackPanel { Spacing = 10, Children = { Fields.Add("categories", T("Gewichte", "Weights"), _rows, hint), _add } } } }, 560);
        Frame.SetFooter(MatPage.FormActions(Save(SaveAsync, back), Back(back)));
    }

    private void Add(long? id, string name, decimal? weight)
    {
        var what = new TextBox { Text = name, MaxLength = 40, Watermark = Words.Pick(T("Schriftlich", "Written"), T("Klausur", "Exam")) }.Named(T("Bereich", "Part"));
        var worth = new TextBox { Text = Typed.Text(weight), MaxLength = 10, Watermark = "1", Margin = new Thickness(10, 0, 6, 0) }.Named(T("Gewicht", "Weight"));
        Grid row = null!;
        row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,110,Auto"), Tag = id, Children = { what, worth.Cell(0, 1), Ui.Icon("trash", T("Bereich entfernen", "Remove the part"), () =>
        {
            _rows.Children.Remove(row);
            ShowAdd();
        }).Cell(0, 2) } };
        _rows.Children.Add(row);
        ShowAdd();
    }

    private void ShowAdd() => _add.IsVisible = _rows.Children.Count < Most;
}

/// <summary>The degree of a student: credits, average, target.</summary>
internal sealed class DegreePage : Page
{
    private readonly Action _back;
    private bool _isShown;

    public DegreePage(MainWindow window, Action back) : base(window, T("Studium", "Degree"))
    {
        _back = back;
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    public override Task LoadAsync() => _isShown ? Task.CompletedTask : TryAsync(async () =>
    {
        var degree = await KnownAsync(Study.Degree());
        _isShown = true;
        Edit(degree);
    }, isAsking: true);

    private void Edit(Degree degree)
    {
        var goal = new TextBox { Text = Typed.Text(degree.Goal), MaxLength = 5, Watermark = "180" };
        var target = new TextBox { Text = degree.Target ?? "", MaxLength = 10 };
        var decimals = new Choice<int>(T("Abschlussnote mit", "Final grade with"), [(1, T("Einer Nachkommastelle", "One decimal")), (2, T("Zwei Nachkommastellen", "Two decimals"))], degree.Decimals);
        var rounds = new Choice<bool>(T("Weitere Stellen", "Further decimals"), [(false, T("Abschneiden", "Cut off")), (true, T("Runden", "Round"))], degree.Rounds);
        var form = new StackPanel
        {
            Spacing = 16, Children =
            {
                Rows.Card("book", T("Stand", "So far"), [GradeViews.Degree(degree)]),
                MatFormFields.Pair(Fields.Add("goal", T("ECTS bis zum Abschluss", "Credits you need"), goal), Fields.Add("target", T("Wunschnote", "Target grade"), target, Scales.TargetHint(degree.Scale))),
                MatFormFields.Pair(Fields.Add("decimals", T("Abschlussnote mit", "Final grade with"), decimals), Fields.Add("rounds", T("Weitere Stellen", "Further decimals"), rounds, T("Das steht in deiner Prüfungsordnung.", "Your examination rules say which.")))
            }
        };
        Frame.Body = MatPage.FormBody(form);
        Frame.SetFooter(MatPage.FormActions(Save(() => Study.SaveDegreeAsync(new DegreeInput(Typed.Whole(goal, "goal"), string.IsNullOrWhiteSpace(target.Text) ? null : target.Text.Trim(), decimals.Chosen, rounds.Chosen), Left), _back), Back(_back)));
    }
}
