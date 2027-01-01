using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>Homework that is new or changed.</summary>
internal sealed class HomeworkForm : Page
{
    public HomeworkForm(MainWindow window, Homework? item, Action back, long? subject = null, DateOnly? due = null) : base(window, Words.Homework) { }
}

/// <summary>Homework to read, with its photos.</summary>
internal sealed class HomeworkView : Page
{
    public HomeworkView(MainWindow window, long id, Action back) : base(window, Words.Homework) { }
}

/// <summary>Everything that was given on one day, a field for each lesson.</summary>
internal sealed class HomeworkDayPage : Page
{
    public HomeworkDayPage(MainWindow window, DateOnly day, Action back) : base(window, Words.Homework) { }
}
