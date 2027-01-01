using MatStudyDesktop.Core.Infrastructure;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Core.Business;

/// <summary>What is to be said next to the clock.</summary>
public sealed record Note(string Title, string Text, NotePlace Place);
public enum NotePlace { Today, Calendar, Homework }

/// <summary>
/// Reminds of events and of homework with a time, and says once an evening what is open for tomorrow. The rules are those of the server (NotificationService); only what is new in a group the
/// server alone can say. Never a grade.
/// </summary>
public sealed class Reminders(MatStudyApp app)
{
    public Task<IReadOnlyList<Note>> LookAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<Note>>([]);
    public void Forget() { }
}
