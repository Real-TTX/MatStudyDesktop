using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using MatDesktop;

namespace MatStudyDesktop.Dialogs;

/// <summary>One question with two answers. Enter and Escape both leave everything as it is when the question is about losing something.</summary>
internal sealed class ConfirmDialog : MatWindow
{
    private ConfirmDialog(string title, string message, string confirm, bool isDestructive, string? cancel)
    {
        (Title, Width, SizeToContent, CanResize, ShowInTaskbar) = (title, 440, SizeToContent.Height, false, false);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var yes = new Button { Content = confirm, IsDefault = !isDestructive, Theme = Ui.Theme(isDestructive ? "MatButton.Danger" : "MatButton.Primary") };
        var no = new Button { Content = cancel ?? T("Abbrechen", "Cancel"), IsCancel = true, IsDefault = isDestructive };
        yes.Click += (_, _) => Close(true);
        no.Click += (_, _) => Close(false);
        Content = new StackPanel
        {
            Margin = new Thickness(24, 22), Spacing = 12,
            Children = { Ui.Text(title, "MatText.SectionTitle"), Ui.Text(message), new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0), Children = { no, yes } } }
        };
    }

    /// <param name="cancel">The words of the other answer, where “Cancel” would not say what happens.</param>
    public static async Task<bool> AskAsync(Window owner, string title, string message, string confirm, bool isDestructive = false, string? cancel = null) =>
        await new ConfirmDialog(title, message, confirm, isDestructive, cancel).ShowDialog<bool?>(owner) == true;
}
