using Avalonia.Controls;
using Avalonia.VisualTree;
using MatStudyDesktop.Core.Business;
using MatStudyDesktop.Pages;

namespace MatStudyDesktop.Tests;

/// <summary>What belongs to no area: the menu, the connection, settings, About.</summary>
public sealed class WindowTests : WindowTest
{
    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Settings_and_about_open_and_nothing_is_cut_off(string language) => Run(language, async (_, _, window) =>
    {
        Assert.IsType<TodayPage>(window.Current);
        window.Go(Place.Settings);
        foreach (var tab in Enum.GetValues<SettingsTab>())
        {
            Assert.IsType<SettingsPage>(window.Current).Choose(tab);
            await Shot(window, "90-settings-" + tab.ToString().ToLowerInvariant());
        }
        window.Go(Place.About);
        await Shot(window, "91-about");
        Narrow(window);
        await Shot(window, "92-narrow-about");
    });

    [Fact]
    public Task The_menu_has_the_words_of_a_university_and_only_what_the_server_can_do() => Run("de", async (place, app, window) =>
    {
        List<string> Menu() => [.. window.GetVisualDescendants().OfType<MatDesktop.MatNavItem>().Where(item => item.IsEffectivelyVisible).Select(item => item.Label)];
        await Until(() => Menu().Contains("Module"));
        Assert.Contains("Prüfungen", Menu());
        Assert.Contains("Karteikarten", Menu());
        Assert.Equal("Wintersemester", window.Said[0]);
        place.Server.Cannot("cards");
        await app.Study.RefreshAsync();
        await Until(() => !Menu().Contains("Karteikarten"));
    }, isStudent: true);

    [Fact]
    public Task Without_a_connection_it_is_said_and_who_is_signed_out_signs_in_again() => Run("de", async (place, app, window) =>
    {
        place.Server.IsAway = true;
        await Assert.ThrowsAsync<HttpRequestException>(() => app.Study.RefreshAsync());
        await Until(() => Texts(window).Any(text => text?.StartsWith("Keine Verbindung zu MatStudy.", StringComparison.Ordinal) == true));
        await Shot(window, "93-away");
        place.Server.IsAway = false;
        await app.Study.RefreshAsync();
        await Until(() => Texts(window).All(text => text?.StartsWith("Keine Verbindung", StringComparison.Ordinal) != true));
        place.Server.IsSignedOut = true;
        await Assert.ThrowsAsync<Core.Server.StudyException>(() => app.Study.RefreshAsync());
        await Until(() => window.Current is ConnectPage);
        await Shot(window, "94-signed-out");
    });

    [Fact]
    public Task A_form_survives_another_term_from_elsewhere_and_goes_when_somebody_chooses_one() => Run("de", async (place, app, window) =>
    {
        var first = app.Study.Term!.Id;
        var terms = place.Server.Rows("terms");
        window.Open(Place.Subjects, () => new TermsPage(window, () => window.Go(Place.Subjects)));
        await PressAsync(window, "Neues Halbjahr");
        await PressAsync(window, "Speichern");
        await Until(() => app.Study.Me!.Terms.Count == 2);
        window.Open(Place.Subjects, () => new SubjectForm(window, null, () => window.Go(Place.Subjects)));
        await HasAsync(window, "Name");
        FormBox(window, "Name").Text = "Kunst";

        var second = terms.Find(term => term.Id("id") != first)!.Id("id")!.Value;
        place.Server.Me["term"] = second;
        await app.Study.RefreshAsync();
        await Until(() => window.Said[0] == "2. Halbjahr 2026/27");
        Assert.Equal("Kunst", FormBox(window, "Name").Text);
        await PressAsync(window, "Speichern");
        await Until(() => place.Server.Rows("subjects").Exists(row => row.Text("name") == "Kunst"));
        Assert.Equal(first, place.Server.Rows("subjects").Find(row => row.Text("name") == "Kunst")!.Id("term"));

        await Until(() => window.Current is SubjectsPage);
        window.Open(Place.Subjects, () => new SubjectForm(window, null, () => window.Go(Place.Subjects)));
        await HasAsync(window, "Name");
        var switcher = window.GetVisualDescendants().OfType<TermSwitcher>().Single();
        switcher.Flyout!.ShowAt(switcher);
        var entry = ((MatDesktop.MatFreshMenu)switcher.Flyout).Entries.OfType<MenuItem>().First(item => item.Header is string name && name.StartsWith("1. Halbjahr 9b", StringComparison.Ordinal));
        entry.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        await Until(() => window.Current is SubjectsPage && window.Said[0] == "1. Halbjahr 9b");
    });

