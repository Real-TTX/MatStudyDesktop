using MatStudyDesktop.Core.Business;

namespace MatStudyDesktop;

/// <summary>What the pages remember while the window is open, for the term that is shown.</summary>
internal sealed class Memory
{
    private DateOnly _on = Words.Today;
    private DateOnly? _timetable, _calendar;

    public DateOnly TimetableDay { get => Chosen(ref _timetable); set => Choose(ref _timetable, value); }
    public DateOnly CalendarDay { get => Chosen(ref _calendar); set => Choose(ref _calendar, value); }
    public CalendarShow CalendarShow { get; set; }
    /// <summary>The days off that are over are shown, not those that come.</summary>
    public bool ShowsPastFree { get; set; }
    public string HomeworkSearch { get; set; } = "";
    public long? HomeworkSubject { get; set; }
    public bool ShowsDoneHomework { get; set; }
    public long? ExamsSubject { get; set; }

    /// <summary>The window may be open for days: on another one both begin with today again.</summary>
    private DateOnly Chosen(ref DateOnly? day)
    {
        if (_on != Words.Today) (_on, _timetable, _calendar) = (Words.Today, null, null);
        return day ?? Words.Today;
    }

    private void Choose(ref DateOnly? day, DateOnly to)
    {
        Chosen(ref day);
        day = to;
    }
}
