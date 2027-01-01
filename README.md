<p align="center"><img src="src/MatStudyDesktop/Assets/logo-256.png" alt="MatStudy" width="96"></p>

# MatStudy (Desktop)

[MatStudy](https://github.com/Real-TTX/MatStudy) für Windows, macOS und Linux: Stundenplan, Hausaufgaben, Arbeiten, Noten, Karteikarten und Kalender für Schule und Studium in einem eigenen Fenster, mit Erinnerungen auch dann, wenn es geschlossen ist. Es braucht ein MatStudy, mit dem es sich verbindet.

| | |
| --- | --- |
| ![Heute: Stunden, Hausaufgaben und Arbeiten](docs/images/today-light.png) | ![Stundenplan](docs/images/timetable-light.png) |
| ![Noten](docs/images/grades-light.png) | ![Karteikarten lernen, dunkel](docs/images/learn-dark.png) |

## Varianten

| | Repo |
| --- | --- |
| Web (Server, PWA) – das Haupt-Repo | [MatStudy](https://github.com/Real-TTX/MatStudy) |
| Windows, macOS, Linux | **MatStudyDesktop** (dieses Repo) |
| iOS, später Android | [MatStudyMobile](https://github.com/Real-TTX/MatStudyMobile) |

## Laden

[Neueste Version](https://github.com/Real-TTX/MatStudyDesktop/releases/tag/release-channel): unter Windows `MatStudySetup.exe`, auf dem Mac `MatStudy-macOS-arm64.dmg` (Apple Silicon) oder `MatStudy-macOS-x64.dmg` (Intel), unter Linux `MatStudy-linux-x64.tar.gz` mit `install.sh`. Die Mac-App ist noch nicht bei Apple beglaubigt; beim ersten Mal unter Systemeinstellungen › Datenschutz & Sicherheit „Dennoch öffnen“ wählen.

## Verbinden

Beim ersten Start die Adresse deines MatStudy eingeben. Der Browser öffnet sich, du meldest dich dort an und bestätigst den Code. Das Kennwort sieht das Programm nie; der Schlüssel dieses Computers liegt geschützt beim Betriebssystem und endet mit „Trennen“ oder am Server unter „Verbundene Apps“.

- **Live:** was jemand anderes ändert, erscheint sofort im offenen Fenster.
- **Ohne Verbindung** bleibt der letzte Stand lesbar, mit der Uhrzeit, von der er ist. Geändert wird nur mit Verbindung; Karteikarten lernst du auch ohne weiter, die Antworten gehen später hinaus.
- **Erinnerungen** kommen für Termine und für Aufgaben mit Uhrzeit, und einmal am Abend für das, was für morgen offen ist. Noten stehen nie darin. Das Schließen des Fensters beendet das Programm nicht; das geht über das Symbol neben der Uhr.

## Bauen und ausprobieren

```powershell
dotnet run --project src/MatStudyDesktop
```

Mit `MATSTUDY_DATA_DIR=<Ordner>` bleibt alles in einem eigenen Ordner, neben einem installierten MatStudy. Tests, Aufbau und Regeln stehen in [CLAUDE.md](CLAUDE.md).

Pakete: `dotnet publish src/MatStudyDesktop -c Release -r win-x64 -o publish`. `publish/MatStudyDesktop.exe` ist zugleich das Setup (`--quiet --start`, `--update`, `--uninstall --quiet` ohne Fragen). Auf dem Mac mit `-r osx-arm64` und danach `scripts/package-macos.sh`, für Linux `scripts/package-linux.sh`.

### Release

`.github/workflows/build.yml` baut, prüft und packt bei jedem Push. **Veröffentlicht wird nur von `main`**: Ein Push dorthin erneuert `release-channel` (dort sehen MatStudy und MatLauncher nach) und legt `v<Version>` an. Auf jedem anderen Branch bleiben die Pakete am Lauf der Actions hängen.
