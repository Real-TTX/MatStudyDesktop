using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>The first start: school or university, the term, the subjects.</summary>
internal sealed class StartPage : Page
{
    public StartPage(MainWindow window) : base(window, T("Los geht’s", "Start")) { }
}

/// <summary>The subjects of the term.</summary>
internal sealed class SubjectsPage : Page
{
    public SubjectsPage(MainWindow window) : base(window, Words.Subjects) { }
}

/// <summary>A subject that is new or changed.</summary>
internal sealed class SubjectForm : Page
{
    public SubjectForm(MainWindow window, Subject? item, Action back) : base(window, Words.Subject) { }
}

/// <summary>All terms.</summary>
internal sealed class TermsPage : Page
{
    public TermsPage(MainWindow window, Action back) : base(window, Words.Terms) { }
}

/// <summary>A term that is new or changed.</summary>
internal sealed class TermForm : Page
{
    public TermForm(MainWindow window, Term? item, Action back) : base(window, Words.Terms) { }
}

/// <summary>Holidays and other days off.</summary>
internal sealed class FreeDaysPage : Page
{
    public FreeDaysPage(MainWindow window, Action back) : base(window, T("Freie Tage", "Days off")) { }
}

/// <summary>Days off that are new or changed.</summary>
internal sealed class FreeDaysForm : Page
{
    public FreeDaysForm(MainWindow window, FreeDays? item, Action back) : base(window, T("Freie Tage", "Days off")) { }
}
