using System.Net;
using System.Text.Json.Nodes;

namespace MatStudyDesktop.Tests;

/// <summary>Groups, their members and invitations. A group stands in "me" and, with its members, in the table "groups".</summary>
internal sealed partial class FakeStudy
{
    private static readonly string[] SharedTables = ["homework", "exams", "decks", "events"];

    partial void AddGroups()
    {
        On("GET", "groups", _ => Json(Groups));
        On("GET", "groups/*", call => DetailOf(call.Id(1)));
        On("POST", "groups", call => call.Json.Text("name") is { } name ? NewGroup(New(), name, call.Json.Text("color") ?? "#2f3a8f", "admin", []) : Invalid("name"));
        On("PUT", "groups/*", call => ForAdmin(call, group =>
        {
            if (call.Json.Text("name") is not { } name) return Invalid("name");
            (group["name"], group["color"]) = (name, call.Json.Text("color") ?? group.Text("color"));
            foreach (var shared in SharedTables.SelectMany(Rows).Select(row => row["shared"]).OfType<JsonObject>().Where(shared => shared.Id("group") == call.Id(1))) shared["groupName"] = name;
            return DetailOf(call.Id(1));
        }));
        On("DELETE", "groups/*", call => ForAdmin(call, _ => EndOf(call.Id(1))));
        On("PUT", "groups/*/timetable", call =>
        {
            if (GroupOf(call.Id(1)) is not { } group) return Missing;
            group["showsTimetable"] = call.Json.Flag("on");
            MembersOf(call.Id(1)).First(member => member.Flag("isMe"))["showsTimetable"] = call.Json.Flag("on");
            return Nothing;
        });
        On("PUT", "groups/*/members/*", call => ForAdmin(call, group =>
        {
            if (MembersOf(call.Id(1)).FirstOrDefault(one => one.Id("id") == call.Id(3)) is not { } member) return Missing;
            if (call.Json.Text("role") is not ("reader" or "member" or "admin") and var unknown) return Invalid("role", $"{unknown}?");
            if (call.Json.Text("role") != "admin" && IsLastAdmin(call.Id(1), member)) return Invalid("role", "Mach zuerst jemand anderen zum Verwalter.");
            member["role"] = call.Json.Text("role");
            if (member.Flag("isMe")) group["role"] = call.Json.Text("role");
            return Nothing;
        }));
        On("DELETE", "groups/*/members/*", call =>
        {
            if (MembersOf(call.Id(1)).FirstOrDefault(one => one.Id("id") == call.Id(3)) is not { } member) return Missing;
            if (!member.Flag("isMe") && GroupOf(call.Id(1))?.Text("role") != "admin") return Forbidden;
            if (IsLastAdmin(call.Id(1), member) && MembersOf(call.Id(1)).Count > 1) return Invalid("role", "Mach zuerst jemand anderen zum Verwalter.");
            if (member.Flag("isMe")) return EndOf(call.Id(1));
            member.Parent!.AsArray().Remove(member);
            GroupOf(call.Id(1))!["members"] = MembersOf(call.Id(1)).Count;
            Rows("invites").RemoveAll(invite => invite.Id("group") == call.Id(1));
            return Nothing;
        });
        On("GET", "groups/*/members/*/timetable", call => MemberPlans.TryGetValue($"{call.Id(1)}/{call.Id(3)}", out var days) ? Json(days.Where(day => day.Day("date") >= call.Day("from") && day.Day("date") <= call.Day("to"))) : Missing);

        On("GET", "groups/*/invites", call => ForAdmin(call, _ => Json(Rows("invites").Where(invite => invite.Id("group") == call.Id(1)))));
        On("POST", "groups/*/invites", call => ForAdmin(call, _ =>
        {
            var id = New();
            var invite = new JsonObject
            {
                ["id"] = id, ["group"] = call.Id(1), ["url"] = $"{Address}/Join/00000000-0000-4000-8000-{id:000000000000}", ["role"] = call.Json.Text("role") ?? "member", ["uses"] = 0, ["maxUses"] = call.Json.Int("maxUses") ?? 60,
                ["expires"] = Text(Today.AddDays(7)) + "T08:20:00Z"
            };
            Rows("invites").Add(invite);
            return Json(invite.DeepClone(), HttpStatusCode.Created);
        }));
        On("DELETE", "groups/*/invites/*", call => ForAdmin(call, _ => Rows("invites").RemoveAll(invite => invite.Id("id") == call.Id(3)) > 0 ? Nothing : Missing));
        // Every key that is not one of these links leads into a group of somebody else; the one of nothing has ended.
        On("GET", "invites/*", call =>
        {
            if (call.Parts[1] == Guid.Empty.ToString()) return Missing;
            var mine = GroupOf(Rows("invites").Find(invite => invite.Text("url")!.EndsWith(call.Parts[1], StringComparison.Ordinal))?.Id("group") ?? 900);
            return Json(new JsonObject { ["group"] = mine?.Id("id") ?? 900, ["groupName"] = mine?.Text("name") ?? "Mathe-Lerngruppe", ["invitedBy"] = "Ben", ["alreadyMember"] = mine is not null });
        });
        On("POST", "invites/*/join", call => call.Parts[1] == Guid.Empty.ToString() ? Missing : GroupOf(900) is not null ? DetailOf(900)
            : NewGroup(900, "Mathe-Lerngruppe", "#0f7a80", "member", [new JsonObject { ["id"] = 901, ["name"] = "Ben", ["initials"] = "B", ["role"] = "admin", ["isMe"] = false, ["showsTimetable"] = false }]));
    }

