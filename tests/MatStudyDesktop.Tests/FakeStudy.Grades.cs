using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;

namespace MatStudyDesktop.Tests;

/// <summary>Grades, averages and the degree, worked out as the server does it for the scales of Anna and Lena.</summary>
internal sealed partial class FakeStudy
{
    private static readonly string[] SchoolSteps = ["6", "5-", "5", "5+", "4-", "4", "4+", "3-", "3", "3+", "2-", "2", "2+", "1-", "1"], UniSteps = ["4,0", "3,7", "3,3", "3,0", "2,7", "2,3", "2,0", "1,7", "1,3", "1,0"];

    partial void AddGrades()
    {
        On("GET", "grades", call =>
        {
            if (Find("terms", call.Number("term") ?? TermId) is not { } term) return Missing;
            var subjects = Rows("subjects").Where(row => row.Id("term") == term.Id("id")).ToList();
            return Json(new JsonObject { ["term"] = term.Id("id"), ["scale"] = term.Text("scale"), ["average"] = Shown(MeanOf(subjects.Select(PartOf)), term), ["subjects"] = new JsonArray([.. subjects.Select(SummaryOf)]) });
        });
        On("GET", "grades/subject/*", call =>
        {
            if (Find("subjects", call.Id(2)) is not { } subject) return Missing;
            var (term, grades) = (TermOf(subject), GradesOf(subject));
            JsonObject Part(JsonObject? category) => new()
            {
                ["id"] = category?.Id("id"), ["name"] = category?.Text("name"), ["weight"] = category?.Number("weight") ?? 1,
                ["average"] = Shown(MeanOf(grades.Where(grade => grade.Id("category") == category?.Id("id")).Select(grade => Counting(grade, term))), term)
            };
            var parts = subject.Objects("categories").Select(Part).ToList();
            if (parts.Count == 0 || grades.Any(grade => grade.Id("category") is null)) parts.Add(Part(null));
            return Json(new JsonObject { ["summary"] = SummaryOf(subject), ["categories"] = new JsonArray([.. parts]), ["grades"] = new JsonArray([.. grades.OrderByDescending(grade => (grade.Day("date"), grade.Id("id"))).Select(grade => grade.DeepClone())]) });
        });
        On("POST", "grades", call => SaveGrade(call.Json, null));
        On("PUT", "grades/*", call => Find("grades", call.Id(1)) is { } old ? SaveGrade(call.Json, old) : Missing);
        On("DELETE", "grades/*", call => Rows("grades").RemoveAll(row => row.Id("id") == call.Id(1)) > 0 ? Nothing : Missing);
        On("PUT", "subjects/*/categories", call =>
        {
            if (Find("subjects", call.Id(1)) is not { } subject) return Missing;
            if (call.Json.Objects("categories").Any(one => one.Text("name") is null)) return Invalid("categories");
            var parts = call.Json.Objects("categories").Select(one => new JsonObject { ["id"] = one.Id("id") ?? New(), ["name"] = one.Text("name"), ["weight"] = one.Number("weight") ?? 1 }).ToList();
            foreach (var grade in GradesOf(subject).Where(grade => parts.All(part => part.Id("id") != grade.Id("category")))) grade["category"] = null;
            subject["categories"] = new JsonArray([.. parts.Select(part => part.DeepClone())]);
            return Json(parts);
        });
        On("GET", "subjects/*/need", call =>
        {
            if (Find("subjects", call.Id(1)) is not { } subject) return Missing;
            if (call.Number("category") is null && subject.Objects("categories").Count > 0) return Invalid("category");
            return (call.Word("target") ?? subject.Text("target")) is { } target && NumberOf(target, TermOf(subject)) is { } wanted
                ? Json(NeedOf(subject, call.Number("category"), decimal.Parse(call.Word("weight") ?? "1", CultureInfo.InvariantCulture), wanted)) : Invalid("target", "1 bis 6, auch 2+, 2- oder 2-3");
        });
        On("GET", "studies", _ => DegreeAnswer());
        On("PUT", "studies", call =>
        {
            if (!IsUniversity) return Missing;
            (Degree ??= []).With(call.Json.Fields("goal", "target", "decimals", "rounds"));
            return DegreeAnswer();
        });
    }

    private List<JsonObject> GradesOf(JsonObject subject) => [.. Rows("grades").Where(row => row.Id("subject") == subject.Id("id"))];
    private JsonObject TermOf(JsonObject subject) => Find("terms", subject.Id("term"))!;
    private static bool IsUni(JsonObject term) => term.Text("scale") == "uni";

