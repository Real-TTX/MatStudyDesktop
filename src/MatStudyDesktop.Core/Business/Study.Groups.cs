using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Core.Business;

/// <summary>A class or people who learn together. What changes the groups of the person asks for the person anew.</summary>
public sealed partial class Study
{
    public Question<GroupDetail> Group(long id) => new("groups/" + Text(id));
    public async Task<GroupDetail> SaveGroupAsync(long? id, string name, string color, CancellationToken cancellationToken = default)
    {
        var saved = await SaveAsync<GroupDetail>("groups", id, new { name, color }, cancellationToken);
        await RefreshAsync(cancellationToken);
        return saved;
    }
    /// <summary>What was shared stays with its authors.</summary>
    public Task DeleteGroupAsync(long id, CancellationToken cancellationToken = default) => AnewAsync(DeleteAsync("groups", id, cancellationToken), cancellationToken);
    /// <summary>The others may look at the timetable of the person.</summary>
    public Task ShowTimetableAsync(long group, bool on, CancellationToken cancellationToken = default) => AnewAsync(SendAsync(HttpMethod.Put, $"groups/{Text(group)}/timetable", new { on }, cancellationToken), cancellationToken);
    public Task SaveMemberAsync(long group, long member, Role role, CancellationToken cancellationToken = default) => AnewAsync(SendAsync(HttpMethod.Put, $"groups/{Text(group)}/members/{Text(member)}", new { role }, cancellationToken), cancellationToken);
    /// <summary>Takes somebody out; oneself = leave.</summary>
    public Task RemoveMemberAsync(long group, long member, CancellationToken cancellationToken = default) => AnewAsync(DeleteAsync($"groups/{Text(group)}/members", member, cancellationToken), cancellationToken);
    public Question<List<PlanDay>> TimetableOf(long group, long member, DateOnly from, DateOnly to) => new(Path($"groups/{Text(group)}/members/{Text(member)}/timetable", ("from", Text(from)), ("to", Text(to))));

    public Question<List<Invitation>> Invitations(long group) => new($"groups/{Text(group)}/invites");
    /// <param name="maxUses">1, or 60 for a class.</param>
    public Task<Invitation> InviteAsync(long group, Role role, int maxUses, CancellationToken cancellationToken = default) => SendAsync<Invitation>(HttpMethod.Post, $"groups/{Text(group)}/invites", new { role, maxUses }, cancellationToken);
    public Task RevokeAsync(long group, long invitation, CancellationToken cancellationToken = default) => DeleteAsync($"groups/{Text(group)}/invites", invitation, cancellationToken);

    /// <summary>The key in a link somebody was sent; null when there is none in it.</summary>
    public static Guid? KeyOf(string link) => Guid.TryParse(link.Trim().TrimEnd('/').Split('/')[^1].Split('?', '#')[0], out var key) ? key : null;
    public Task<InvitationLook> LookAsync(Guid key, CancellationToken cancellationToken = default) => SendAsync<InvitationLook>(HttpMethod.Get, "invites/" + key.ToString("D"), null, cancellationToken);
    public async Task<GroupDetail> JoinAsync(Guid key, CancellationToken cancellationToken = default)
    {
        var joined = await SendAsync<GroupDetail>(HttpMethod.Post, $"invites/{key:D}/join", null, cancellationToken);
        await RefreshAsync(cancellationToken);
        return joined;
    }
}
