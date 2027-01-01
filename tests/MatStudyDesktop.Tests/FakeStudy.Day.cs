using System.Net;
using System.Text.Json.Nodes;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Tests;

/// <summary>The start page, the calendar and its events. A series is one row; the times of it that are gone or became an event of their own stand in <see cref="_leftOut"/>.</summary>
internal sealed partial class FakeStudy
{
    private readonly HashSet<(long Event, DateOnly Day)> _leftOut = [];
    private long? _feed;

    partial void AddDay()
    {
        On("GET", "home", _ => Json(HomeNow()));
        On("GET", "calendar", call => Json(Entries(call.Day("from") ?? Today, call.Day("to") ?? Today.AddDays(31), call.Word("show") ?? "all")));
        On("GET", "events", call => Json(Occurrences(call.Day("from") ?? Today, call.Day("to") ?? Today.AddDays(31))));
        On("GET", "events/*", call => Find("events", call.Id(1)) is { } found ? Json(found.DeepClone()) : Missing);
        On("POST", "events", call => ProblemOf(call.Json) ?? Json(Added("events", EventOf(call.Json, New())), HttpStatusCode.Created));
        On("PUT", "events/*", call =>
        {
            if (Find("events", call.Id(1)) is not { } old) return Missing;
            if (!old.Flag("canEdit")) return Forbidden;
            if (ProblemOf(call.Json) is { } problem) return problem;
            var day = call.Json.Day("date") ?? old.Day("start")!.Value;
            switch (ScopeOf(call.Json.Text("scope"), old, day))
            {
                case "one":
                    _leftOut.Add((call.Id(1), day));
                    call.Json["rule"] = null;
                    return Json(Added("events", EventOf(call.Json, New())));
                case "following":
                    EndBefore(old, day);
                    return Json(Added("events", EventOf(call.Json, New())));
                default:
                    // The form shows the time that was opened: what moved there moves the whole series.
                    if (old.Text("rule") is not null && call.Json.Text("rule") is not null)
                    {
                        var (start, length) = (call.Json.Day("start")!.Value, (call.Json.Day("end") ?? call.Json.Day("start")!.Value).DayNumber - call.Json.Day("start")!.Value.DayNumber);
                        var first = old.Day("start")!.Value.AddDays(start.DayNumber - day.DayNumber);
                        (call.Json["start"], call.Json["end"]) = (Text(first), Text(first.AddDays(length)));
                    }
                    Rows("events").Remove(old);
                    return Json(Added("events", EventOf(call.Json, call.Id(1))));
            }
        });
        On("DELETE", "events/*", call =>
        {
            if (Find("events", call.Id(1)) is not { } old) return Missing;
            if (!old.Flag("canEdit")) return Forbidden;
            var day = call.Day("date") ?? old.Day("start")!.Value;
            switch (ScopeOf(call.Word("scope"), old, day))
            {
                case "one": _leftOut.Add((call.Id(1), day)); break;
                case "following": EndBefore(old, day); break;
                default: Rows("events").Remove(old); break;
            }
            return Nothing;
        });
        On("POST", "events/*/unshare", call => Unshare("events", call.Id(1)));
        On("POST", "feed", call =>
        {
            if (_feed is null || call.Json.Flag("renew")) _feed = New();
            return Json(new JsonObject { ["url"] = $"{Address}/Calendar/Feed/00000000-0000-4000-8000-{_feed:000000000000}.ics" });
        });
        On("DELETE", "feed", _ => { _feed = null; return Nothing; });
    }

    // ---------------------------------------------------------------------------------------- the start page

