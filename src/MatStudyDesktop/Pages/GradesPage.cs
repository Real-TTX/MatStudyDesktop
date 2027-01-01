using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>The averages of a term, by subject.</summary>
internal sealed class GradesPage : Page
{
    public GradesPage(MainWindow window) : base(window, T("Noten", "Grades")) { }
}

/// <summary>The grades of a subject, its average and what is needed for a target.</summary>
internal sealed class SubjectGradesPage : Page
{
    public SubjectGradesPage(MainWindow window, long subject, Action back) : base(window, T("Noten", "Grades")) { }
}

/// <summary>A grade that is new or changed.</summary>
internal sealed class GradeForm : Page
{
    public GradeForm(MainWindow window, Grade? item, long? subject, Exam? exam, Action back) : base(window, T("Note", "Grade")) { }
}

/// <summary>What the written and the oral grades of a subject are worth.</summary>
internal sealed class WeightsPage : Page
{
    public WeightsPage(MainWindow window, Subject subject, Action back) : base(window, T("Gewichtung", "Weights")) { }
}

/// <summary>The degree of a student: credits, average, target.</summary>
internal sealed class DegreePage : Page
{
    public DegreePage(MainWindow window, Action back) : base(window, T("Abschluss", "Degree")) { }
}
