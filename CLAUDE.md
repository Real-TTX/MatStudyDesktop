# CLAUDE.md

Guidance for working in this repository. Keep it in sync with the code.

## What this is

**MatStudy for Windows, macOS and Linux**: the timetable, homework, exams, grades, flashcards, calendar and groups of a [MatStudy](https://github.com/Real-TTX/MatStudy) server in a native window. It has no data of its own.
The name people see is **MatStudy**; "Desktop" appears only in About and in the name of the repository. Bundle `info.schmoldt.matstudy.desktop`, device client `matstudy-desktop`, accent `#2f3a8f`.

Stack: .NET 10, C#, **Avalonia 11.3** without XAML, with **MatDesktop** (`src/MatStudyDesktop/MatDesktop` and `src/MatStudyDesktop.Core/MatDesktop`, copies from MatDesign: never edit), SkiaSharp 2.88.
The interface is `/api/apps/v1` (MatStudy: `docs/APP-API.md`); a change of it begins there. In MatCloud (`StudyHost.Cloud`) the same calls are at `/api/v1/study` and the sign-in is
MatCloud's own; `StudyClient` is the only place that knows the difference. `ConnectPage.OffersCloud` shows MatCloud once it has MatStudy. The live tests take both (`MATSTUDY_HOST=cloud`).

## Build, run, test

- **Build:** `dotnet build src/MatStudyDesktop`. Expected: 0 warnings. On Windows the framework is `net10.0-windows…`, elsewhere `net10.0` (`DesktopTargetFramework`).
- **Run:** `dotnet run --project src/MatStudyDesktop`, with `MATSTUDY_DATA_DIR=<folder>` beside an installed MatStudy.
- **Tests:** `dotnet test tests/MatStudyDesktop.Tests --blame-hang-timeout 3m`, one area with `--filter FullyQualifiedName~Cards`. They run against `FakeStudy`, a small MatStudy in memory; its moment is
  Thursday 2027-01-14, 9:20, its people Anna (a pupil) and Lena (a student, `isStudent: true`).
  - `WindowTests` and the tests of the areas (`<Area>Tests`, base `WindowTest`) open every page in German and English, wide and narrow, and fail for a cut-off button or a word that does not fit.
    `MATSTUDY_SHOTS=<folder>` keeps a picture of every page, `MATSTUDY_SHOTS_THEME=dark` dark ones: look at them after a change of a page. The pictures of the README (`docs/images`) come from there.
  - `<Area>LiveTests` (base `LiveTest`) do everything the program can do against a real TEST MatStudy (`MATSTUDY_SERVER`, `MATSTUDY_TOKEN`, `MATSTUDY_OTHER_TOKEN` and `MATSTUDY_STUDENT_TOKEN` for Lena: without all four they are skipped; tokens from `scripts/test-token.mjs <url> matstudy-desktop`
    of MatStudy). Run them after every change of the interface: the fake only answers what we think a server says.
- **Setup:** `scripts/check-setup.ps1 <MatStudySetup.exe>` installs and removes for real: only in the CI.

## Map

```
src/MatStudyDesktop.Core    no window
  Business/        MatStudyApp (what one running program shares, connect, disconnect), Study (the connection, live) with its calls in Study.<Area>.cs, Reminders, Updates, Installation, Autostart, LinuxApp, LauncherLink,
                   UsualTerm (the term the start proposes)
  Learning/        which card comes next and when it comes again, worked out here as the server does it; answers.json keeps the answers it has not taken yet
  Server/          StudyClient (the requests, the sign-in of a device, the line for changes)
  Models/          Records (the answers), Inputs (what forms send), Rule (a series), AppSettings
  Infrastructure/  AppPaths, KeptAnswers (every answer as a file for the next start and for the time without a server), TokenStore, JsonFile, FileLog
  Platform/        ShellLink (shortcuts of Windows), Session (is the screen locked)
src/MatStudyDesktop
  Program, App (one instance, setup, end), MainWindow (menu, terms, which page), Memory (days and filters while the window is open), MacDock, TrayIcon (reminders), Updater, Words (days, times, the words of a school or a university), Ui (short ways to a control)
  Controls/        Rows (lessons, homework, exams, events as lines), Fields (dates, series, choices), People, Panels (CardGrid, SideBySide, FittingLines), MonthGrid, WeekGrid, PhotoView, PhotoField
  Dialogs/, Setup/ the question before something is lost; the setup of Windows
  Pages/           one or a few files per area; Page is the base of all, WorkPage of homework and exams, LessonFormPage of the lesson forms
tests/MatStudyDesktop.Tests  FakeStudy with its answers in FakeStudy.<Area>.cs, Data/ (recorded from a real test server)
```

## Rules

- **Pages ask `Study`, never `StudyClient`** and know nothing of HTTP. `Page` shows the kept answer first and the new one when it comes (`ShowAsync`).
- **One way in `Page` for what every page does**: `Scroll` shows a body and stays where it was, `OnceAsync` fills a form once, `Foot` gives Back from the constructor on, `Begin` puts the keyboard into a
  field, `Save`, `Delete`, `Asking` and `Unshare` are its buttons. What is checked off or switched at once is sent without `Left`, which ends with the page.
- **The server decides who may do what, and it calculates.** `CanEdit`, `IsAdmin`, `CanShare` hide the buttons; a refusal comes with a sentence that is shown as it is, at its field if it names one.
  Averages are shown as they come, never worked out or rounded here. Only the next card is worked out here (`Learning/`, a copy of MatStudy's own).
- **What a server cannot do is not shown** (`Study.Has`). A word it uses that this program does not know is no error (`StudyClient.WordConverter`).
- **School or university:** `Words.Pick(school, university)` wherever the words differ.
- **Days are `DateOnly`, times `TimeOnly`**, never a moment: a lesson at 8:00 stays there in every zone. An unknown part of a series is shown and not changed.
- **A list page and a page of its own to edit**, no inline editing. Footer of a form: `MatPage.FormActions(save, back, delete)`. Only checking off happens in place.
- **The title bar is 68 px**, from MatDesktop. The ways through weeks and months stand in the toolbar below the title, or a narrow window has no room for the title.
- **Colours** only from MatDesktop (`Use(...)`), except those of subjects and groups, which come from the server. Something on or off is a `Chip`, never a bare `ToggleButton`.
- **Texts** as pairs `T("Deutsch", "English")`, `F(...)` with values; the words of the web app (`MatStudy.Web/Resources/Texts`). One short sentence that says what to do.
- **The token** lies in `TokenStore` only (DPAPI, keychain, keyring), never in the settings, a log or an argument.
- **Notifications** only for what the person did not cause, and never with a grade in it.
- **Git**: commit under the user's name only, never a Claude/Anthropic co-author trailer or a "generated with" line. A push to `main` publishes, `dev` only builds.
