using Avalonia.Controls;
using Avalonia.VisualTree;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Pages;

namespace MatStudyDesktop.Tests;

/// <summary>Groups, their members, invitations and the timetable of a member.</summary>
public sealed class GroupsTests : WindowTest
{
    private static void OpenGroup(MainWindow window, long id = 1) => window.Open(Place.Groups, () => new GroupPage(window, id, () => window.Go(Place.Groups)));

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Every_page_opens(string language) => Run(language, async (_, app, window) =>
    {
        var isGerman = language == "de";
        window.Go(Place.Groups);
        await Says(window, "Klasse 9b");
        await Shot(window, "30-groups");
        OpenGroup(window);
        await Says(window, "Ben", "Mia");
        await Shot(window, "31-group");
        await PressAsync(window, isGerman ? "Stundenplan von Ben" : "Ben’s timetable");
        await Until(() => window.Current is MemberTimetablePage && Texts(window).Contains("Mathe"));
        await Shot(window, "32-member-timetable");
        OpenGroup(window);
        await PressAsync(window, isGerman ? "Ben, Mitglied" : "Ben, Member");
        Assert.IsType<MemberPage>(window.Current);
        await Shot(window, "33-member");
        OpenGroup(window);
        await PressAsync(window, isGerman ? "Bearbeiten" : "Edit");
        await Shot(window, "34-group-edit");
        OpenGroup(window);
        await PressAsync(window, isGerman ? "Einladen" : "Invite");
        await Says(window, isGerman ? "Offene Einladungen" : "Open invitations");
        await Shot(window, "35-invite");
        Narrow(window);
        await Shot(window, "36-invite-narrow");
        OpenGroup(window);
        await Says(window, "Ben");
        await Shot(window, "37-group-narrow");
        window.Open(Place.Groups, () => new MemberTimetablePage(window, app.Study.Me!.Groups[0], new Member(2, "Ben", "B", Role.Member, false, true), () => { }));
        await Says(window, "Mathe");
        await Shot(window, "38-member-timetable-narrow");
    });

