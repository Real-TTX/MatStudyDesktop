using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Core.Business;

/// <summary>Grades, averages and the degree. Only ever the person's own.</summary>
public sealed partial class Study
{
    public Question<TermGrades> Grades(long? term = null) => new(Path("grades", ("term", (term ?? Term?.Id) is { } id ? Text(id) : null)));
    public Question<SubjectGrades> SubjectGrades(long subject) => new("grades/subject/" + Text(subject));
    public Task<Grade> SaveGradeAsync(long? id, GradeInput input, CancellationToken cancellationToken = default) => SaveAsync<Grade>("grades", id, input, cancellationToken);
    public Task DeleteGradeAsync(long id, CancellationToken cancellationToken = default) => DeleteAsync("grades", id, cancellationToken);
    /// <summary>All of them; the grades of a missing one lose it.</summary>
    public Task<List<GradeCategory>> SaveCategoriesAsync(long subject, IReadOnlyList<CategoryInput> categories, CancellationToken cancellationToken = default) =>
        SendAsync<List<GradeCategory>>(HttpMethod.Put, $"subjects/{Text(subject)}/categories", new { categories }, cancellationToken);
    /// <summary>Which grade is needed for a target.</summary>
    /// <param name="target">null: that of the subject.</param>
    public Question<Need> Need(long subject, decimal weight = 1, long? category = null, string? target = null) =>
        new(Path($"subjects/{Text(subject)}/need", ("weight", weight.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("category", category is { } id ? Text(id) : null), ("target", target?.Trim())));
    /// <summary>Only at a university.</summary>
    public Question<Degree> Degree() => new("studies");
    public Task<Degree> SaveDegreeAsync(DegreeInput input, CancellationToken cancellationToken = default) => SendAsync<Degree>(HttpMethod.Put, "studies", input, cancellationToken);
}
