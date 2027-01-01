using System.Net;
using System.Text.Json.Nodes;

namespace MatStudyDesktop.Tests;

/// <summary>The first start, terms, subjects and days off.</summary>
internal sealed partial class FakeStudy
{
    private static readonly string[] UsualTimes = ["08:00", "08:45", "08:50", "09:35", "09:55", "10:40", "10:45", "11:30", "11:50", "12:35", "12:40", "13:25"];
    private bool IsUniversity => Me.Text("kind") == "university";

    partial void AddSetup()
    {
        On("POST", "start", call =>
        {
            if (Me.Text("kind") is not null) return Invalid("", "Du hast schon angefangen.");
            if (call.Json.Text("kind") is not { } kind) return Invalid("kind");
            var term = call.Json["term"]!.AsObject();
            if (SaveTerm(term, null) is { StatusCode: not HttpStatusCode.Created } refused) return refused;
            Me["kind"] = kind;
            // A new student has a degree too, without a goal.
            if (IsUniversity) Degree ??= new JsonObject { ["scale"] = term.Text("scale"), ["goal"] = null, ["target"] = null, ["decimals"] = 1, ["rounds"] = false };
            SelectRunning();
            foreach (var name in call.Json["subjects"]!.AsArray()) AddSubject(new JsonObject { ["name"] = name!.DeepClone() }, TermId);
            return Json(MyAnswer(), HttpStatusCode.Created);
        });
        On("GET", "terms", _ => Json(Rows("terms")));
        On("POST", "terms", call => SaveTerm(call.Json, null));
        On("POST", "terms/next", _ =>
        {
            var last = Rows("terms")[^1];
            if (last.Day("start") > Today) return Invalid("", "Das nächste gibt es schon.");
            var start = last.Day("end")!.Value.AddDays(1);
            return SaveTerm(last.DeepClone().AsObject().With(new JsonObject
            {
                ["name"] = IsUniversity ? "Sommersemester 2027" : "2. Halbjahr 2026/27", ["start"] = Text(start), ["end"] = Text(start.AddDays(150)), ["lecturesFrom"] = null, ["lecturesTo"] = null, ["thisWeek"] = null,
                ["copyFrom"] = IsUniversity ? null : last["id"]!.DeepClone()
            }), null);
        });
        On("PUT", "terms/*", call => Find("terms", call.Id(1)) is { } old ? SaveTerm(call.Json, old) : Missing);
        On("DELETE", "terms/*", call =>
        {
            if (Find("terms", call.Id(1)) is not { } old) return Missing;
            if (Rows("terms").Count == 1) return Invalid("", "Das ist dein einziges Halbjahr. Du kannst es bearbeiten.");
            Rows("terms").Remove(old);
            foreach (var table in new[] { "subjects", "lessons", "periods" }) Rows(table).RemoveAll(row => row.Id("term") == call.Id(1));
            SelectRunning(isKept: call.Id(1) != TermId);
            return Nothing;
        });
        On("POST", "terms/*/select", call =>
        {
            if (Find("terms", call.Id(1)) is null) return Missing;
            Me["term"] = call.Id(1);
            return Nothing;
        });

        On("GET", "subjects", call => Json(Rows("subjects").Where(row => row.Id("term") == (call.Number("term") ?? TermId))));
        On("GET", "subjects/*", call => Find("subjects", call.Id(1)) is { } row ? Json(row.DeepClone()) : Missing);
        On("POST", "subjects", call => call.Json.Text("name") is null ? Invalid("name") : Json(AddSubject(call.Json, call.Json.Id("term") ?? TermId).DeepClone(), HttpStatusCode.Created));
        On("PUT", "subjects/*", call =>
        {
            if (Find("subjects", call.Id(1)) is not { } row) return Missing;
            if (call.Json.Text("name") is null) return Invalid("name");
            row.With(call.Json.Fields("name", "short", "color", "teacher", "room", "notes", "group", "factor", "counts", "target", "credits", "maxAttempts"));
            Rename(call.Id(1), SubjectName(call.Id(1)));
            return Json(row.DeepClone());
        });
        On("DELETE", "subjects/*", call =>
        {
            if (Find("subjects", call.Id(1)) is not { } row) return Missing;
            Rows("subjects").Remove(row);
            foreach (var table in new[] { "lessons", "grades", "changes" }) Rows(table).RemoveAll(one => one.Id("subject") == call.Id(1));
            Rename(call.Id(1), null);
            return Nothing;
        });

        On("GET", "free", call => Json(call.Word("past") == "true" ? Rows("free").Where(row => row.Day("end") < Today).OrderByDescending(row => row.Day("start")) : Rows("free").Where(row => row.Day("end") >= Today).OrderBy(row => row.Day("start"))));
        On("POST", "free", call => SaveFree(call.Json, null));
        On("PUT", "free/*", call => Find("free", call.Id(1)) is { } old ? SaveFree(call.Json, old) : Missing);
        On("DELETE", "free/*", call => Rows("free").RemoveAll(row => row.Id("id") == call.Id(1)) > 0 ? Nothing : Missing);
    }

    /// <summary>The term today lies in is the running one, and the one that is shown unless another one was chosen.</summary>
    private void SelectRunning(bool isKept = false)
    {
        var running = Rows("terms").Find(row => row.Day("start") <= Today && Today <= row.Day("end"));
        foreach (var row in Rows("terms")) row["running"] = row == running;
        Me["running"] = running?.Id("id");
        if (!isKept) Me["term"] = (running ?? Rows("terms")[^1]).Id("id");
    }

