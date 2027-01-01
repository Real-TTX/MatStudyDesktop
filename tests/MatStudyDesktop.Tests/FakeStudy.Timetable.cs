using System.Net;
using System.Text.Json.Nodes;

namespace MatStudyDesktop.Tests;

/// <summary>The timetable: its days are worked out from the lessons, the days off and what is different on single days, as the server does it.</summary>
internal sealed partial class FakeStudy
{
    partial void AddTimetable()
    {
        On("GET", "timetable", call =>
        {
            var from = call.Day("from") ?? MondayOf(Today);
            var to = call.Day("to") ?? from.AddDays(6);
            return to.DayNumber - from.DayNumber >= 62 ? Invalid("to", "Höchstens 62 Tage auf einmal.") : Json(Enumerable.Range(0, Math.Max(0, to.DayNumber - from.DayNumber) + 1).Select(step => PlanOf(from.AddDays(step))));
        });
        On("GET", "lessons", _ => Json(OfTerm("lessons")));
        On("POST", "lessons", call => SaveLesson(call.Json, null));
        On("PUT", "lessons/*", call => Find("lessons", call.Id(1)) is { } old ? SaveLesson(call.Json, old) : Missing);
        On("DELETE", "lessons/*", call =>
        {
            if (Find("lessons", call.Id(1)) is not { } old) return Missing;
            if (call.Day("fromDay") is { } from && Begins(old) < from)
            {
                old["to"] = Text(from.AddDays(-1));
                Rows("changes").RemoveAll(row => row.Id("lesson") == call.Id(1) && row.Day("date") >= from);
                return Nothing;
            }
            Rows("lessons").Remove(old);
            Rows("changes").RemoveAll(row => row.Id("lesson") == call.Id(1));
            return Nothing;
        });
        On("PUT", "lessons/*/changes/*", call => Find("lessons", call.Id(1)) is { } lesson ? SaveChange(lesson, DateOnly.ParseExact(call.Parts[3], "yyyy-MM-dd"), call.Json) : Missing);
        On("POST", "changes", call => SaveExtra(call.Json, null));
        On("PUT", "changes/*", call => Find("changes", call.Id(1)) is { } old ? SaveExtra(call.Json, old) : Missing);
        On("DELETE", "changes/*", call => Rows("changes").RemoveAll(row => row.Id("id") == call.Id(1)) > 0 ? Nothing : Missing);
        On("GET", "periods", _ => Json(OfTerm("periods").OrderBy(row => row.Int("number"))));
        On("PUT", "periods", call => SavePeriods(call.Json.Objects("periods")));
        On("GET", "groups/*/members/*/timetable", call =>
        {
            var from = call.Day("from") ?? MondayOf(Today);
            return MemberPlans.TryGetValue($"{call.Id(1)}/{call.Id(3)}", out var plan) ? Json(plan.Where(day => day.Day("date") >= from && day.Day("date") <= (call.Day("to") ?? from.AddDays(6)))) : Missing;
        });
    }

    /// <summary>The day as GET timetable answers it, a PlanDay.</summary>
    public JsonObject PlanOf(DateOnly day)
    {
        var free = FreeOn(day);
        var term = TermOn(day);
        var letter = term is null ? null : LetterOf(day, term);
        List<JsonObject> slots = [];
        foreach (var lesson in free is null && term is not null ? Rows("lessons").Where(one => Runs(one, day, term, letter)) : [])
        {
            var slot = SlotOf(lesson, lesson.Id("id"), day, day);
            if (Rows("changes").Find(row => row.Id("lesson") == lesson.Id("id") && row.Day("date") == day) is { } change)
            {
                (slot["change"], slot["note"]) = (change.Id("id"), change.Text("note"));
                if (change.Text("kind") == "cancelled") slot["state"] = "cancelled";
                else if (change.Text("kind") == "moved") (slot["state"], slot["otherDate"]) = ("movedaway", Text(change.Day("newDate") ?? day));
                else Fill(slot, change)["state"] = "changed";
            }
            slots.Add(slot);
        }
        foreach (var change in Rows("changes"))
        {
            if (change.Text("kind") == "moved" && (change.Day("newDate") ?? change.Day("date")) == day && Find("lessons", change.Id("lesson")) is { } lesson)
            {
                var slot = Fill(SlotOf(lesson, lesson.Id("id"), day, change.Day("date")!.Value), change);
                (slot["change"], slot["note"], slot["state"], slot["otherDate"]) = (change.Id("id"), change.Text("note"), "movedhere", change.Text("date"));
                slots.Add(slot);
            }
            else if (change.Text("kind") == "extra" && change.Day("date") == day)
            {
                var slot = SlotOf(change, null, day, day);
                (slot["change"], slot["note"], slot["state"], slot["kind"]) = (change.Id("id"), change.Text("note"), "extra", change.Text("lessonKind"));
                slots.Add(slot);
            }
        }
        return new JsonObject
        {
            ["date"] = Text(day), ["free"] = free?.Text("name"), ["week"] = letter is { } number ? ((char)('A' + number - 1)).ToString() : null,
            ["lessons"] = new JsonArray([.. slots.OrderBy(slot => slot.Time("start")).ThenBy(slot => slot.Time("end")).ThenBy(slot => slot.Id("lesson") ?? long.MaxValue)])
        };
    }

