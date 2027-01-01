using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>A lesson of the plan: a new one, or one that is changed from a day on or always.</summary>
internal sealed class LessonPage : Page
{
    public LessonPage(MainWindow window, Lesson? lesson, DateOnly day, TimeOnly? start, Action back) : base(window, T("Stunde", "Lesson")) { }
}

/// <summary>One lesson on one day: cancel, change, move, or as planned again.</summary>
internal sealed class SlotPage : Page
{
    public SlotPage(MainWindow window, Slot slot, Action back) : base(window, slot.Subject.Name) { }
}

/// <summary>A lesson that takes place only once.</summary>
internal sealed class ExtraLessonPage : Page
{
    public ExtraLessonPage(MainWindow window, DateOnly day, Slot? slot, Action back) : base(window, T("Zusätzliche Stunde", "Extra lesson")) { }
}

/// <summary>When the lessons of a day begin and end.</summary>
internal sealed class PeriodsPage : Page
{
    public PeriodsPage(MainWindow window, Action back) : base(window, T("Stundenzeiten", "Lesson times")) { }
}