    [Fact]
    public void The_days_of_the_pages_begin_anew_with_the_next_day()
    {
        try
        {
            Words.Fixed = FakeStudy.Moment;
            var memory = new Memory { TimetableDay = FakeStudy.Today.AddDays(14), CalendarDay = FakeStudy.Today.AddDays(40) };
            Assert.Equal(FakeStudy.Today.AddDays(14), memory.TimetableDay);
            Words.Fixed = FakeStudy.Moment.AddDays(3);
            Assert.Equal((FakeStudy.Today.AddDays(3), FakeStudy.Today.AddDays(3)), (memory.TimetableDay, memory.CalendarDay));
        }
        finally { Words.Fixed = FakeStudy.Moment; }
    }

    [Fact]
    public Task With_a_server_that_does_not_answer_there_is_a_way_back_and_what_is_known() => Run("de", async (place, app, window) =>
    {
        window.Open(Place.Homework, () => new HomeworkForm(window, null, () => { }));
        await Until(() => Boxes(window).Count() > 2);
        var silence = new TaskCompletionSource();
        place.Server.Silence = silence.Task;
        foreach (var make in new Func<Page>[] { () => new EventPage(window, FakeStudy.Today, () => window.Go(Place.Calendar)), () => new DeckPage(window, 2, () => window.Go(Place.Calendar)), () => new LearnPage(window, null, () => window.Go(Place.Calendar)) })
        {
            window.Open(Place.Calendar, make);
            await PressAsync(window, "Zurück");
            await Until(() => window.Current is CalendarPage);
        }

        place.Server.IsAway = true;
        silence.SetResult();
        await Assert.ThrowsAsync<HttpRequestException>(() => app.Study.RefreshAsync());
        place.Server.Silence = new TaskCompletionSource().Task;
        window.Open(Place.Homework, () => new HomeworkForm(window, null, () => { }));
        await Until(() => Boxes(window).Count() > 2);
    });

    [Fact]
    public Task Cards_that_were_not_sent_are_named_before_the_disconnecting() => Run("de", async (place, app, window) =>
    {
        await app.Study.AskAsync(app.Study.Learn());
        place.Server.On("POST", "learn/answers", _ => FakeStudy.Invalid("answers", "Heute nicht."));
        app.Study.Answer(app.Study.KeptRound()!, 3);
        window.ShowSettings(SettingsTab.Connections);
        await PressAsync(window, "Trennen");
        await Until(() => window.OwnedWindows.Count == 1);
        await Says(window.OwnedWindows[0], "Noch nicht gesendete Antworten zu Karteikarten: 1. Sie gehen verloren.");
        await Shot(window.OwnedWindows[0], "96-disconnect");
        await PressAsync(window.OwnedWindows[0], "Trennen");
        await Until(() => !app.IsConnected);
    });

