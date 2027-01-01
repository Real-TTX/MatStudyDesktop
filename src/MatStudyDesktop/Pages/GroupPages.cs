using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>The groups of the person.</summary>
internal sealed class GroupsPage : Page
{
    public GroupsPage(MainWindow window) : base(window, T("Gruppen", "Groups")) { }
}

/// <summary>A group with its members.</summary>
internal sealed class GroupPage : Page
{
    public GroupPage(MainWindow window, long id, Action back) : base(window, T("Gruppe", "Group")) { }
}

/// <summary>A group that is new or changed.</summary>
internal sealed class GroupForm : Page
{
    public GroupForm(MainWindow window, Group? item, Action back) : base(window, T("Gruppe", "Group")) { }
}

/// <summary>The links that lead into a group.</summary>
internal sealed class InvitePage : Page
{
    public InvitePage(MainWindow window, Group group, Action back) : base(window, T("Einladen", "Invite")) { }
}

/// <summary>An invitation somebody was sent.</summary>
internal sealed class JoinPage : Page
{
    public JoinPage(MainWindow window, Action back) : base(window, T("Einladung annehmen", "Accept an invitation")) { }
}

/// <summary>The week of somebody of a group.</summary>
internal sealed class MemberTimetablePage : Page
{
    public MemberTimetablePage(MainWindow window, Group group, Member member, Action back) : base(window, F("Stundenplan von {0}", "{0}’s timetable", member.Name)) { }
}
