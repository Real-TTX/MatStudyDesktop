namespace MatStudyDesktop.Core.Models;

/// <summary>Where the planner is kept: a MatStudy of its own, or MatCloud, whose app MatStudy is.</summary>
public enum StudyHost
{
    Own,
    Cloud
}

/// <summary>What the person has set on this computer.</summary>
public sealed record AppSettings
{
    /// <summary>The address of MatStudy; empty as long as this computer is not connected to one.</summary>
    public string Server { get; init; } = "";
    /// <summary>What answers at <see cref="Server"/>.</summary>
    public StudyHost Host { get; init; }
    /// <summary>The address the person signs in with.</summary>
    public string Account { get; init; } = "";
    public string AccountName { get; init; } = "";
    /// <summary>"de", "en" or empty for the language of the system.</summary>
    public string Language { get; init; } = "";
    /// <summary>"light", "dark" or empty for the one of the system.</summary>
    public string Theme { get; init; } = "";
    public bool TellsReminders { get; init; } = true;
    /// <summary>The message of an evening: what is open for tomorrow.</summary>
    public bool TellsEvening { get; init; } = true;
    /// <summary>The day it was said last.</summary>
    public DateOnly? LastEvening { get; init; }
    /// <summary>The reminders that were said, and on which day.</summary>
    public IReadOnlyDictionary<string, DateOnly> Told { get; init; } = new Dictionary<string, DateOnly>();
    public bool UpdatesItself { get; init; } = true;
    public bool IsMenuFolded { get; init; }
    public WindowPlace? Window { get; init; }
}

/// <summary>Where the window was, in the words of MatDesktop.</summary>
public sealed record WindowPlace(int? X, int? Y, double Width, double Height, string Mode = "Normal");