    private HttpResponseMessage SaveTerm(JsonObject json, JsonObject? old)
    {
        if (json.Text("name") is null) return Invalid("name");
        if (json.Day("end") <= json.Day("start")) return Invalid("end", "Das Ende muss nach dem Anfang liegen.");
        if (old is not null && json.Text("scale") != old.Text("scale") && Rows("subjects").Any(subject => subject.Id("term") == old.Id("id") && GradesOf(subject).Count > 0)) return Invalid("scale", "Mit eingetragenen Noten bleibt die Skala, wie sie ist.");
        var term = old ?? new JsonObject { ["id"] = New() };
        var hasLetters = json.Int("weeks") > 1;
        // The letter belongs to a week: without a new one both stay.
        var monday = json.Int("thisWeek") is null && old?.Text("weekMonday") is { } known ? known : Text(MondayOf(Today));
        JsonNode? letter = hasLetters ? json.Int("thisWeek") ?? old?.Int("thisWeek") ?? 1 : null;
        term.With(json.Fields("name", "start", "end", "lecturesFrom", "lecturesTo", "scale", "tendency", "weeks", "skipFree"));
        (term["thisWeek"], term["weekMonday"]) = (letter, hasLetters ? monday : null);
        if (old is null) Rows("terms").Add(term);
        Tables["terms"] = [.. Rows("terms").OrderBy(row => row.Day("start"))];
        SelectRunning(isKept: Me.Id("term") is not null);
        if (old is not null) return Json(term.DeepClone());

        var id = term.Id("id");
        var from = json.Id("copyFrom");
        Dictionary<long, long> copies = [];
        List<JsonObject> Copied(string table) => [.. Rows(table).Where(row => from is not null && row.Id("term") == from).Select(row => row.DeepClone().AsObject().With(new JsonObject { ["term"] = id }))];
        foreach (var subject in Copied("subjects"))
        {
            subject["id"] = copies[subject.Id("id")!.Value] = New();
            Rows("subjects").Add(subject);
        }
        foreach (var lesson in Copied("lessons")) Rows("lessons").Add(lesson.With(new JsonObject { ["id"] = New(), ["subject"] = copies[lesson.Id("subject")!.Value] }));
        var times = Copied("periods");
        Rows("periods").AddRange(times.Count > 0 ? times : Enumerable.Range(0, UsualTimes.Length / 2).Select(at => new JsonObject { ["number"] = at + 1, ["start"] = UsualTimes[at * 2], ["end"] = UsualTimes[at * 2 + 1], ["term"] = id }));
        return Json(term.DeepClone(), HttpStatusCode.Created);
    }

    private JsonObject AddSubject(JsonObject json, long term)
    {
        var name = json.Text("name")!;
        var colors = Me["colors"]!.AsArray();
        var subject = new JsonObject
        {
            ["id"] = New(), ["term"] = term, ["name"] = name, ["short"] = json.Text("short") ?? name[..Math.Min(3, name.Length)], ["color"] = json.Text("color") ?? colors[Rows("subjects").Count % colors.Count]!.GetValue<string>(),
            ["factor"] = json.Number("factor") ?? 1, ["counts"] = json["counts"] is null || json.Flag("counts")
        };
        subject.With(json.Fields("teacher", "room", "notes", "group", "target", "credits", "maxAttempts"));
        subject["categories"] = IsUniversity ? new JsonArray() : new JsonArray([.. new[] { "Schriftlich", "Mündlich" }.Select(part => new JsonObject { ["id"] = New(), ["name"] = part, ["weight"] = 1 })]);
        Rows("subjects").Add(subject);
        return subject;
    }

    /// <summary>A term before this one with other grades and one subject, Astronomie.</summary>
    /// <returns>Its id.</returns>
    public long AddEarlierTerm()
    {
        var term = Rows("terms")[0].DeepClone().AsObject().With(new JsonObject { ["id"] = New(), ["name"] = "2. Halbjahr 8b", ["start"] = "2026-02-01", ["end"] = "2026-07-31", ["scale"] = "points15", ["running"] = false });
        Rows("terms").Insert(0, term);
        AddSubject(new JsonObject { ["name"] = "Astronomie" }, term.Id("id")!.Value);
        return term.Id("id")!.Value;
    }

    /// <summary>The subject in everything that names it.</summary>
    private void Rename(long id, JsonNode? name)
    {
        foreach (var row in new[] { "homework", "exams", "decks", "events" }.SelectMany(Rows).Where(row => (row["subject"] as JsonObject)?.Id("id") == id)) row["subject"] = name?.DeepClone();
    }

    private HttpResponseMessage SaveFree(JsonObject json, JsonObject? old)
    {
        if (json.Text("name") is null) return Invalid("name");
        var start = json.Day("start")!.Value;
        var end = json.Day("end") ?? start;
        if (end < start) return Invalid("end", "Der letzte Tag darf nicht vor dem ersten liegen.");
        var free = old ?? new JsonObject { ["id"] = New() };
        free.With(new JsonObject { ["name"] = json.Text("name"), ["start"] = Text(start), ["end"] = Text(end) });
        if (old is null) Rows("free").Add(free);
        return Json(free.DeepClone(), old is null ? HttpStatusCode.Created : HttpStatusCode.OK);
    }
}
