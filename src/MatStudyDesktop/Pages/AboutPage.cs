using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using MatStudyDesktop.Core.Business;
using MatDesktop;

namespace MatStudyDesktop.Pages;

/// <summary>Reached through the version at the foot of the menu, as in the other programs.</summary>
internal sealed class AboutPage : Page
{
    public const string Repository = "https://github.com/Real-TTX/MatStudyDesktop";
    private readonly TextBlock _update = Ui.Text("", "MatText.Muted");

    public AboutPage(MainWindow window) : base(window, T("Über MatStudy", "About MatStudy"))
    {
        var mark = Ui.WordMark().Use(TextBlock.FontSizeProperty, "Mat.FontSize2xl");
        mark.HorizontalAlignment = HorizontalAlignment.Left;
        var what = Ui.Text(T("MatStudy Desktop für Windows, macOS und Linux", "MatStudy Desktop for Windows, macOS and Linux"));
        what.FontWeight = Avalonia.Media.FontWeight.SemiBold;
        var head = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 18,
            Children =
            {
                new Image { Source = Ui.Logo, Width = 88, Height = 88 },
                new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4, Children = { mark, what, new SelectableTextBlock { Text = MatVersion.Format(App.Version, App.Channel) } } }
            }
        };
        var toUpdates = Ui.Button("download", "Updates", () => window.ShowSettings(SettingsTab.Updates)).Docked(Dock.Right);
        var updates = new Border { Padding = new Thickness(14, 12), Child = new DockPanel { Children = { toUpdates, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _update } } } } }
            .Use(Border.BackgroundProperty, "Mat.Surface2").Use(Border.CornerRadiusProperty, "Mat.RadiusLg");
        var facts = new MatFacts
        {
            LabelWidth = 110,
            Facts =
            [
                new MatFact("System", $"{RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture}), .NET {Environment.Version}"),
                new MatFact("Computer", MatStudyApp.ComputerName),
                new MatFact(T("Daten", "Data"), window.Core.Paths.DataFolder)
            ]
        };
        var card = Ui.Card(new StackPanel
        {
            Spacing = 18,
            Children =
            {
                head, updates, Ui.Text(T("Stundenplan, Hausaufgaben, Noten und Karteikarten für Schule und Studium.", "Timetable, homework, grades and flashcards for school and university.")), facts,
                Ui.Text(T("© Matthias Schmoldt. Gestaltung und Symbole: MatDesign (Symbole: Lucide, ISC-Lizenz). Avalonia, SkiaSharp und .NET (MIT).",
                    "© Matthias Schmoldt. Design and icons: MatDesign (icons: Lucide, ISC license). Avalonia, SkiaSharp and .NET (MIT)."), "MatText.Faint")
            }
        }, 24);
        card.VerticalAlignment = VerticalAlignment.Top;
        Frame.Body = MatPage.FormBody(card, 680);
        Frame.SetFooter(new MatActionBar { Children = { Ui.Button("external", T("Projekt auf GitHub", "Project on GitHub"), () => Ui.OpenExternal(Repository)), Ui.Button("back", T("Zurück", "Back"), () => window.Go(Place.Today)) } });
    }

    public override void Refresh() => _update.Text = SettingsPage.UpdateWords(Window.Updater);
}
