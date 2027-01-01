using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>An event: a new one, or one that is changed; whoever only looks reads it here.</summary>
internal sealed class EventPage : Page
{
    /// <summary>A new one.</summary>
    public EventPage(MainWindow window, DateOnly day, Action back) : base(window, T("Neuer Termin", "New event")) { }

    /// <param name="date">Of a series: the time that was opened.</param>
    public EventPage(MainWindow window, long id, DateOnly date, Action back) : base(window, T("Termin", "Event")) { }
}