    /// <summary>The first lesson of a subject after a day that takes place; in a later term it is the subject of that name.</summary>
    public DateOnly? NextLesson(long subject, DateOnly after)
    {
        var name = Find("subjects", subject)?.Text("name");
        return Enumerable.Range(1, 200).Select(step => after.AddDays(step)).Where(day => PlanOf(day).Objects("lessons").Any(slot => TakesPlace(slot) && (SubjectOf(slot).Id("id") == subject || SubjectOf(slot).Text("name") == name))).Select(day => (DateOnly?)day).FirstOrDefault();
    }

    public static bool TakesPlace(JsonObject slot) => slot.Text("state") is not ("cancelled" or "movedaway");

    private IEnumerable<JsonObject> OfTerm(string table) => Rows(table).Where(row => row.Id("term") == TermId);
    private static JsonObject SubjectOf(JsonObject row) => row["subject"] as JsonObject ?? [];
    private static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
    private JsonObject? TermOn(DateOnly day) => Rows("terms").Find(term => term.Day("start") <= day && day <= term.Day("end"));
    private JsonObject? FreeOn(DateOnly day) => Rows("free").Find(free => free.Day("start") <= day && day <= free.Day("end"));
    private static bool IsInside(DateOnly day, JsonObject term) => (term.Day("lecturesFrom") ?? term.Day("start")) <= day && day <= (term.Day("lecturesTo") ?? term.Day("end"));
    /// <summary>The first day it takes place.</summary>
    private DateOnly Begins(JsonObject lesson) => lesson.Day("from") ?? Find("terms", lesson.Id("term"))!.Day("start")!.Value;

    private static bool Runs(JsonObject lesson, DateOnly day, JsonObject term, int? letter)
    {
        var weeks = term.Int("weeks") > 1 ? (lesson["weeks"] as JsonArray ?? []).Select(week => week!.GetValue<int>()).ToList() : [];
        return lesson.Id("term") == term.Id("id") && IsInside(day, term) && lesson.Int("weekday") == ((int)day.DayOfWeek + 6) % 7 + 1 && !(lesson.Day("from") > day) && !(lesson.Day("to") < day) && (weeks.Count == 0 || letter is { } now && weeks.Contains(now));
    }

    /// <summary>The letter of the week (1 = A), counted from the one the term names; a week without school has none and does not count.</summary>
    private int? LetterOf(DateOnly day, JsonObject term)
    {
        if (term.Int("weeks") is not ({ } length and > 1) || term.Int("thisWeek") is not { } mark || term.Day("weekMonday") is not { } other || !IsInside(day, term)) return null;
        bool Skips(DateOnly monday) => term.Flag("skipFree") && Enumerable.Range(0, 5).All(step => FreeOn(monday.AddDays(step)) is not null);
        var week = MondayOf(day);
        if (Skips(week)) return null;
        var steps = 0;
        for (; other < week; other = other.AddDays(7)) steps += Skips(other) ? 0 : 1;
        while (other > week)
        {
            other = other.AddDays(-7);
            steps -= Skips(other) ? 0 : 1;
        }
        return ((mark - 1 + steps) % length + length) % length + 1;
    }

    private JsonObject SlotOf(JsonObject lesson, long? id, DateOnly day, DateOnly planned)
    {
        var subject = Find("subjects", lesson.Id("subject"));
        return new JsonObject
        {
            ["lesson"] = id, ["change"] = null, ["subject"] = SubjectName(lesson.Id("subject")), ["date"] = Text(day), ["plannedDate"] = Text(planned), ["start"] = lesson.Text("start"), ["end"] = lesson.Text("end"),
            ["room"] = lesson.Text("room") ?? subject?.Text("room"), ["teacher"] = lesson.Text("teacher") ?? subject?.Text("teacher"), ["kind"] = lesson.Text("kind"), ["state"] = "normal", ["note"] = null,
            ["otherDate"] = null, ["roomChanged"] = false, ["teacherChanged"] = false
        };
    }

