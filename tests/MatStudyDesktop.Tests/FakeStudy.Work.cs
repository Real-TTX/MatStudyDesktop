using System.Net;
using System.Text.Json.Nodes;

namespace MatStudyDesktop.Tests;

/// <summary>Homework and exams: kept in the tables "homework" and "exams", as the lists show them.</summary>
internal sealed partial class FakeStudy
{
    /// <summary>What was sent once: the key of the client and the entry it made.</summary>
    private readonly Dictionary<string, long> _sent = [];

    partial void AddWork()
    {
        On("GET", "homework", call =>
        {
            var rows = OfSubject("homework", call);
            if (call.Day("from") is { } from) return Json(rows.Where(row => row.Day("due") is { } due && due >= from && due <= (call.Day("to") ?? from.AddDays(31))).OrderBy(ByDue, StringComparer.Ordinal));
            if (call.Word("search") is { } search) rows = rows.Where(row => $"{row.Text("text")}\n{row.Text("notes")}".Contains(search, StringComparison.OrdinalIgnoreCase));
            return PageOf(call.Word("show") switch
            {
                "done" => rows.Where(row => row.Flag("done")).OrderByDescending(row => row.Text("doneAt"), StringComparer.Ordinal).ThenByDescending(row => row.Id("id")),
                "all" => rows.OrderByDescending(row => row.Day("due")).ThenByDescending(row => row.Id("id")),
                _ => rows.Where(row => !row.Flag("done")).OrderBy(ByDue, StringComparer.Ordinal)
            }, call);
        });
        On("POST", "homework", call => SaveHomework(call, null));
        On("PUT", "homework/*", call => OwnWork("homework", call, old => SaveHomework(call, old)));
        On("POST", "homework/*/check", call => Find("homework", call.Id(1)) is { } row ? Json(row.With(new JsonObject { ["done"] = call.Json.Flag("done"), ["doneAt"] = call.Json.Flag("done") ? $"{Moment:yyyy-MM-ddTHH:mm:ss}Z" : null })) : Missing);
        On("POST", "homework/day", call =>
        {
            var day = call.Json.Day("date") ?? Today;
            var entries = call.Json.Objects("entries").Where(entry => entry.Text("text") is not null).ToList();
            if (entries.Count == 0) return Invalid("entries");
            return Json(new JsonArray([.. entries.Select(entry =>
            {
                var due = LessonAfter(entry.Id("subject") ?? 0, day);
                return Added("homework", HomeworkOf(entry.Text("text")!, entry.Id("subject"), day, due, due is not null, entry.Id("group"))).DeepClone();
            })]), HttpStatusCode.Created);
        });
        On("POST", "homework/move", call =>
        {
            if (call.Json.Id("subject") is not { } subject || call.Json.Day("date") is not { } date || LessonAfter(subject, date) is not { } next) return Invalid("date", "Es folgt keine Stunde mehr.");
            var moved = OfSubject("homework", subject).Where(row => row.Day("due") == date && row.Text("dueTime") is null && !row.Flag("done") && row.Flag("canEdit")).ToList();
            foreach (var row in moved) row["due"] = Text(next);
            return Json(new JsonObject { ["moved"] = moved.Count });
        });

        On("GET", "exams", call =>
        {
            var rows = OfSubject("exams", call).OrderBy(row => row.Text("date"), StringComparer.Ordinal).ThenBy(row => row.Text("start"), StringComparer.Ordinal).ThenBy(row => row.Id("id"));
            if (call.Day("from") is { } from) return Json(rows.Where(row => row.Day("date") >= from && row.Day("date") <= (call.Day("to") ?? from.AddDays(31))));
            return PageOf(call.Word("past") == "true" ? rows.Where(row => row.Day("date") < Today).Reverse() : rows.Where(row => row.Day("date") >= Today), call);
        });
        On("POST", "exams", call => SaveExam(call.Json, null));
        On("PUT", "exams/*", call => OwnWork("exams", call, old => SaveExam(call.Json, old)));
        On("POST", "exams/*/register", call => Find("exams", call.Id(1)) is { } row ? Json(row.With(new JsonObject { ["registered"] = call.Json.Flag("done") })) : Missing);
        On("POST", "topics/*/check", call =>
        {
            if (Rows("exams").Find(row => row.Objects("topics").Any(topic => topic.Id("id") == call.Id(1))) is not { } exam) return Missing;
            exam.Objects("topics").First(topic => topic.Id("id") == call.Id(1))["done"] = call.Json.Flag("done");
            return Json(exam);
        });

        foreach (var table in new[] { "homework", "exams" })
        {
            On("GET", table + "/*", call => Find(table, call.Id(1)) is { } row ? Json(row) : Missing);
            On("DELETE", table + "/*", call => OwnWork(table, call, old => Gone(table, old)));
            // Only what somebody else has shared.
            On("POST", table + "/*/hide", call => Find(table, call.Id(1)) is not { } row ? Missing : row.Flag("canEdit") ? Forbidden : Gone(table, row));
            On("POST", table + "/*/unshare", call => Unshare(table, call.Id(1)));
        }
    }

