using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>What comes and what is over.</summary>
internal sealed class ExamsPage : Page
{
    public ExamsPage(MainWindow window) : base(window, Words.Exams) { }
}

/// <summary>One exam: the topics to check off, the deadlines, cards and grade.</summary>
internal sealed class ExamPage : Page
{
    public ExamPage(MainWindow window, long id, Action back) : base(window, Words.Exams) { }
}

/// <summary>An exam that is new or changed.</summary>
internal sealed class ExamForm : Page
{
    public ExamForm(MainWindow window, Exam? item, Action back, long? subject = null, DateOnly? day = null) : base(window, Words.Exams) { }
}
