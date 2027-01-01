using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>The week as it really is: lessons, what is different, days off.</summary>
internal sealed class TimetablePage : Page
{
    public TimetablePage(MainWindow window) : base(window, T("Stundenplan", "Timetable")) { }
}