    /// <summary>The next due first, without a day last.</summary>
    private static string ByDue(JsonObject row) => $"{row.Text("due") ?? "9999"} {row.Text("dueTime") ?? "99"} {row.Id("id"):D9}";

    private HttpResponseMessage OwnWork(string table, Call call, Func<JsonObject, HttpResponseMessage> work) => Find(table, call.Id(1)) is not { } old ? Missing : old.Flag("canEdit") ? work(old) : Forbidden;

    private HttpResponseMessage Gone(string table, JsonObject row)
    {
        Rows(table).Remove(row);
        return Nothing;
    }

    private JsonObject Added(string table, JsonObject row)
    {
        Rows(table).Add(row);
        return row;
    }

    /// <summary>Also what belongs to a subject of that name in another term.</summary>
    private IEnumerable<JsonObject> OfSubject(string table, long? subject)
    {
        var name = Find("subjects", subject)?.Text("name");
        return Rows(table).Where(row => subject is null || row["subject"] is JsonObject own && (own.Id("id") == subject || own.Text("name") == name));
    }

    private IEnumerable<JsonObject> OfSubject(string table, Call call) => OfSubject(table, call.Number("subject"));

    private JsonObject HomeworkOf(string text, long? subject, DateOnly given, DateOnly? due, bool isForLesson, long? group) => new()
    {
        ["id"] = New(), ["subject"] = SubjectName(subject), ["text"] = text, ["notes"] = null, ["given"] = Text(given), ["due"] = due is { } day ? Text(day) : null, ["dueTime"] = null, ["forLesson"] = isForLesson,
        ["done"] = false, ["doneAt"] = null, ["photos"] = new JsonArray(), ["shared"] = Shared(group), ["canEdit"] = true
    };

    private HttpResponseMessage SaveHomework(Call call, JsonObject? old)
    {
        var json = call.Json;
        if (old is null && json.Text("clientKey") is { } sent && _sent.TryGetValue(sent, out var there)) return Json(Find("homework", there), HttpStatusCode.Created);
        if (json.Text("text") is not { } text) return Invalid("text");
        if (ProblemOfGroup(json, old) is { } problem) return problem;
        var (subject, given, due, isForLesson) = (json.Id("subject"), json.Day("given") ?? old?.Day("given") ?? Today, json.Day("due"), json.Flag("nextLesson"));
        if (isForLesson)
        {
            if (subject is not { } id) return Invalid("subject", "Bitte wähle etwas aus der Liste.");
            var isSame = old is not null && old.Flag("forLesson") && (old["subject"] as JsonObject)?.Id("id") == id;
            due = isSame ? old!.Day("due") : LessonAfter(id, given);
            // Changed later: the next one from today.
            if (!isSame && old is not null && due < Today) due = LessonAfter(id, Today);
            if (due is null) return Invalid("due", "Es folgt keine Stunde mehr.");
        }
        var removed = (json["removePhotos"] as JsonArray ?? []).Select(photo => long.Parse(photo!.ToString())).ToList();
        List<JsonObject> photos = [.. (old?.Objects("photos") ?? []).Where(photo => !removed.Contains(photo.Id("id")!.Value)).Select(photo => photo.DeepClone().AsObject()),
            .. call.Photos.Select(photo => new JsonObject { ["id"] = New(), ["contentType"] = "image/jpeg", ["width"] = 900, ["height"] = 1200, ["size"] = photo.Length })];
        var now = HomeworkOf(text, subject, given, due, isForLesson, json.Id("group"));
        (now["notes"], now["dueTime"], now["photos"]) = (json.Text("notes"), isForLesson ? null : json.Text("dueTime"), new JsonArray([.. photos]));
        if (old is not null)
        {
            foreach (var kept in new[] { "id", "done", "doneAt" }) now[kept] = old[kept]?.DeepClone();
            return Json(old.With(now));
        }
        if (json.Text("clientKey") is { } key) _sent[key] = now.Id("id")!.Value;
        return Json(Added("homework", now), HttpStatusCode.Created);
    }