    /// <summary>"2+" is 1.75, "2-3" is 2.5, "1,7" is 1.7; null for what is no number.</summary>
    private static decimal? NumberOf(string text, JsonObject term)
    {
        var typed = text.Replace(',', '.').Replace(" ", "", StringComparison.Ordinal);
        if (decimal.TryParse(typed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var plain)) return plain;
        if (term.Text("scale") != "de16" || typed.Length < 2 || !char.IsAsciiDigit(typed[0])) return null;
        decimal grade = typed[0] - '0';
        return typed[1..] switch { "+" => grade - term.Number("tendency"), "-" => grade + term.Number("tendency"), var rest when rest == $"-{grade + 1}" => grade + 0.5m, _ => null };
    }

    private static bool Fits(string text, JsonObject term) => IsUni(term) && (text is "passed" or "failed") || NumberOf(text, term) is { } number && term.Text("scale") switch
    {
        "points15" => number is >= 0 and <= 15 && number == Math.Floor(number), "uni" => number is >= 1 and <= 4 or 5, "ch61" => number is >= 1 and <= 6, "at15" => number is >= 1 and <= 5, _ => number is >= 0.5m and <= 6 && !text.Contains(',')
    };

    private static bool IsPassed(JsonObject grade) => grade.Number("number") is { } number ? number <= 4 : grade.Text("value") != "failed";

    /// <summary>What counts for an average, with its weight; at a university only what was passed.</summary>
    private static (decimal Weight, decimal Value)? Counting(JsonObject grade, JsonObject term) => grade.Flag("counts") && grade.Number("number") is { } number && (!IsUni(term) || IsPassed(grade)) ? (grade.Number("weight") ?? 1, number) : null;

    private static decimal? MeanOf(IEnumerable<(decimal Weight, decimal Value)?> parts)
    {
        var all = parts.OfType<(decimal Weight, decimal Value)>().ToList();
        var weight = all.Sum(part => part.Weight);
        return weight == 0 ? null : all.Sum(part => part.Weight * part.Value) / weight;
    }

    private static decimal? AverageOf(JsonObject subject, IEnumerable<JsonObject> grades, JsonObject term) => MeanOf(grades.GroupBy(grade => grade.Id("category")).Select(part => MeanOf(part.Select(grade => Counting(grade, term))) is { } mean
        ? (subject.Objects("categories").FirstOrDefault(category => category.Id("id") == part.Key)?.Number("weight") ?? 1, mean) : ((decimal, decimal)?)null));

    /// <summary>Cut, never rounded, with the comma of German.</summary>
    private static string? Shown(decimal? value, JsonObject term, int? decimals = null)
    {
        var factor = (decimals ?? (IsUni(term) || term.Text("scale") == "points15" ? 1 : 2)) == 2 ? 100 : 10;
        return value is { } number ? (Math.Floor(number * factor) / factor).ToString(factor == 100 ? "0.00" : "0.0", CultureInfo.InvariantCulture).Replace('.', ',') : null;
    }

    private static decimal FinalOf(decimal value, JsonObject term) => IsUni(term) ? Math.Floor(value * 10) / 10 : Math.Floor(value + 0.5m);
    private static bool Reaches(decimal average, decimal target, JsonObject term) => FinalOf(target, term) != target ? average <= target : average < target + (IsUni(term) ? 0.1m : 0.5m);

    /// <summary>Open, passed or failed: every part needs one attempt that passed.</summary>
    private string PassedOf(JsonObject subject)
    {
        var parts = GradesOf(subject).Where(grade => grade.Flag("counts")).GroupBy(grade => grade.Id("category") ?? 0).ToDictionary(part => part.Key, part => part.Any(IsPassed));
        return parts.ContainsValue(false) ? "failed" : parts.Count > 0 && subject.Objects("categories").All(category => parts.ContainsKey(category.Id("id")!.Value)) ? "passed" : "open";
    }

    private JsonObject SummaryOf(JsonObject subject)
    {
        var (term, grades) = (TermOf(subject), GradesOf(subject));
        var average = AverageOf(subject, grades, term);
        var state = IsUniversity ? PassedOf(subject) : null;
        var target = subject.Text("target") is { } text ? NumberOf(text, term) : null;
        return new JsonObject
        {
            ["subject"] = SubjectName(subject.Id("id")), ["average"] = Shown(average, term), ["final"] = average is { } final && (state ?? "passed") == "passed" ? IsUni(term) ? Shown(final, term) : FinalOf(final, term).ToString("0", CultureInfo.InvariantCulture) : null,
            ["count"] = grades.Count, ["target"] = subject.Text("target"), ["reached"] = target is null || state == "open" ? null : state == "failed" ? false : average is { } value ? Reaches(value, target.Value, term) : null,
            ["state"] = state, ["attempts"] = IsUniversity ? grades.Count(grade => grade.Flag("isAttempt")) : null, ["maxAttempts"] = subject.Int("maxAttempts")
        };
    }

