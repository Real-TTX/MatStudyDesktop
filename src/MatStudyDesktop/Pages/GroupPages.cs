using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Models;
using MatStudyDesktop.Dialogs;

namespace MatStudyDesktop.Pages;

/// <summary>The groups of the person.</summary>
internal sealed class GroupsPage : Page
{
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };

    public GroupsPage(MainWindow window) : base(window, T("Gruppen", "Groups"))
    {
        Frame.AddHeaderButton(Ui.Button("mail", T("Einladung annehmen", "Accept an invitation"), () => Window.Open(Place.Groups, () => new JoinPage(Window, ToGroups))));
        Frame.AddHeaderButton(Ui.Button("plus", T("Neue Gruppe", "New group"), New, isPrimary: true));
        Frame.Body = _scroll;
        Draw();
    }

    public override void New() => Window.Open(Place.Groups, () => new GroupForm(Window, null, ToGroups));
    private void ToGroups() => Window.Go(Place.Groups);

    // The groups come with the person.
    public override void Refresh()
    {
        base.Refresh();
        Draw();
    }

    private void Draw()
    {
        if (Study.Me?.Groups is not { Count: > 0 } groups)
        {
            _scroll.Content = new MatEmptyState("users", Words.Pick(T("Noch keine Klasse oder Gruppe", "No class or group yet"), T("Noch keine Lerngruppe", "No study group yet")), T("Leg eine an und lade die anderen ein.", "Make one and invite the others."), Ui.Button("plus", T("Neue Gruppe", "New group"), New, isPrimary: true));
            return;
        }
        var cards = new CardGrid(300, most: 3) { Margin = new Thickness(0, 0, 16, 8) };
        cards.Children.AddRange(groups.Select(Card));
        _scroll.Content = cards;
    }

    private Border Card(Group group)
    {
        var name = Ui.Text(group.Name, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text").Use(TextBlock.FontSizeProperty, "Mat.FontSizeLg");
        name.FontWeight = FontWeight.SemiBold;
        var members = group.Members == 1 ? T("1 Mitglied", "1 member") : F("{0} Mitglieder", "{0} members", group.Members);
        var words = new StackPanel { Margin = new Thickness(14, 0), Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { name, Ui.Text($"{members} · {Words.Of(group.Role)}", "MatText.Muted", wraps: false) } };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 56, Children = { People.Round(group.Name[..1].ToUpper(Culture), group.Color, 44), words.Cell(0, 1), Ui.Glyph("chevron-right", "Mat.TextFaint", 16).Cell(0, 2) } };
        return Ui.Card(Rows.Press(row, $"{group.Name}, {members}", () => Window.Open(Place.Groups, () => new GroupPage(Window, group.Id, ToGroups))), 6);
    }
}

/// <summary>A group with its members.</summary>
internal sealed class GroupPage : Page
{
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Button _invite, _edit;
    private readonly long _id;
    private readonly Action _back;
    private Group? _group;