    /// <summary>One may share with a group where one is more than a reader; what is there already stays.</summary>
    private HttpResponseMessage? ProblemOfGroup(JsonObject json, JsonObject? old)
    {
        var group = json.Id("group");
        if (group is null || group == (old?["shared"] as JsonObject)?.Id("group")) return null;
        return Groups.FirstOrDefault(one => one.Id("id") == group) is not { } found ? Invalid("group", "Bitte wähle etwas aus der Liste.") : found.Text("role") == "reader" ? Forbidden : null;
    }

    private HttpResponseMessage SaveExam(JsonObject json, JsonObject? old)
    {
        var kind = json.Text("kind") ?? "written";
        var isSchool = Me.Text("kind") == "school";
        var subject = SubjectName(json.Id("subject"));
        var word = kind switch { "short" => isSchool ? "Test" : "Testat", "oral" => "Mündliche Prüfung", "presentation" => "Referat", "paper" => isSchool ? "Facharbeit" : "Hausarbeit", "other" => "Sonstiges", _ => isSchool ? "Klassenarbeit" : "Klausur" };
        if ((json.Text("title") ?? (subject is JsonObject named ? $"{named.Text("name")}: {word}" : null)) is not { } title) return Invalid("title");
        if (json.Day("date") is null) return Invalid("date");
        if (json.Time("end") < json.Time("start")) return Invalid("end", "Das Ende liegt vor dem Beginn.");
        if (ProblemOfGroup(json, old) is { } problem) return problem;
        var before = old?.Objects("topics") ?? [];
        var topics = (json["topics"] as JsonArray ?? []).Select(text => before.FirstOrDefault(topic => topic.Text("text") == text!.ToString())?.DeepClone() ?? new JsonObject { ["id"] = New(), ["text"] = text!.ToString(), ["done"] = false }).ToList();
        var now = json.Fields("date", "start", "end", "room", "notes", "registerBy", "withdrawBy", "reminderDays");
        (now["id"], now["registered"], now["canEdit"], now["subject"]) = (old?.Id("id") ?? New(), old?.Flag("registered") ?? false, true, subject);
        (now["title"], now["kind"], now["topics"], now["shared"]) = (title, kind, new JsonArray([.. topics]), Shared(json.Id("group")));
        return old is null ? Json(Added("exams", now), HttpStatusCode.Created) : Json(old.With(now));
    }

    /// <summary>The first day after one on which a subject has a lesson that takes place; single days that are different count only when the lesson is cancelled or moved.</summary>
    private DateOnly? LessonAfter(long subject, DateOnly after) => Enumerable.Range(1, 200).Select(step => after.AddDays(step)).Where(day => LessonsOn(day).Any(lesson => lesson.Id("subject") == subject)).Select(day => (DateOnly?)day).FirstOrDefault();

    /// <summary>The lessons of a day that take place, from the tables.</summary>
    internal IEnumerable<JsonObject> LessonsOn(DateOnly day)
    {
        if (Rows("free").Any(free => free.Day("start") <= day && day <= free.Day("end"))) return [];
        bool Runs(JsonObject lesson)
        {
            if (lesson.Int("weekday") != ((int)day.DayOfWeek + 6) % 7 + 1 || Find("terms", lesson.Id("term")) is not { } term) return false;
            if (day < (term.Day("lecturesFrom") ?? term.Day("start")) || day > (term.Day("lecturesTo") ?? term.Day("end"))) return false;
            if (Rows("changes").Any(change => change.Id("lesson") == lesson.Id("id") && change.Day("date") == day && change.Text("kind") is "cancelled" or "moved")) return false;
            var weeks = (lesson["weeks"] as JsonArray ?? []).Select(week => week!.GetValue<int>()).ToList();
            return weeks.Count == 0 || term.Int("weeks") is not { } length || weeks.Contains(((day.DayNumber - term.Day("weekMonday")!.Value.DayNumber) / 7 + term.Int("thisWeek")!.Value - 1) % length + 1);
        }
        return Rows("lessons").Where(Runs).OrderBy(lesson => lesson.Text("start"), StringComparer.Ordinal);
    }
}