    /// <summary>What a subject is for the average of the term or the degree: at a school its final grade, at a university a passed module weighed by its credits.</summary>
    private (decimal, decimal)? PartOf(JsonObject subject)
    {
        var term = TermOf(subject);
        if (!subject.Flag("counts") || AverageOf(subject, GradesOf(subject), term) is not { } average) return null;
        return !IsUniversity ? (subject.Number("factor") ?? 1, FinalOf(average, term)) : PassedOf(subject) == "passed" ? ((subject.Number("credits") ?? 0) * (subject.Number("factor") ?? 1), FinalOf(average, term)) : null;
    }

    private HttpResponseMessage SaveGrade(JsonObject json, JsonObject? old)
    {
        if (Find("subjects", json.Id("subject")) is not { } subject) return Invalid("subject", "Bitte wähle etwas aus der Liste.");
        var term = TermOf(subject);
        if (json.Text("value") is not { } typed) return Invalid("value");
        var value = typed.ToLowerInvariant() switch { "bestanden" => "passed", "nicht bestanden" or "not passed" => "failed", var text => text };
        if (!Fits(value, term)) return Invalid("value", IsUni(term) ? "1,0 bis 4,0 oder 5,0; ohne Note: bestanden, nicht bestanden" : "1 bis 6, auch 2+, 2- oder 2-3");
        if (NumberOf(value, term) is not null && json.Id("category") is null && subject.Objects("categories").Count > 0) return Invalid("category");
        var grade = (old ?? new JsonObject { ["id"] = New() }).With(json.Fields("subject", "category", "weight", "counts", "title", "date", "exam", "notes"));
        (grade["value"], grade["number"], grade["isAttempt"]) = (value.Replace('.', ','), NumberOf(value, term), json.Flag("isAttempt") && IsUniversity);
        if (old is null) Rows("grades").Add(grade);
        return Json(grade.DeepClone(), old is null ? HttpStatusCode.Created : HttpStatusCode.OK);
    }

    private JsonObject NeedOf(JsonObject subject, long? category, decimal weight, decimal target)
    {
        var term = TermOf(subject);
        var steps = IsUni(term) ? UniSteps : SchoolSteps;
        JsonObject? last = null;
        foreach (var step in steps)
        {
            var average = AverageOf(subject, GradesOf(subject).Append(new JsonObject { ["category"] = category, ["number"] = NumberOf(step, term), ["weight"] = weight, ["counts"] = true }), term)!.Value;
            last = new JsonObject { ["kind"] = step == steps[0] ? "alreadysafe" : "need", ["value"] = step, ["average"] = Shown(average, term) };
            if (Reaches(average, target, term)) return last;
        }
        last!["kind"] = "outofreach";
        return last;
    }

    /// <summary>It goes by the running semester, between two by the next one, after the last one by that.</summary>
    private HttpResponseMessage DegreeAnswer()
    {
        if (!IsUniversity || Degree is not { } degree || (Find("terms", Me.Id("running")) ?? Rows("terms").Find(row => row.Day("start") > Today) ?? Rows("terms").LastOrDefault()) is not { } term) return Missing;
        var modules = Rows("subjects");
        var passed = modules.Where(module => PassedOf(module) == "passed").ToList();
        var parts = passed.Select(PartOf).ToList();
        var earned = passed.Sum(module => module.Number("credits") ?? 0);
        var decimals = degree.Int("decimals");
        var answer = degree.DeepClone().AsObject().With(new JsonObject
        {
            ["scale"] = term.Text("scale"), ["earned"] = earned, ["running"] = modules.Where(module => module.Id("term") == term.Id("id") && !passed.Contains(module)).Sum(module => module.Number("credits") ?? 0), ["average"] = Shown(MeanOf(parts), term, decimals), ["need"] = null
        });
        if (degree.Number("goal") is not { } goal || goal <= earned || degree.Text("target") is not { } text || NumberOf(text, term) is not { } target) return Json(answer);
        for (var value = 4.0m; value >= 1; value -= 0.1m)
        {
            var average = MeanOf(parts.Append((goal - earned, value)))!.Value;
            var isEnough = average < target + (decimals == 2 ? 0.01m : 0.1m);
            if (!isEnough && value > 1) continue;
            answer["need"] = new JsonObject { ["kind"] = !isEnough ? "outofreach" : value == 4 ? "alreadysafe" : "need", ["value"] = Shown(value, term), ["average"] = Shown(average, term, decimals) };
            break;
        }
        return Json(answer);
    }
}