    public GroupPage(MainWindow window, long id, Action back) : base(window, window.Core.Study.Me?.Groups.FirstOrDefault(group => group.Id == id)?.Name ?? T("Gruppe", "Group"))
    {
        (_id, _back) = (id, back);
        _edit = Ui.Button("edit", T("Bearbeiten", "Edit"), () => Window.Open(Place.Groups, () => new GroupForm(Window, _group, Again)));
        _invite = Ui.Button("mail", T("Einladen", "Invite"), New, isPrimary: true);
        _edit.IsVisible = _invite.IsVisible = false;
        Frame.AddHeaderButton(_edit);
        Frame.AddHeaderButton(_invite);
        Frame.Body = _scroll;
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    public override void New()
    {
        if (_group is { IsAdmin: true } group) Window.Open(Place.Groups, () => new InvitePage(Window, group, Again));
    }

    private void Again() => Window.Open(Place.Groups, () => new GroupPage(Window, _id, _back));
    public override Task LoadAsync() => ShowAsync(Study.Group(_id), Show);

    private void Show(GroupDetail detail)
    {
        _group = detail.Group;
        Frame.Title = detail.Group.Name;
        _edit.IsVisible = _invite.IsVisible = detail.Group.IsAdmin;
        var members = Rows.Card("users", T("Mitglieder", "Members"), detail.Members.Select(member => Line(detail.Group, member)));

        var shows = new ToggleSwitch { IsChecked = detail.Group.ShowsTimetable };
        shows.IsCheckedChanged += (_, _) => _ = ShowTimetableAsync(shows.IsChecked == true);
        var right = new StackPanel { Spacing = 16 };
        if (Study.Has("timetable"))
        {
            var row = MatFormFields.SwitchRow(T("Meinen Stundenplan zeigen", "Show my timetable"), T("Alle in der Gruppe können ihn ansehen.", "Everybody in the group can look at it."), shows, isLast: true);
            right.Children.Add(Ui.Card(row, 14));
        }
        right.Children.Add(Ui.Button("logout", T("Gruppe verlassen", "Leave the group"), () => _ = LeaveGroupAsync(detail)).AtLeft());
        _scroll.Content = new SideBySide(members, right, 700, 0.6, 16) { Margin = new Thickness(0, 0, 16, 8) };
    }

    private Control Line(Group group, Member member)
    {
        var name = Ui.Text(member.IsMe ? F("{0} (du)", "{0} (you)", member.Name) : member.Name, wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        name.FontWeight = FontWeight.Medium;
        var words = new StackPanel { Margin = new Thickness(12, 0), Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { name, Ui.Text(Words.Of(member.Role), "MatText.Muted", wraps: false) } };
        var (opens, hasPlan) = (group.IsAdmin && !member.IsMe, member.ShowsTimetable && !member.IsMe && Study.Has("timetable"));
        // The button of the timetable lies on the line, before its arrow.
        var content = new Grid { ColumnDefinitions = new ColumnDefinitions(hasPlan ? "Auto,*,160,16" : "Auto,*,Auto,16"), Children = { People.Round(member.Initials, group.Color, 36), words.Cell(0, 1) } };
        if (opens) content.Children.Add(Ui.Glyph("chevron-right", "Mat.TextFaint", 16).Cell(0, 3));
        var line = Rows.Press(content, $"{member.Name}, {Words.Of(member.Role)}", opens ? () => Window.Open(Place.Groups, () => new MemberPage(Window, group, member, Again)) : null);
        if (!hasPlan) return line;
        var plan = Ui.Button("grid", T("Stundenplan", "Timetable"), () => Window.Open(Place.Groups, () => new MemberTimetablePage(Window, group, member, Again))).Named(F("Stundenplan von {0}", "{0}’s timetable", member.Name));
        (plan.HorizontalAlignment, plan.Margin) = (HorizontalAlignment.Right, new Thickness(0, 0, 38, 0));
        return new Grid { Children = { line, plan } };
    }

    private async Task ShowTimetableAsync(bool on)
    {
        // Also after a refusal: the switch goes back to what is true.
        await TryAsync(() => Study.ShowTimetableAsync(_id, on, Left));
        await LoadAsync();
    }

    private async Task LeaveGroupAsync(GroupDetail detail)
    {
        if (detail.Members.FirstOrDefault(member => member.IsMe) is not { } me) return;
        if (!await ConfirmDialog.AskAsync(Window, F("„{0}“ verlassen?", "Leave “{0}”?", detail.Group.Name), T("Was du geteilt hast, nimmst du mit.", "What you shared goes with you."), T("Verlassen", "Leave"), isDestructive: true)) return;
        if (await TryAsync(() => Study.RemoveMemberAsync(_id, me.Id, Left))) _back();
    }
}

/// <summary>What somebody may do in a group, or that they no longer belong to it.</summary>
internal sealed class MemberPage : Page
{
    public MemberPage(MainWindow window, Group group, Member member, Action back) : base(window, member.Name, group.Name)
    {
        var role = new RoleChoice(member.Role);
        Frame.Body = MatPage.FormBody(Fields.Add("role", T("Rolle", "Role"), role), 560);
        Frame.SetFooter(MatPage.FormActions(Save(() => Study.SaveMemberAsync(group.Id, member.Id, role.Chosen, Left), back), Back(back),
            Delete(F("{0} entfernen", "Remove {0}", member.Name), F("Was {0} geteilt hat, geht mit. Offene Links gelten dann nicht mehr.", "What {0} shared goes too. Open links end too.", member.Name), () => Study.RemoveMemberAsync(group.Id, member.Id, Left), back, T("Entfernen", "Remove"))));
    }
}

/// <summary>What somebody may do, with a sentence about it.</summary>
internal sealed class RoleChoice : StackPanel
{
    private readonly Choice<Role> _role;

    public RoleChoice(Role role)
    {
        _role = new Choice<Role>(T("Rolle", "Role"), new[] { Role.Member, Role.Reader, Role.Admin }.Select(one => (one, Words.Of(one))), role);
        var hint = Ui.Text("", "MatText.Muted");
        void Show() => hint.Text = Chosen switch { Role.Admin => T("Lädt auch ein und entfernt.", "Also invites and removes people."), Role.Member => T("Liest mit und teilt.", "Reads and shares."), _ => T("Schaut nur, zum Beispiel Eltern.", "Only looks, for example parents.") };
        _role.SelectionChanged += (_, _) => Show();
        Show();
        Spacing = 6;
        Children.AddRange([_role, hint]);
    }

    public Role Chosen => _role.Chosen;
}

/// <summary>A group that is new or changed.</summary>
internal sealed class GroupForm : Page
{
    public GroupForm(MainWindow window, Group? item, Action back) : base(window, item is null ? T("Neue Gruppe", "New group") : T("Gruppe bearbeiten", "Edit group"))
    {
        void ToGroups() => window.Go(Place.Groups);
        var used = (Study.Me?.Groups ?? []).Select(group => group.Color).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = new TextBox { Text = item?.Name ?? "", MaxLength = 100, Watermark = Words.Pick(T("z. B. Klasse 9b", "e.g. Class 9b"), T("z. B. Lerngruppe Mathe", "e.g. Study group Maths")) };
        var colour = new ColourChoice(Study.Colors, item?.Color ?? Study.Colors.FirstOrDefault(one => !used.Contains(one)));
        Frame.Body = MatPage.FormBody(new StackPanel { Spacing = 16, Children = { Fields.Add("name", "Name", name), Fields.Add("color", T("Farbe", "Colour"), colour) } }, 560);
        GroupDetail? saved = null;
        Frame.SetFooter(MatPage.FormActions(Save(async () => saved = await Study.SaveGroupAsync(item?.Id, name.Text ?? "", colour.Chosen, Left), () =>
        {
            // A new group is alone: on to the page where the others are invited.
            if (item is null) window.Open(Place.Groups, () => new GroupPage(window, saved!.Group.Id, ToGroups));
            else back();
        }), Back(back), item is null ? null : Delete(T("Gruppe löschen", "Delete group"), T("Sie verschwindet bei allen. Geteiltes bleibt bei denen, die es eingetragen haben.", "It disappears for everybody. What was shared stays with whoever entered it."), () => Study.DeleteGroupAsync(item.Id, Left), ToGroups)));
        AttachedToVisualTree += (_, _) => Ui.Post(() => name.Focus());
    }
}

/// <summary>The links that lead into a group: a new one, and those that are still open.</summary>
internal sealed class InvitePage : Page
{
    private readonly Group _group;
    private readonly ContentControl _new = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch }, _open = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };

    public InvitePage(MainWindow window, Group group, Action back) : base(window, T("Einladen", "Invite"), group.Name)
    {
        _group = group;
        Frame.Body = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = new SideBySide(_new, _open, 700, gap: 16) { Margin = new Thickness(0, 0, 16, 8) } };
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
        Ask();
    }

    public override Task LoadAsync() => ShowAsync(Study.Invitations(_group.Id), invitations =>
        _open.Content = Rows.Card("link", T("Offene Einladungen", "Open invitations"), invitations.Count == 0 ? [Rows.Nothing(T("Keine offenen Einladungen.", "No open invitations."))] : invitations.Select(Line)));

    private void Ask()
    {
        var uses = new Choice<int>(T("Für", "For"), [(60, Words.Pick(T("Die ganze Klasse (60 Personen)", "The whole class (60 people)"), T("Die ganze Gruppe (60 Personen)", "The whole group (60 people)"))), (1, T("Eine Person", "One person"))], 60);
        var role = new RoleChoice(Role.Member);
        Invitation? made = null;
        var make = Save(async () =>
        {
            made = await Study.InviteAsync(_group.Id, role.Chosen, uses.Chosen, Left);
            await LoadAsync();
        }, () => Show(made!), T("Link erstellen", "Create link"), "link").AtLeft();
        _new.Content = Card(T("Neuer Link", "New link"), T("Wer den Link öffnet, kommt in die Gruppe.", "Whoever opens the link joins the group."), Fields.Add("maxUses", T("Für", "For"), uses), Fields.Add("role", T("Rolle", "Role"), role), make);
    }

    private void Show(Invitation made)
    {
        var address = new TextBox { Text = made.Url, IsReadOnly = true, TextWrapping = TextWrapping.Wrap }.Named("Link");
        _new.Content = Card(T("Der Link ist fertig", "The link is ready"), T("Gib ihn weiter.", "Pass it on."), address,
            new MatActionBar { Children = { Ui.Button("copy", T("Kopieren", "Copy"), () => Copy(made.Url), isPrimary: true), Ui.Button("plus", T("Noch ein Link", "Another link"), Ask) } });
    }

    private static Border Card(string title, string text, params Control[] rows)
    {
        var column = new StackPanel { Spacing = 14, Children = { new StackPanel { Spacing = 2, Children = { Ui.Text(title, "MatText.SectionTitle"), Ui.Text(text, "MatText.Muted") } } } };
        column.Children.AddRange(rows);
        return Ui.Card(column);
    }

    private Control Line(Invitation invitation)
    {
        var name = Ui.Text(Words.Of(invitation.Role), wraps: false).Use(TextBlock.ForegroundProperty, "Mat.Text");
        name.FontWeight = FontWeight.Medium;
        var used = invitation.MaxUses == 1 ? T("Eine Person", "One person") : F("{0} von {1} beigetreten", "{0} of {1} joined", invitation.Uses, invitation.MaxUses);
        var words = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center, Children = { name, Ui.Text($"{used} · {F("gültig bis {0}", "valid until {0}", Words.Brief(DateOnly.FromDateTime(invitation.Expires.LocalDateTime)))}", "MatText.Muted", wraps: false) } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { Ui.Icon("copy", T("Link kopieren", "Copy the link"), () => Copy(invitation.Url)), Ui.Icon("trash", T("Einladung zurückziehen", "Withdraw the invitation"), () => _ = RevokeAsync(invitation)) } };
        return new Border { Padding = new Thickness(10, 5), Child = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { words, buttons.Cell(0, 1) } } };
    }

    private async Task RevokeAsync(Invitation invitation)
    {
        if (!await ConfirmDialog.AskAsync(Window, T("Einladung zurückziehen?", "Withdraw the invitation?"), T("Der Link geht dann nicht mehr.", "The link stops working."), T("Zurückziehen", "Withdraw"), isDestructive: true)) return;
        // The link that was just made may be this one.
        if (await TryAsync(() => Study.RevokeAsync(_group.Id, invitation.Id, Left))) Ask();
        await LoadAsync();
    }
}

