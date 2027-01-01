using System.Runtime.Versioning;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Core.Infrastructure;
using MatDesktop;

namespace MatStudyDesktop.Setup;

/// <summary>Install, update and remove in MatDesktop's setup window. The downloaded program is its own setup.</summary>
[SupportedOSPlatform("windows")]
internal static class SetupWindow
{
    public static MatSetupWindow Create(MatSetupMode mode, string folder, string? installed, Func<MatSetupRun, Task> work)
    {
        IReadOnlyList<MatSetupStep> steps = mode switch
        {
            MatSetupMode.Uninstall => [MatSetupStep.Uninstall(T("MatStudy wird von diesem Computer entfernt. Alles auf dem Server bleibt.", "MatStudy is removed from this computer. Everything on the server stays."))],
            MatSetupMode.Update => [MatSetupStep.Welcome(T("Ein laufendes MatStudy wird beendet und danach wieder gestartet.", "A running MatStudy is closed and started again afterwards."))],
            _ =>
            [
                MatSetupStep.Welcome(T("Stundenplan, Hausaufgaben, Noten und Karteikarten für Schule und Studium.", "Timetable, homework, grades and flashcards for school and university."), Ui.Text(F("Für dein Benutzerkonto, ohne Administratorrechte, nach\n{0}", "For your user account, without administrator rights, to\n{0}", folder), "MatText.Muted")),
                MatSetupStep.WithOptions(null,
                    MatSetupOption.Autostart(T("Im Infobereich, ohne Fenster. So kommen die Erinnerungen an.", "Next to the clock, without a window. That way the reminders arrive.")) with { IsOn = true },
                    MatSetupOption.DesktopShortcut(T("Im Startmenü steht MatStudy immer.", "MatStudy is always in the Start menu.")) with { IsOn = true })
            ]
        };
        return new MatSetupWindow(new MatSetup(App.ProductName, App.Version, App.Channel, mode, steps, work)
        {
            Logo = Ui.Logo, WordMark = Ui.WordMark(), InstalledVersion = installed,
            Finish = mode == MatSetupMode.Uninstall ? MatSetupStep.Finish(T("MatStudy wurde entfernt.", "MatStudy was removed."), offersStart: false) : MatSetupStep.Finish(T("MatStudy ist installiert. Als Nächstes verbindest du es mit eurem Server.", "MatStudy is installed. Next you connect it to your server.")),
            DeleteDataText = T("Auch die Verbindungen und die Einstellungen löschen", "Also delete the connections and the settings"),
            DeleteDataDescription = T("Alles auf dem Server bleibt.", "Everything on the server stays.")
        });
    }

    public static void Show(Installation installation, AppPaths paths, bool isUninstall, Action done)
    {
        var installed = installation.InstalledVersion;
        MatSetupWindow window = null!;
        window = Create(isUninstall ? MatSetupMode.Uninstall : installed is null ? MatSetupMode.Setup : MatSetupMode.Update, installation.ProgramFolder, installed, run => Task.Run(() =>
        {
            void Report(string step) => run.Progress.Report(new MatSetupReport(step, MatSetupStepState.Done));
            if (isUninstall) installation.Remove(run.DeleteData ? new MatStudyApp(paths, App.Version) : null, Report);
            else installation.Install(Environment.ProcessPath!, installed is null ? new InstallChoices(run.Options.GetValueOrDefault("shortcut"), run.Options.GetValueOrDefault("autostart")) : new InstallChoices(), Report);
        }));
        var isDone = false;
        void End()
        {
            if (isDone) return;
            isDone = true;
            if (window.StartNow) installation.StartInstalled();
            done();
        }
        window.Finished += (_, _) => End();
        window.Closed += (_, _) => End();
        window.Show();
        window.Activate();
    }
}