    /// <summary>The person is somebody else in this group.</summary>
    public void BecomeIn(long group, string role)
    {
        GroupOf(group)!["role"] = role;
        MembersOf(group).First(member => member.Flag("isMe"))["role"] = role;
    }

    private JsonObject? GroupOf(long id) => Groups.FirstOrDefault(group => group.Id("id") == id);
    private IReadOnlyList<JsonObject> MembersOf(long id) => Rows("groups").Find(row => row["group"]!.AsObject().Id("id") == id)?.Objects("members") ?? [];
    private bool IsLastAdmin(long group, JsonObject member) => member.Text("role") == "admin" && MembersOf(group).Count(one => one.Text("role") == "admin") == 1;
    private HttpResponseMessage ForAdmin(Call call, Func<JsonObject, HttpResponseMessage> work) => GroupOf(call.Id(1)) is not { } group ? Missing : group.Text("role") == "admin" ? work(group) : Forbidden;
    private HttpResponseMessage DetailOf(long id) => GroupOf(id) is { } group ? Json(new JsonObject { ["group"] = group.DeepClone(), ["members"] = new JsonArray([.. MembersOf(id).Select(member => member.DeepClone())]) }) : Missing;

    private HttpResponseMessage NewGroup(long id, string name, string color, string role, IEnumerable<JsonObject> others)
    {
        var person = Me["person"]!.AsObject().Text("name")!;
        var members = new JsonArray([.. others, new JsonObject { ["id"] = New(), ["name"] = person, ["initials"] = person[..1], ["role"] = role, ["isMe"] = true, ["showsTimetable"] = false }]);
        var group = new JsonObject { ["id"] = id, ["name"] = name, ["color"] = color, ["role"] = role, ["members"] = members.Count, ["showsTimetable"] = false };
        Rows("groups").Add(new JsonObject { ["group"] = group.DeepClone(), ["members"] = members });
        Me["groups"]!.AsArray().Add(group);
        return DetailOf(id);
    }

    /// <summary>The group is gone for the person: what they shared stays with them, what others shared goes.</summary>
    private HttpResponseMessage EndOf(long id)
    {
        Me["groups"]!.AsArray().Remove(GroupOf(id));
        Rows("groups").RemoveAll(row => row["group"]!.AsObject().Id("id") == id);
        Rows("invites").RemoveAll(invite => invite.Id("group") == id);
        bool IsOfIt(JsonObject row) => (row["shared"] as JsonObject)?.Id("group") == id;
        foreach (var table in SharedTables)
        {
            Rows(table).RemoveAll(row => IsOfIt(row) && !row.Flag("canEdit"));
            foreach (var row in Rows(table).Where(IsOfIt)) row["shared"] = null;
        }
        return Nothing;
    }
}