/// <summary>An invitation somebody was sent: first who invites to what, then the yes.</summary>
internal sealed class JoinPage : Page
{
    private readonly TextBox _link = new() { Watermark = "https://…/Join/…" };
    private readonly Action _back;

    public JoinPage(MainWindow window, Action back) : base(window, T("Einladung annehmen", "Accept an invitation"))
    {
        _back = back;
        Ask();
        AttachedToVisualTree += (_, _) => Ui.Post(() => _link.Focus());
    }

    private void Ask()
    {
        Guid key = default;
        InvitationLook? look = null;
        Frame.Body = MatPage.FormBody(Fields.Add("link", T("Der Link, den du bekommen hast", "The link you were sent"), _link), 560);
        Frame.SetFooter(MatPage.FormActions(Save(async () =>
        {
            key = Core.Business.Study.KeyOf(_link.Text ?? "") ?? throw new FormException("link", T("Das ist kein Einladungslink.", "This is not an invitation link."));
            try { look = await Study.LookAsync(key, Left); }
            catch (Core.Server.StudyException exception) when (exception.IsMissing) { throw new FormException("link", T("Diese Einladung gilt nicht mehr. Bitte um einen neuen Link.", "This invitation is no longer valid. Ask for a new link.")); }
        }, () => Show(key, look!), T("Weiter", "Continue"), "arrow-right"), Back(_back)));
    }

    private void Show(Guid key, InvitationLook look)
    {
        var name = Ui.Text(look.GroupName, "MatText.SectionTitle");
        var text = look.AlreadyMember ? T("Du bist schon in dieser Gruppe.", "You are in this group already.") : look.InvitedBy is { Length: > 0 } by ? F("{0} lädt dich in diese Gruppe ein.", "{0} invites you to this group.", by) : T("Du bist in diese Gruppe eingeladen.", "You are invited to this group.");
        var words = new StackPanel { Margin = new Thickness(14, 0, 0, 0), Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { name, Ui.Text(text, "MatText.Muted") } };
        var card = Ui.Card(new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Children = { People.Round(look.GroupName[..1].ToUpper(Culture), Study.Colors[0], 44), words.Cell(0, 1) } });
        card.VerticalAlignment = VerticalAlignment.Top;
        Frame.Body = MatPage.FormBody(card, 560);
        void ToGroup() => Window.Open(Place.Groups, () => new GroupPage(Window, look.Group, () => Window.Go(Place.Groups)));
        Frame.SetFooter(new MatActionBar { Children = { look.AlreadyMember ? Ui.Button("users", T("Gruppe öffnen", "Open the group"), ToGroup, isPrimary: true) : Save(() => Study.JoinAsync(key, Left), ToGroup, T("Beitreten", "Join")), Back(Ask) } });
    }
}