    private JsonObject HomeNow()
    {
        var now = Text(TimeOnly.FromDateTime(Words.Now));
        var today = Words.Today;
        static int Compare(string? one, string? other) => string.CompareOrdinal(one, other);
        var day = Enumerable.Range(0, 22).Select(step => PlanOf(today.AddDays(step))).FirstOrDefault(plan => plan.Objects("lessons").Any(slot => TakesPlace(slot) && (plan.Day("date") > today || Compare(slot.Text("end"), now) > 0)));
        var lessons = day?.Objects("lessons").Where(TakesPlace).ToList() ?? [];
        var isToday = day?.Day("date") == today;
        var until = day?.Day("date") ?? today.AddDays(1);
        var open = Rows("homework").Where(row => !row.Flag("done") && row.Day("due") is not null).OrderBy(row => row.Text("due"), StringComparer.Ordinal).ThenBy(row => row.Id("id")).ToList();
        var running = Find("terms", Me.Id("running"));
        var last = Rows("terms").Select(term => term.Day("end")).Max();
        JsonArray Of(IEnumerable<JsonObject> rows) => new([.. rows.Select(row => row.DeepClone())]);
        return new JsonObject
        {
            ["today"] = Text(today), ["day"] = day, ["isToday"] = isToday,
            ["now"] = lessons.Find(slot => isToday && Compare(slot.Text("start"), now) <= 0 && Compare(now, slot.Text("end")) < 0)?.DeepClone(),
            ["next"] = lessons.Find(slot => !isToday || Compare(slot.Text("start"), now) > 0)?.DeepClone(),
            ["forDay"] = Of(open.Where(row => row.Day("due") <= until)), ["soon"] = Of(open.Where(row => row.Day("due") > until && row.Day("due") <= until.AddDays(7))),
            ["exams"] = Of(Rows("exams").Where(row => row.Day("date") >= today && row.Day("date") <= today.AddDays(21)).OrderBy(row => row.Text("date"), StringComparer.Ordinal)),
            ["deadlines"] = Of(DeadlinesIn(today, today.AddDays(21))), ["cardsDue"] = Rows("queue").Count(card => card.Text("kind") is "due" or "learning"),
            ["events"] = Of(Occurrences(today, today.AddDays(7))), ["free"] = Rows("free").Find(row => row.Day("start") <= today && row.Day("end") >= today)?.Text("name"),
            ["hasLessons"] = running is not null && Rows("lessons").Exists(lesson => lesson.Id("term") == running.Id("id")),
            ["askDaysOff"] = running is not null && !Rows("free").Exists(row => row.Day("start") <= running.Day("end") && row.Day("end") >= running.Day("start")),
            ["nextTerm"] = last <= today.AddDays(21) ? new JsonObject { ["name"] = "2. Halbjahr 9b", ["start"] = Text(last.Value.AddDays(1)), ["end"] = Text(last.Value.AddDays(150)) } : null
        };
    }

    private IEnumerable<JsonObject> DeadlinesIn(DateOnly from, DateOnly to) => Rows("exams")
        .SelectMany(exam => new[] { ("register", exam.Flag("registered") ? null : exam.Day("registerBy")), ("withdraw", exam.Day("withdrawBy")) }.Where(one => one.Item2 >= from && one.Item2 <= to)
            .Select(one => new JsonObject { ["exam"] = exam.Id("id"), ["title"] = exam.Text("title"), ["kind"] = one.Item1, ["date"] = Text(one.Item2!.Value), ["subject"] = exam["subject"]?.DeepClone() }))
        .OrderBy(row => row.Text("date"), StringComparer.Ordinal);

    // ---------------------------------------------------------------------------------------- the calendar

    private IEnumerable<JsonObject> Entries(DateOnly from, DateOnly to, string show)
    {
        JsonObject Entry(string kind, JsonObject row, string id, string start, string end, string? time, string title)
        {
            var group = GroupOf((row["shared"] as JsonObject)?.Id("group"));
            return new JsonObject { ["kind"] = kind, ["id"] = row.Id(id), ["date"] = row.Text(start), ["end"] = row.Text(end), ["time"] = time is null ? null : row.Text(time), ["title"] = title, ["color"] = (row["subject"] as JsonObject)?.Text("color") ?? group?.Text("color") };
        }
        List<JsonObject> all = [];
        if (show == "all") all.AddRange(Rows("free").Where(row => row.Day("start") <= to && row.Day("end") >= from).Select(row => Entry("free", row, "id", "start", "end", null, row.Text("name")!)));
        if (show is "all" or "events") all.AddRange(Occurrences(from, to).Select(row => Entry("event", row, "eventId", "start", "end", "startTime", row.Text("title")!)));
        if (show is "all" or "exams")
        {
            all.AddRange(Rows("exams").Where(row => row.Day("date") >= from && row.Day("date") <= to).Select(row => Entry("exam", row, "id", "date", "date", "start", row.Text("title")!)));
            all.AddRange(DeadlinesIn(from, to).Select(row => Entry("deadline", row, "exam", "date", "date", null, (row.Text("kind") == "register" ? "Anmelden: " : "Abmelden: ") + row.Text("title"))));
        }
        if (show is "all" or "homework")
            all.AddRange(Rows("homework").Where(row => !row.Flag("done") && row.Day("due") >= from && row.Day("due") <= to)
                .Select(row => Entry("homework", row, "id", "due", "due", "dueTime", (row["subject"] is JsonObject subject ? subject.Text("name") + ": " : "") + row.Text("text"))));
        return all.OrderBy(row => row.Text("date"), StringComparer.Ordinal).ThenBy(row => row.Text("time") ?? "", StringComparer.Ordinal);
    }