    [Fact]
    public Task A_week_of_a_member_that_cannot_be_loaded_shows_no_lessons_of_another() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Groups, () => new MemberTimetablePage(window, app.Study.Me!.Groups[0], new Member(2, "Ben", "B", Role.Member, false, true), () => { }));
        await Says(window, "Mathe");
        place.Server.IsAway = true;
        await PressAsync(window, "Nächste Woche");
        await Says(window, "Diese Woche fehlt");
        Assert.DoesNotContain("Mathe", Texts(window));
        await Shot(window, "46-member-week-missing");
        place.Server.IsAway = false;
        await PressAsync(window, "Noch einmal");
        await Says(window, "Mathe");
    });

    [Fact]
    public Task A_group_is_made_changed_and_deleted() => Run("de", async (place, app, window) =>
    {
        window.Go(Place.Groups);
        window.Current!.New();
        await Shot(window, "39-group-new");
        await PressAsync(window, "Speichern");
        await Says(window, "Bitte dieses Feld ausfüllen.");
        (await FindAsync<TextBox>(window, "Name")).Text = "Chor";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is GroupPage && Texts(window).Contains("Anna (du)"));
        await PressAsync(window, "Bearbeiten");
        await Until(() => Boxes(window).Any(box => box.Text == "Chor"));
        Boxes(window).First().Text = "Schulchor";
        await PressAsync(window, "Speichern");
        await Until(() => window.Current is GroupPage && app.Study.Me!.Groups.Any(group => group.Name == "Schulchor"));
        await PressAsync(window, "Bearbeiten");
        await PressAsync(window, "Gruppe löschen");
        await AnswerAsync(window, "Löschen");
        await Until(() => window.Current is GroupsPage && app.Study.Me!.Groups.Count == 1);
        Assert.Contains(place.Server.Asked, item => item.Method == "DELETE" && item.Path.StartsWith("groups/", StringComparison.Ordinal));
    });

    [Fact]
    public Task Members_get_another_role_and_are_removed_and_the_last_organiser_stays() => Run("de", async (place, app, window) =>
    {
        OpenGroup(window);
        await PressAsync(window, "Gruppe verlassen");
        await AnswerAsync(window, "Verlassen");
        await Says(window, "Mach zuerst jemand anderen zum Verwalter.");
        await PressAsync(window, "Ben, Mitglied");
        (await FindAsync<Choice<Role>>(window, "Rolle")).Choose(Role.Admin);
        await Says(window, "Lädt auch ein und entfernt.");
        await PressAsync(window, "Speichern");
        await PressAsync(window, "Mia, Leser");
        await PressAsync(window, "Mia entfernen");
        await AnswerAsync(window, "Entfernen");
        await Until(() => window.Current is GroupPage && Texts(window).Contains("Ben") && !Texts(window).Contains("Mia"));
        await PressAsync(window, "Gruppe verlassen");
        await AnswerAsync(window, "Verlassen");
        await Until(() => window.Current is GroupsPage && app.Study.Me!.Groups.Count == 0);
        await Says(window, "Noch keine Klasse oder Gruppe");
        await Shot(window, "40-groups-empty");
        Assert.Equal(["{\"role\":\"admin\"}"], place.Server.Asked.Where(item => item.Method == "PUT").Select(item => item.Body));
    });

    [Fact]
    public Task The_own_timetable_is_shown_to_the_others() => Run("de", async (place, _, window) =>
    {
        OpenGroup(window);
        ToggleSwitch? shows = null;
        await Until(() => (shows = window.GetVisualDescendants().OfType<ToggleSwitch>().FirstOrDefault()) is not null);
        var before = shows!.IsChecked == true;
        shows.IsChecked = !before;
        await Until(() => place.Server.Groups.First().Flag("showsTimetable") != before);
        await Until(() => window.GetVisualDescendants().OfType<ToggleSwitch>().FirstOrDefault() is { } now && now != shows && now.IsChecked != before);
    });

    [Fact]
    public Task A_link_is_made_and_withdrawn() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Groups, () => new InvitePage(window, app.Study.Me!.Groups[0], () => window.Go(Place.Groups)));
        (await FindAsync<Choice<int>>(window, "Für")).Choose(1);
        await PressAsync(window, "Link erstellen");
        await Says(window, "Der Link ist fertig");
        await Shot(window, "41-invite-made");
        Assert.Equal("{\"role\":\"member\",\"maxUses\":1}", place.Server.Asked.Last(item => item.Method == "POST").Body);
        Assert.Equal(2, place.Server.Rows("invites").Count);
        await PressAsync(window, "Einladung zurückziehen");
        await AnswerAsync(window, "Zurückziehen");
        await Says(window, "Neuer Link");
        Assert.Single(place.Server.Rows("invites"));
    });

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task An_invitation_is_looked_at_before_it_is_accepted(string language) => Run(language, async (_, app, window) =>
    {
        var isGerman = language == "de";
        var (next, field) = (isGerman ? "Weiter" : "Continue", isGerman ? "Der Link, den du bekommen hast" : "The link you were sent");
        window.Go(Place.Groups);
        await PressAsync(window, isGerman ? "Einladung annehmen" : "Accept an invitation");
        await Shot(window, "42-join");
        DayTests.Box(window, field).Text = "hallo";
        await PressAsync(window, next);
        await Says(window, isGerman ? "Das ist kein Einladungslink." : "This is not an invitation link.");
        DayTests.Box(window, field).Text = FakeStudy.Address + "/Join/" + Guid.Empty;
        await PressAsync(window, next);
        await Says(window, isGerman ? "Diese Einladung gilt nicht mehr. Bitte um einen neuen Link." : "This invitation is no longer valid. Ask for a new link.");
        DayTests.Box(window, field).Text = FakeStudy.Address + "/Join/0d1c8f0e-7f1b-4a5c-9a57-2f8a6b1c3d4e";
        await PressAsync(window, next);
        await Says(window, "Mathe-Lerngruppe", isGerman ? "Ben lädt dich in diese Gruppe ein." : "Ben invites you to this group.");
        await Shot(window, "43-join-look");
        // Back to the link, and on again.
        await PressAsync(window, isGerman ? "Zurück" : "Back");
        await HasAsync(window, field);
        Assert.EndsWith("2f8a6b1c3d4e", FormBox(window, field).Text);
        await Until(() => FormBox(window, field).IsFocused);
        FormBox(window, field).Text = "hallo";
        await PressAsync(window, next);
        await Until(() => FormField(window, field).Error is { Length: > 0 });
        FormBox(window, field).Text = FakeStudy.Address + "/Join/0d1c8f0e-7f1b-4a5c-9a57-2f8a6b1c3d4e";
        await PressAsync(window, next);
        await Says(window, "Mathe-Lerngruppe");
        await PressAsync(window, isGerman ? "Beitreten" : "Join");
        await Until(() => window.Current is GroupPage && app.Study.Me!.Groups.Count == 2 && Texts(window).Contains("Ben"));
        window.Go(Place.Groups);
        await Shot(window, "44-groups-two");
    });

    [Fact]
    public Task A_reader_sees_no_button_that_would_be_refused() => Run("de", async (_, _, window) =>
    {
        OpenGroup(window);
        await Says(window, "Ben");
        await Shot(window, "45-group-reader");
        var names = window.GetVisualDescendants().OfType<Button>().Where(item => item.IsEffectivelyVisible).Select(Name).ToList();
        Assert.DoesNotContain("Einladen", names);
        Assert.DoesNotContain("Bearbeiten", names);
        Assert.DoesNotContain("Ben, Mitglied", names);
        window.Current!.New();
        Assert.IsType<GroupPage>(window.Current);
    }, before: server => server.BecomeIn(1, "reader"));

    [Fact]
    public Task A_student_has_study_groups() => Run("de", async (_, _, window) =>
    {
        window.Go(Place.Groups);
        await Says(window, "Lerngruppe Statistik");
        window.Current!.New();
        Assert.Equal("z. B. Lerngruppe Mathe", (await FindAsync<TextBox>(window, "Name")).Watermark);
    }, isStudent: true);
}