/// <summary>The week of somebody of a group.</summary>
internal sealed class MemberTimetablePage : Page
{
    private readonly ScrollViewer _scroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    private readonly Group _group;
    private readonly Member _member;
    private DateOnly _monday = ThisWeek;

    public MemberTimetablePage(MainWindow window, Group group, Member member, Action back) : base(window, F("Stundenplan von {0}", "{0}’s timetable", member.Name))
    {
        (_group, _member) = (group, member);
        Frame.SetToolbar(new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 6,
            Children = { Ui.Icon("chevron-left", T("Vorherige Woche", "Previous week"), () => Turn(_monday.AddDays(-7))), Ui.Button("calendar-today", T("Heute", "Today"), () => Turn(ThisWeek)), Ui.Icon("chevron-right", T("Nächste Woche", "Next week"), () => Turn(_monday.AddDays(7))) }
        });
        Frame.Body = _scroll;
        Frame.SetFooter(new MatActionBar { Children = { Back(back) } });
    }

    /// <summary>At the weekend the next one.</summary>
    private static DateOnly ThisWeek => Words.Monday(Words.Today.AddDays(2));

    private void Turn(DateOnly monday)
    {
        _monday = monday;
        _ = LoadAsync();
    }

    public override Task LoadAsync()
    {
        var monday = _monday;
        Frame.Subtitle = $"{Words.Brief(monday)} – {Words.Brief(monday.AddDays(6))}";
        return ShowAsync(Study.TimetableOf(_group.Id, _member.Id, monday, monday.AddDays(6)), days => { if (monday == _monday) Show(days); });
    }

    private void Show(List<PlanDay> days)
    {
        if (days.TrueForAll(day => day.Lessons.Count == 0 && day.Free is null))
        {
            _scroll.Content = new MatEmptyState("grid", T("Keine Stunden in dieser Woche", "No lessons in this week"), F("{0} hat in dieser Woche nichts eingetragen.", "{0} has nothing in this week.", _member.Name));
            return;
        }
        var week = new CardGrid(150, 12, allowed: [7, 6, 5, 3, 2, 1]) { Margin = new Thickness(0, 0, 16, 8) };
        week.Children.AddRange(days.Where(day => day.Lessons.Count > 0 || day.Date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)).Select(Day));
        _scroll.Content = week;
    }

    private static StackPanel Day(PlanDay day)
    {
        var name = Ui.Text(Words.ShortDay(day.Date), wraps: false).Use(TextBlock.ForegroundProperty, day.Date == Words.Today ? "Mat.AccentText" : "Mat.Text");
        (name.FontWeight, name.Margin) = (FontWeight.SemiBold, new Thickness(4, 0, 0, 4));
        var column = new StackPanel { Spacing = 6, Children = { name } };
        if (day.Free is { } free) column.Children.Add(Ui.Row(Ui.Glyph("sun", "Mat.AccentText", 18), free, ""));
        column.Children.AddRange(day.Lessons.Select(Lesson));
        return column;
    }

    private static Border Lesson(Slot slot)
    {
        var name = Ui.Text(slot.Subject.Name, wraps: false).Use(TextBlock.ForegroundProperty, slot.TakesPlace ? "Mat.Text" : "Mat.TextFaint");
        name.FontWeight = FontWeight.SemiBold;
        if (!slot.TakesPlace) name.TextDecorations = TextDecorations.Strikethrough;
        var words = new StackPanel { Margin = new Thickness(10, 7), Spacing = 1, Children = { name, Ui.Text(Words.Times(slot.Start, slot.End), "MatText.Muted", wraps: false) } };
        if (slot.Room is { Length: > 0 } room) words.Children.Add(Ui.Text(room, "MatText.Muted", wraps: false));
        return new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Background = Ui.Colour(slot.Subject.Color, 0.18), Child = new Grid { ColumnDefinitions = new ColumnDefinitions("4,*"), Children = { new Border { Background = Ui.Colour(slot.Subject.Color) }, words.Cell(0, 1) } } };
    }
}
