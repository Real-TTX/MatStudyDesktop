using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>The start: the lessons of the day, what is due, what comes.</summary>
internal sealed class TodayPage : Page
{
    public TodayPage(MainWindow window) : base(window, Words.LongDay(Words.Today)) { }
}
