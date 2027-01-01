using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>A month with what is on its days, and beside it everything of the chosen day.</summary>
internal sealed class CalendarPage : Page
{
    public CalendarPage(MainWindow window) : base(window, T("Kalender", "Calendar")) { }
}
