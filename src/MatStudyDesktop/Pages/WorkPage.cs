using Avalonia;
using Avalonia.Controls;
using MatDesktop;
using MatStudyDesktop.Controls;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Models;

namespace MatStudyDesktop.Pages;

/// <summary>What the pages of homework and those of exams have in common: the filter for a subject, the field for it, sharing.</summary>
internal abstract class WorkPage(MainWindow window, string title) : Page(window, title)
{
    /// <summary>The subjects of the term that runs: what is entered now belongs to them.</summary>
    protected Question<List<Subject>> Subjects => Study.Subjects(Study.Running?.Id);

    protected static string AllSubjects => Words.Pick(T("Alle Fächer", "All subjects"), T("Alle Module", "All modules"));

    /// <summary>A choice in the toolbar; it is there once the subjects are known.</summary>
    protected Task ShowFilterAsync(ContentControl place, Func<long?> chosen, Action<long?> choose) => ShowAsync(Subjects, subjects =>
    {
        place.IsVisible = subjects.Count > 0;
        var choice = Controls.Choices.Subject(subjects, chosen(), AllSubjects);
        choice.MinHeight = MatTokens.Size.ControlH;
        choice.SelectionChanged += (_, _) => choose(choice.Chosen);
        place.Content = choice;
    });

    /// <summary>A reload shows the last answer first; after a change only the present one is right.</summary>
    protected Task AskAsync<T>(Question<T> question, Action<T> show, bool isAnew) where T : class => isAnew ? TryAsync(async () => show(await Study.AskAsync(question, Left)), isAsking: true) : ShowAsync(question, show);

    /// <summary>A page that scrolls. The margin is that of the content: the scroll viewer measures it without its own padding, and what is as wide as it is measured would lie below the scroll bar.</summary>
    protected static ScrollViewer Wide(Control content, double most = 1180)
    {
        var body = MatPage.FormBody(content, most);
        (body.Padding, content.Margin) = (default, new Thickness(0, 0, 16, 0));
        return body;
    }

    /// <param name="own">The subject of the entry; one of an earlier term stays in the list.</param>
    protected static Choice<long?> SubjectChoice(IReadOnlyList<Subject> subjects, SubjectName? own, long? chosen)
    {
        List<(long?, string)> entries = [(null, T("Ohne", "None")), .. subjects.Select(subject => ((long?)subject.Id, subject.Name))];
        if (own?.Id is { } id && subjects.All(subject => subject.Id != id)) entries.Add((id, own.Name));
        return new Choice<long?>(Words.Subject, entries, chosen);
    }

    /// <summary>With whom something is shared; a new entry follows the group of its subject until somebody chooses.</summary>
    /// <returns>null without a group.</returns>
    protected Choice<long?>? ShareChoice(IReadOnlyList<Subject> subjects, SharedBy? shared, bool isNew, Choice<long?> subject)
    {
        if (Study.ShareGroups.Count == 0 && shared is null) return null;
        long? Proposed() => isNew && subjects.FirstOrDefault(one => one.Id == subject.Chosen)?.Group is { } group && Study.ShareGroups.Any(one => one.Id == group) ? group : null;
        var choice = Controls.Choices.Group(Study, shared?.Group ?? Proposed());
        var (isProposing, isChosen) = (false, !isNew);
        choice.SelectionChanged += (_, _) => isChosen |= !isProposing;
        subject.SelectionChanged += (_, _) =>
        {
            if (isChosen) return;
            isProposing = true;
            choice.Choose(Proposed());
            isProposing = false;
        };
        return choice;
    }

    /// <summary>A card with the facts there are; they have room above and below of their own.</summary>
    protected static Border Facts(IEnumerable<MatFact?> facts)
    {
        var card = Ui.Card(new MatFacts { LabelWidth = 110, Facts = [.. facts.OfType<MatFact>()] });
        card.Padding = new Thickness(18, 4);
        return card;
    }

    protected static MatFact? SharedFact(SharedBy? shared) => shared is null ? null : new MatFact(T("Geteilt", "Shared"), shared.IsMe ? F("mit {0}", "with {0}", shared.GroupName) : F("von {0} ({1})", "by {0} ({1})", shared.Name, shared.GroupName));

    /// <summary>"Remove from the group" and "Hide", each only where the server allows it.</summary>
    protected IEnumerable<Button> ShareButtons(SharedBy? shared, bool canEdit, Func<Task> unshare, Func<Task> hide, Action back)
    {
        if (shared is not { } by) yield break;
        // One's own stays, that of somebody else is gone.
        if (by.CanUnshare) yield return Asking("users", T("Aus der Gruppe nehmen", "Remove from the group"), F("Aus „{0}“ nehmen? Wer es eingetragen hat, behält es.", "Remove this from “{0}”? Its author keeps it.", by.GroupName), T("Herausnehmen", "Remove"), unshare, canEdit ? () => _ = LoadAsync() : back);
        if (!canEdit) yield return Asking("eye-off", T("Ausblenden", "Hide"), T("Du siehst es dann nicht mehr. Für die anderen bleibt es.", "You do not see it any more. It stays for the others."), T("Ausblenden", "Hide"), hide, back);
    }

    private Button Asking(string icon, string text, string question, string confirm, Func<Task> work, Action then) => Ui.Button(icon, text, async () =>
    {
        if (await Dialogs.ConfirmDialog.AskAsync(Window, text + "?", question, confirm) && await TryAsync(work)) then();
    });

    protected static string DeleteQuestion(SharedBy? shared) => shared is null ? T("Das kann nicht rückgängig gemacht werden.", "This cannot be undone.") : F("Es ist dann auch für „{0}“ weg.", "It is gone for “{0}” too.", shared.GroupName);

    /// <summary>A time that was typed.</summary>
    protected static TimeOnly? TimeOf(TimeField field, string name) => field.IsValid ? field.Time : throw new FormException(name, T("Gib eine Uhrzeit ein, zum Beispiel 17:00.", "Enter a time, for example 17:00."));
}