    [Theory]
    [InlineData("de"), InlineData("en")]
    public Task Reminders_that_are_off_everywhere_are_switched_on_in_the_settings(string language) => Run(language, async (_, app, window) =>
    {
        window.ShowSettings(SettingsTab.Notifications);
        await Says(window, language == "de" ? "Erinnerungen sind ausgeschaltet" : "Reminders are off");
        await Shot(window, "97-reminders-off");
        (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
        await Shot(window, "97-narrow-reminders-off");
        await PressAsync(window, language == "de" ? "Einschalten" : "Turn on");
        await Until(() => app.Study.Me!.Notifications.Reminders);
        await Until(() => !Texts(window).Contains(language == "de" ? "Erinnerungen sind ausgeschaltet" : "Reminders are off"));
    }, before: server => server.Me["notifications"]!["reminders"] = false);

    /// <summary>A notification cuts off what does not fit into it, without a sign.</summary>
    [Fact]
    public Task A_full_evening_fits_into_its_notification() => Run("de", async (place, app, _) =>
    {
        place.Time.Now = place.Time.Now.AddHours(8);
        var note = (await new Reminders(app, () => true).LookAsync()).Single(one => one.Place == NotePlace.Today);
        Assert.Equal(6, note.Text.Split('\n').Length);
        var shown = new MatDesktop.MatNotification(note.Title, note.Text, isWarning: false, null);
        shown.Show();
        await Shot(shown, "98-evening");
        Assert.InRange(shown.BodyText.TextLayout.Height, 1, shown.BodyText.MaxHeight);
        shown.Close();
    }, before: server =>
    {
        server.Me["notifications"]!["cards"] = true;
        var (homework, exam) = (server.Rows("homework").First(row => row["shared"] is null), server.Rows("exams")[0]);
        server.Tables["homework"] = [.. Enumerable.Range(1, 5).Select(number =>
        {
            var row = homework.DeepClone().AsObject();
            (row["id"], row["text"], row["due"], row["dueTime"], row["done"]) = (900 + number, $"Im Workbook die Aufgaben auf Seite {number} schriftlich", "2027-01-15", null, false);
            return row;
        })];
        (exam["title"], exam["registerBy"], exam["registered"]) = ("Mündliche Nachprüfung Mathematik", "2027-01-17", false);
    });

    [Fact]
    public Task Who_has_not_started_yet_begins_with_the_start() => Run("de", async (_, _, window) =>
    {
        await Until(() => window.Current is StartPage);
        await Shot(window, "02-start");
    }, before: server => server.NotStarted());

    [Fact]
    public async Task An_error_right_after_the_sign_in_is_said_and_can_be_tried_again()
    {
        using var place = new TestPlace();
        using var session = new TestSession();
        Assert.True(await session.Dispatch(async () =>
        {
            Prepare("de");
            using (var before = await place.ConnectAsync())
            {
                await before.Study.StopAsync();
                before.Kept.Clear();
            }
            var isBroken = true;
            place.Server.On("GET", "me", _ => isBroken ? FakeStudy.Problem(System.Net.HttpStatusCode.InternalServerError, "error", "Das hat nicht geklappt.") : FakeStudy.Json(place.Server.MyAnswer()));
            using var app = place.Start();
            app.Study.Start();
            var window = new MainWindow(app);
            window.Show();
            await Says(window, "MatStudy meldet einen Fehler", "Das hat nicht geklappt.");
            await Shot(window, "04-error");
            isBroken = false;
            await PressAsync(window, "Noch einmal versuchen");
            await Until(() => window.Current is TodayPage);
            window.Close();
            await app.Study.StopAsync();
            return true;
        }, CancellationToken.None));
    }

    [Fact]
    public async Task The_first_start_connects_with_the_browser()
    {
        using var place = new TestPlace();
        using var session = new TestSession();
        Assert.True(await session.Dispatch(async () =>
        {
            Prepare("de");
            using var app = place.Start();
            app.Study.Start();
            var window = new MainWindow(app);
            window.Show();
            var page = Assert.IsType<ConnectPage>(window.Current);
            await Shot(window, "00-connect");
            string? opened = null;
            ConnectPage.OpenBrowser = address => opened = address;
            Assert.Empty(page.Address);
            page.Address = "study.example.com";
            page.Connect();
            await Until(() => opened is not null);
            Assert.Equal(FakeStudy.Address + "/Account/Apps/Link?code=KRTM-4821", opened);
            await Says(window, "KRTM-4821");
            await Shot(window, "01-code");
            place.Server.Confirm();
            await Until(() => window.Current is TodayPage);
            await Until(() => window.Said.SequenceEqual(["1. Halbjahr 9b", "study.example.com"]));
            if (OperatingSystem.IsWindows())
            {
                var setup = Setup.SetupWindow.Create(MatDesktop.MatSetupMode.Setup, @"C:\Users\Anna\AppData\Local\Programs\MatStudy", null, _ => Task.CompletedTask);
                setup.Show();
                await Shot(setup, "03-setup");
                setup.Close();
            }
            window.Close();
            await app.Study.StopAsync();
            return true;
        }, CancellationToken.None));
    }
}
