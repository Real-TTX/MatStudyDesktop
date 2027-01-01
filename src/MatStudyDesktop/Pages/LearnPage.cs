using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>One card after the other, with four answers.</summary>
internal sealed class LearnPage : Page
{
    public LearnPage(MainWindow window, Deck? deck, Action back) : base(window, T("Lernen", "Learn")) { }
}