    /// <summary>Only what the change names is different; a new start without an end keeps the length, another subject brings its teacher.</summary>
    private JsonObject Fill(JsonObject slot, JsonObject change)
    {
        if (change.Id("subject") is { } other && other != SubjectOf(slot).Id("id")) (slot["subject"], slot["teacher"]) = (SubjectName(other), Find("subjects", other)?.Text("teacher"));
        if (change.Time("start") is { } start) (slot["end"], slot["start"]) = (Text(start.Add(slot.Time("end")!.Value - slot.Time("start")!.Value)), Text(start));
        if (change.Text("end") is { } end) slot["end"] = end;
        foreach (var name in new[] { "room", "teacher" })
        {
            if (change.Text(name) is not { } now) continue;
            (slot[name + "Changed"], slot[name]) = (now != slot.Text(name), now);
        }
        return slot;
    }

    private static string Text(TimeOnly time) => time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);

    private HttpResponseMessage SaveLesson(JsonObject json, JsonObject? old)
    {
        var term = old?.Id("term") ?? TermId;
        var subject = json.Id("subject");
        if (json.Text("newSubject") is { } name) subject = Rows("subjects").Find(row => row.Id("term") == term && string.Equals(row.Text("name"), name, StringComparison.OrdinalIgnoreCase))?.Id("id") ?? NewSubject(name, term);
        if (Find("subjects", subject) is null) return Invalid("subject", "Bitte wähle etwas aus der Liste.");
        JsonObject? Period(string field) => json.Int(field) is { } number ? Rows("periods").Find(row => row.Id("term") == term && row.Int("number") == number) : null;
        if ((Period("fromPeriod")?.Time("start") ?? json.Time("start")) is not { } start) return Invalid("start");
        if (((Period("toPeriod") ?? Period("fromPeriod"))?.Time("end") ?? json.Time("end")) is not { } end) return Invalid("end");
        if (start >= end) return Invalid("end", "Das Ende muss nach dem Anfang liegen.");
        var now = new JsonObject { ["id"] = old?.Id("id") ?? New(), ["term"] = term, ["subject"] = subject, ["start"] = Text(start), ["end"] = Text(end), ["weeks"] = json["weeks"]?.DeepClone() ?? new JsonArray(), ["from"] = json.Text("validFrom"), ["to"] = json.Text("validTo") }
            .With(json.Fields("weekday", "room", "teacher", "kind"));
        if (old is null)
        {
            Rows("lessons").Add(now);
            return Json(now, HttpStatusCode.Created);
        }
        var days = now.Int("weekday")!.Value - old.Int("weekday")!.Value;
        if (json.Day("fromDay") is { } from && Begins(old) < from)
        {
            // The days before stay as they were.
            if (now.All(field => JsonNode.DeepEquals(field.Value, old[field.Key]))) return Json(old);
            (now["id"], now["from"], old["to"]) = (New(), Text(from), Text(from.AddDays(-1)));
            Rows("lessons").Add(now);
            Follow(old, now, from, days);
        }
        else
        {
            old.With(now);
            Follow(old, now, DateOnly.MinValue, days);
        }
        return Json(now);
    }

    /// <summary>The changes of single days go along with their lesson, to another weekday by the days between.</summary>
    private void Follow(JsonObject old, JsonObject now, DateOnly since, int days)
    {
        foreach (var change in Rows("changes").Where(row => row.Id("lesson") == old.Id("id") && row.Day("date") >= since).ToList())
        {
            var day = change.Day("date")!.Value.AddDays(days);
            if (day < since) Rows("changes").Remove(change);
            else (change["lesson"], change["date"]) = (now.Id("id"), Text(day));
        }
    }

    private long NewSubject(string name, long term)
    {
        var colors = Me["colors"]!.AsArray();
        var row = new JsonObject { ["id"] = New(), ["term"] = term, ["name"] = name, ["short"] = name[..Math.Min(3, name.Length)], ["color"] = colors[Rows("subjects").Count % colors.Count]!.DeepClone(), ["factor"] = 1, ["counts"] = true, ["categories"] = new JsonArray() };
        Rows("subjects").Add(row);
        return row.Id("id")!.Value;
    }

    private HttpResponseMessage SaveChange(JsonObject lesson, DateOnly day, JsonObject json)
    {
        var id = lesson.Id("id");
        var subject = Find("subjects", lesson.Id("subject"));
        var kind = json.Text("kind");
        var now = new JsonObject { ["lesson"] = id, ["date"] = Text(day), ["lessonKind"] = null }.With(json.Fields("kind", "newDate", "start", "end", "subject", "room", "teacher", "note"));
        // Only what differs from the plan is kept.
        foreach (var (name, plan) in new[] { ("start", lesson.Text("start")), ("end", lesson.Text("end")), ("newDate", Text(day)), ("room", lesson.Text("room") ?? subject?.Text("room")), ("teacher", lesson.Text("teacher") ?? subject?.Text("teacher")) })
            if (now.Text(name) == plan || kind == "cancelled") now[name] = null;
        if (now.Id("subject") == lesson.Id("subject") || kind != "changed") now["subject"] = null;
        if (kind == "changed") now["newDate"] = null;
        if (kind == "moved" && now.Text("newDate") is null && now.Text("start") is null && now.Text("end") is null) return Invalid("newDate", "Wähle einen anderen Tag oder eine andere Zeit.");
        if (kind == "changed" && now.Id("subject") is null && new[] { "start", "end", "room", "teacher", "note" }.All(name => now.Text(name) is null)) return Invalid("kind", "Trag ein, was anders ist.");
        var old = Rows("changes").Find(row => row.Id("lesson") == id && row.Day("date") == day);
        now["id"] = old?.Id("id") ?? New();
        if (old is not null) Rows("changes").Remove(old);
        Rows("changes").Add(now);
        return Changed(now, lesson.Id("subject"), day);
    }

    private HttpResponseMessage SaveExtra(JsonObject json, JsonObject? old)
    {
        if (json.Id("subject") is null) return Invalid("subject");
        if (json.Time("start") is not { } start) return Invalid("start");
        if (json.Time("end") is not { } end) return Invalid("end");
        if (start >= end) return Invalid("end", "Das Ende muss nach dem Anfang liegen.");
        var (subject, day) = (old?.Id("subject"), old?.Day("date"));
        var now = new JsonObject { ["id"] = old?.Id("id") ?? New(), ["lesson"] = null, ["kind"] = "extra", ["newDate"] = null }.With(json.Fields("date", "start", "end", "subject", "room", "teacher", "note", "lessonKind"));
        if (old is null) Rows("changes").Add(now);
        else old.With(now);
        return Changed(now, subject, day, old is null ? HttpStatusCode.Created : HttpStatusCode.OK);
    }

    /// <summary>With the homework due with a subject on a day it does not take place any more.</summary>
    private HttpResponseMessage Changed(JsonObject change, long? subject, DateOnly? day, HttpStatusCode status = HttpStatusCode.OK)
    {
        var isGone = subject is not null && day is { } date && !PlanOf(date).Objects("lessons").Any(slot => TakesPlace(slot) && SubjectOf(slot).Id("id") == subject);
        var due = isGone ? Rows("homework").Count(row => SubjectOf(row).Id("id") == subject && row.Day("due") == day && !row.Flag("done") && row.Flag("canEdit")) : 0;
        return Json(new JsonObject { ["change"] = change.DeepClone(), ["homeworkDue"] = due }, status);
    }

    private HttpResponseMessage SavePeriods(IReadOnlyList<JsonObject> periods)
    {
        var all = periods.OrderBy(row => row.Int("number")).ToList();
        if (all.Zip(all.Skip(1)).Any(pair => pair.Second.Time("start") < pair.First.Time("end"))) return Invalid("periods", "Beginnt, bevor die davor endet.");
        if (all.Any(row => row.Time("start") >= row.Time("end"))) return Invalid("periods", "Das Ende muss nach dem Anfang liegen.");
        foreach (var lesson in OfTerm("lessons"))
        {
            var (start, end) = (lesson.Text("start"), lesson.Text("end"));
            foreach (var old in OfTerm("periods"))
            {
                if (all.Find(row => row.Int("number") == old.Int("number")) is not { } now) continue;
                if (start == old.Text("start")) lesson["start"] = now.Text("start");
                if (end == old.Text("end")) lesson["end"] = now.Text("end");
            }
        }
        Rows("periods").RemoveAll(row => row.Id("term") == TermId);
        Rows("periods").AddRange(all.Select(row => new JsonObject { ["term"] = TermId }.With(row.Fields("number", "start", "end"))));
        return Json(OfTerm("periods"));
    }
}