    private IEnumerable<JsonObject> Occurrences(DateOnly from, DateOnly to) => Rows("events").SelectMany(row =>
    {
        var start = row.Day("start")!.Value;
        var length = row.Day("end")!.Value.DayNumber - start.DayNumber;
        var rule = Rule.Parse(row.Text("rule"));
        return Enumerable.Range(0, to.DayNumber - from.DayNumber + length + 1).Select(step => from.AddDays(step - length))
            .Where(day => (rule is null ? day == start : Falls(rule, start, day)) && !_leftOut.Contains((row.Id("id")!.Value, day)))
            .Select(day => row.Fields("title", "startTime", "endTime", "location", "subject", "shared", "reminder")
                .With(new JsonObject { ["eventId"] = row.Id("id"), ["date"] = Text(day), ["start"] = Text(day), ["end"] = Text(day.AddDays(length)), ["repeats"] = rule is not null }));
    }).OrderBy(row => row.Text("start"), StringComparer.Ordinal).ThenBy(row => row.Text("startTime") ?? "", StringComparer.Ordinal);

    /// <summary>Whether a series has a time on this day; of the months only the same day of each.</summary>
    private static bool Falls(Rule rule, DateOnly start, DateOnly day)
    {
        if (day <= start || day > rule.Until) return day == start;
        var months = (day.Year - start.Year) * 12 + day.Month - start.Month;
        return rule.Unit switch
        {
            RuleUnit.Daily => (day.DayNumber - start.DayNumber) % rule.Every == 0,
            RuleUnit.Weekly => (MondayOf(day).DayNumber - MondayOf(start).DayNumber) / 7 % rule.Every == 0 && (rule.Weekdays is { Count: > 0 } days ? days.Contains(day.DayOfWeek) : day.DayOfWeek == start.DayOfWeek),
            RuleUnit.Monthly => months % rule.Every == 0 && day.Day == start.Day,
            _ => months % (12 * rule.Every) == 0 && day.Day == start.Day
        };
    }

    private static string ScopeOf(string? scope, JsonObject row, DateOnly day) => row.Text("rule") is null || scope is null || scope == "following" && day <= row.Day("start") ? "all" : scope;
    private static void EndBefore(JsonObject row, DateOnly day) => row["rule"] = (Rule.Parse(row.Text("rule"))! with { Until = day.AddDays(-1) }).Text;

    private HttpResponseMessage? ProblemOf(JsonObject json)
    {
        if (json.Text("title") is null) return Invalid("title");
        if (json.Day("start") is not { } start) return Invalid("start");
        if (Rule.Parse(json.Text("rule"))?.Until < start) return Invalid("rule", "Das Ende liegt vor dem Beginn.");
        if (json.Id("group") is { } group && GroupOf(group)?.Text("role") is not ("admin" or "member")) return Forbidden;
        var (begins, ends) = (start.ToDateTime(json.Time("startTime") ?? default), (json.Day("end") ?? start).ToDateTime(json.Time("endTime") ?? json.Time("startTime") ?? default));
        return ends < begins ? Invalid("end", "Das Ende liegt vor dem Beginn.") : null;
    }

    private JsonObject EventOf(JsonObject json, long id) => json.Fields("title", "start", "startTime", "endTime", "location", "notes", "rule", "reminder").With(new JsonObject
    {
        ["id"] = id, ["end"] = json.Text("end") ?? json.Text("start"), ["subject"] = SubjectName(json.Id("subject")), ["shared"] = Shared(json.Id("group")), ["canEdit"] = true,
        ["ruleText"] = Rule.Parse(json.Text("rule")) is not { } rule ? null : rule.Every > 1 ? "regelmäßig" : rule.Unit switch { RuleUnit.Daily => "jeden Tag", RuleUnit.Weekly => "jede Woche", RuleUnit.Monthly => "jeden Monat", _ => "jedes Jahr" }
    });
}
