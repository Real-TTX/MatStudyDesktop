using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Core.Server;

namespace MatStudyDesktop.Tests;

/// <summary>Groups, members and invitations against a real MatStudy: Anna makes a group, Lena joins it.</summary>
public sealed class GroupsLiveTests : LiveTest
{
    [LiveFact]
    public Task A_group_from_its_first_member_to_its_end() => Run(anna => Run(async lena =>
    {
        var made = await anna.SaveGroupAsync(null, "Livetest", "#0f7a80");
        var group = made.Group.Id;
        try
        {
            Assert.Equal((Role.Admin, 1, true), (made.Group.Role, made.Group.Members, made.Members.Single().IsMe));
            Assert.Contains(anna.Me!.Groups, one => one.Id == group);
            Assert.Equal("Livetest 2", (await anna.SaveGroupAsync(group, "Livetest 2", "#c2362b")).Group.Name);
            Assert.Equal("name", (await Assert.ThrowsAsync<StudyException>(() => anna.SaveGroupAsync(group, "", "#c2362b"))).Field);

            var link = await anna.InviteAsync(group, Role.Member, 1);
            Assert.Equal((Role.Member, 0, 1), (link.Role, link.Uses, link.MaxUses));
            Assert.Equal(link.Id, Assert.Single(await anna.AskAsync(anna.Invitations(group))).Id);
            var key = Study.KeyOf(link.Url)!.Value;
            var look = await lena.LookAsync(key);
            Assert.Equal(("Livetest 2", false), (look.GroupName, look.AlreadyMember));
            var joined = await lena.JoinAsync(key);
            Assert.Equal((group, Role.Member, 2), (joined.Group.Id, joined.Group.Role, joined.Members.Count));
            Assert.Contains(lena.Me!.Groups, one => one.Id == group);

            // Lena shows her timetable, Anna looks at it and sees no longer than she shows it.
            var member = (await anna.AskAsync(anna.Group(group))).Members.Single(one => !one.IsMe).Id;
            var today = DateOnly.FromDateTime(DateTime.Now);
            await lena.ShowTimetableAsync(group, true);
            Assert.True(lena.Me!.Groups.Single(one => one.Id == group).ShowsTimetable);
            Assert.Equal(14, (await anna.AskAsync(anna.TimetableOf(group, member, today, today.AddDays(13)))).Count);
            await lena.ShowTimetableAsync(group, false);
            await Assert.ThrowsAsync<StudyException>(() => anna.AskAsync(anna.TimetableOf(group, member, today, today.AddDays(13))));

            // What Lena shares Anna takes out of the group again.
            var shared = await lena.AddEventAsync(new EventInput("Livetest", today.AddDays(3), null, today.AddDays(3), null, "", "", null, null, group, null));
            Assert.Equal((false, true), ((await anna.AskAsync(anna.Event(shared.Id))) is var seen && seen.CanEdit, seen.Shared!.CanUnshare));
            await anna.UnshareEventAsync(shared.Id);
            Assert.True((await Assert.ThrowsAsync<StudyException>(() => anna.AskAsync(anna.Event(shared.Id)))).IsMissing);
            await lena.DeleteEventAsync(shared.Id, shared.Start, SeriesScope.All);

            await anna.SaveMemberAsync(group, member, Role.Reader);
            await lena.RefreshAsync();
            Assert.False(lena.Me!.Groups.Single(one => one.Id == group).CanShare);
            await Assert.ThrowsAsync<StudyException>(() => lena.AskAsync(lena.Invitations(group)));
            // The last organiser stays as long as others are there.
            var me = (await anna.AskAsync(anna.Group(group))).Members.Single(one => one.IsMe).Id;
            Assert.NotEmpty((await Assert.ThrowsAsync<StudyException>(() => anna.RemoveMemberAsync(group, me))).Message);

            var forAll = await anna.InviteAsync(group, Role.Reader, 60);
            await anna.RevokeAsync(group, forAll.Id);
            Assert.DoesNotContain(await anna.AskAsync(anna.Invitations(group)), one => one.Id == forAll.Id);
            Assert.True((await Assert.ThrowsAsync<StudyException>(() => lena.LookAsync(Study.KeyOf(forAll.Url)!.Value))).IsMissing);

            await anna.RemoveMemberAsync(group, member);
            await lena.RefreshAsync();
            Assert.DoesNotContain(lena.Me!.Groups, one => one.Id == group);
        }
        finally { await anna.DeleteGroupAsync(group); }
        Assert.DoesNotContain(anna.Me!.Groups, one => one.Id == group);
    }, "MATSTUDY_STUDENT_TOKEN"));

    [LiveFact]
    public Task The_evening_and_its_cards_are_saved_and_put_back() => Run(async study =>
    {
        var before = study.Me!.Notifications;
        try
        {
            await study.SaveNotificationsAsync(before with { Evening = new TimeOnly(19, 30), Cards = !before.Cards });
            Assert.Equal(before with { Evening = new TimeOnly(19, 30), Cards = !before.Cards }, study.Me!.Notifications);
        }
        finally { await study.SaveNotificationsAsync(before); }
        Assert.Equal(before, study.Me!.Notifications);
    });
}
