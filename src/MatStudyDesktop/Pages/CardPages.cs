using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>The decks and what is due today.</summary>
internal sealed class DecksPage : Page
{
    public DecksPage(MainWindow window) : base(window, T("Karteikarten", "Flashcards")) { }
}

/// <summary>A deck with its cards.</summary>
internal sealed class DeckPage : Page
{
    public DeckPage(MainWindow window, long id, Action back) : base(window, T("Karteikarten", "Flashcards")) { }
}

/// <summary>A deck that is new or changed.</summary>
internal sealed class DeckForm : Page
{
    public DeckForm(MainWindow window, Deck? item, Action back, long? subject = null, long? exam = null) : base(window, T("Stapel", "Deck")) { }
}

/// <summary>A card that is new or changed.</summary>
internal sealed class CardForm : Page
{
    public CardForm(MainWindow window, Deck deck, Card? item, Action back) : base(window, T("Karte", "Card")) { }
}

/// <summary>Many cards at once, one a line.</summary>
internal sealed class PastePage : Page
{
    public PastePage(MainWindow window, Deck deck, Action back) : base(window, T("Karten einfügen", "Paste cards")) { }
}

/// <summary>How many new cards a day, and how well they are to be known.</summary>
internal sealed class CardSettingsPage : Page
{
    public CardSettingsPage(MainWindow window, Action back) : base(window, T("Lernen", "Learning")) { }
}
