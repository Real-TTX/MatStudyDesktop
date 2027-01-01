using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Core.Business;

/// <summary>The first start, terms, subjects and days off. Whatever changes the person or their terms asks for them anew.</summary>
public sealed partial class Study
{
    public async Task StartAsync(StudyKind kind, TermInput term, IReadOnlyList<string> subjects, CancellationToken cancellationToken = default)
    {
        await SendAsync<Me>(HttpMethod.Post, "start", new { kind, term, subjects }, cancellationToken);
        await RefreshAsync(cancellationToken);
    }
    public Task SaveKindAsync(StudyKind kind, CancellationToken cancellationToken = default) => AnewAsync(SendAsync(HttpMethod.Put, "me/kind", new { kind }, cancellationToken), cancellationToken);
    public Task SaveNotificationsAsync(Notifications input, CancellationToken cancellationToken = default) => AnewAsync(SendAsync(HttpMethod.Put, "me/notifications", input, cancellationToken), cancellationToken);

    /// <summary>The oldest first.</summary>
    public Question<List<Term>> Terms() => new("terms");
    public async Task<Term> SaveTermAsync(long? id, TermInput input, CancellationToken cancellationToken = default)
    {
        var saved = await SaveAsync<Term>("terms", id, input, cancellationToken);
        await RefreshAsync(cancellationToken);
        return saved;
    }
    /// <summary>Makes the term that follows the last one.</summary>
    public async Task<Term> NextTermAsync(CancellationToken cancellationToken = default)
    {
        var made = await SendAsync<Term>(HttpMethod.Post, "terms/next", null, cancellationToken);
        await RefreshAsync(cancellationToken);
        return made;
    }
    public Task DeleteTermAsync(long id, CancellationToken cancellationToken = default) => AnewAsync(DeleteAsync("terms", id, cancellationToken), cancellationToken);
    /// <summary>Looks at another term.</summary>
    public Task ChooseTermAsync(long id, CancellationToken cancellationToken = default) => AnewAsync(SendAsync(HttpMethod.Post, $"terms/{Text(id)}/select", null, cancellationToken), cancellationToken);

    /// <param name="term">null: the one the person looks at.</param>
    public Question<List<Subject>> Subjects(long? term = null) => new(Path("subjects", ("term", (term ?? Term?.Id) is { } id ? Text(id) : null)));
    public Question<Subject> Subject(long id) => new("subjects/" + Text(id));
    public Task<Subject> SaveSubjectAsync(long? id, SubjectInput input, CancellationToken cancellationToken = default) => SaveAsync<Subject>("subjects", id, input, cancellationToken);
    /// <summary>Its lessons and grades go, homework, exams, decks and events stay without a subject.</summary>
    public Task DeleteSubjectAsync(long id, CancellationToken cancellationToken = default) => DeleteAsync("subjects", id, cancellationToken);

    /// <summary>The days off that are not over yet, the next first; or only those that are over, the latest first.</summary>
    public Question<List<FreeDays>> Free(bool past = false) => new(Path("free", ("past", past ? "true" : null)));
    public Task<FreeDays> SaveFreeAsync(long? id, FreeInput input, CancellationToken cancellationToken = default) => SaveAsync<FreeDays>("free", id, input, cancellationToken);
    public Task DeleteFreeAsync(long id, CancellationToken cancellationToken = default) => DeleteAsync("free", id, cancellationToken);

    private async Task AnewAsync(Task change, CancellationToken cancellationToken)
    {
        await change;
        await RefreshAsync(cancellationToken);
    }
}
