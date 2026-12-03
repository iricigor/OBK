using OBK.App.Localization;
using OBK.Core;
using OBK.Core.Localization;
using OBK.Verification;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace OBK.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += UnexpectedError;
        if (e.Args.Length == 2 && e.Args[0] is "--screenshot" or "--marks-screenshot")
        {
            await CaptureDemoAsync(e.Args[1], e.Args[0] == "--marks-screenshot");
            return;
        }
        var smoke = e.Args.Contains("--smoke-test");
        var resultIndex = Array.IndexOf(e.Args, "--smoke-result");
        string? resultPath = resultIndex >= 0 && resultIndex + 1 < e.Args.Length ? e.Args[resultIndex + 1] : null;
        if (e.Args.Length != (smoke ? 1 : 0) + (resultPath is not null ? 2 : 0) || (resultIndex >= 0 && !smoke))
        {
            MessageBox.Show("Usage: OBK.exe [--smoke-test [--smoke-result path]]", "Invalid arguments");
            Shutdown(1);
            return;
        }
        if (!smoke)
        {
            try
            {
                var store = await Task.Run(() => new LocalStore());
                string? languageError = null;
                var osLanguage = System.Globalization.CultureInfo.CurrentUICulture.Name;
                var language = LanguageSettings.Detect(osLanguage);
                try
                {
                    language = await LanguageSettings.LoadAsync(
                        Path.Combine(Path.GetDirectoryName(store.Path)!, "language.json"), osLanguage);
                }
                catch (ObkException error) { languageError = error.Message; }
                LanguageSettings.Apply(language);
                AppStrings.Culture = LanguageSettings.Culture;
                var window = new MainWindow(store);
                MainWindow = window;
                window.Show();
                if (languageError is not null)
                {
                    await window.InitializeAsync();
                    window.ViewModel.ReportError(languageError);
                }
            }
            catch (ObkException error)
            {
                MessageBox.Show(error.Message, AppStrings.ErrorStartupTitle, MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
            return;
        }
        var directory = Path.Combine(Path.GetTempPath(), "obk-smoke-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = await Task.Run(() => new LocalStore(Path.Combine(directory, "smoke.sqlite3")));
            if (LocalStore.Decode<string>(LocalStore.Encode("installation-check")) != "installation-check")
                throw new ObkException("Windows protection round-trip failed.");
            var year = SchoolYear.Current();
            var folders = Folders.Empty();
            folders["received"].Add(new Message
            {
                Id = "installation-check", Title = "Installation check",
                Text = "<p>Offline content with <strong>formatting</strong>.</p><script>never execute</script>",
                SentDate = year.Start.ToString("O"), Read = false,
                Sender = JsonSerializer.SerializeToElement(new { Name = "Test School Office" }),
                Attachments = Enumerable.Range(1, 5).Select(i => new Attachment { Id = $"fixture-{i}", Name = $"offline-agenda-{i}.pdf" })
                    .Append(new Attachment { Id = "not-downloaded", Name = "not-downloaded.pdf" }).ToList()
            });
            folders["received"].Add(new Message
            {
                Id = "fixture-second", Title = "Offline reading, folders and attachments",
                Text = string.Concat(Enumerable.Range(1, 60).Select(i => $"<p>Synthetic offline content, paragraph {i}. No school is contacted.</p>")),
                SentDate = year.Start.AddDays(1).ToString("O"), Read = true,
                Sender = JsonSerializer.SerializeToElement(new { Name = "Test School Office" }), Attachments = []
            });
            store.SaveLogin("https://school.example", "installation-check", "", true,
                "Installation check pupil", "Installation check school");
            store.SaveLogin("https://school-previous.example", "previous-account", "unused", false,
                "Previous pupil", "Previous school");
            store.SaveLogin("https://school.example", "installation-check", "", true,
                "Installation check pupil", "Installation check school");
            store.SaveArchive("https://school.example", "installation-check", year, "Installation check school", folders);
            await Task.Run(async () =>
            {
                foreach (var attachment in folders["received"][0].Attachments.Take(5))
                {
                    using var source = new MemoryStream(new byte[459712]);
                    await store.SaveAttachmentAsync("https://school.example", "installation-check", attachment, source, expectedSize: 459712, contentType: "application/pdf");
                }
            });
            LanguageSettings.Apply("en");
            AppStrings.Culture = LanguageSettings.Culture;
            var window = new MainWindow(store, showLogin: false, enableUpdates: false);
            MainWindow = window;
            window.Show();
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
            {
                var exitCode = 0;
                try
                {
                    if (!window.IsVisible || window.ActualWidth <= 0) throw new ObkException("The offline window did not start.");
                    await window.InitializeAsync();
                    if (window.ViewModel.AccountLabel != "Installation check pupil")
                        throw new ObkException("The optional child name was not restored for the active account.");
                    await window.VerifyOfflineReaderAsync();
                    window.UpdateLayout();
                    if (resultPath is not null)
                    {
                        Capture(window, Path.ChangeExtension(resultPath, ".png"));
                        await window.ViewModel.Theme.ToggleAsync();
                        if (((SolidColorBrush)window.Background).Color != Color.FromRgb(32, 32, 32) ||
                            ((SolidColorBrush)window.ContentReader.Foreground).Color != Colors.White)
                            throw new ObkException("Theme resources did not update the live window and message text.");
                        await window.ViewModel.Theme.InitializeAsync();
                        if (!window.ViewModel.Theme.IsDark) throw new ObkException("The selected theme was not persisted.");
                        window.UpdateLayout();
                        Capture(window, Path.ChangeExtension(resultPath, ".dark.png"));
                        window.Width = 880;
                        window.Height = 620;
                        window.UpdateLayout();
                        Capture(window, Path.ChangeExtension(resultPath, ".small.png"));
                        window.ViewModel.ToggleNavigationCommand.Execute(null);
                        window.UpdateLayout();
                        if (Math.Abs(window.NavigationColumn.ActualWidth - 64) > 0.5)
                            throw new ObkException("Collapsing the sidebar did not switch to icon-only width.");
                        Capture(window, Path.ChangeExtension(resultPath, ".icons.png"));
                        window.ViewModel.ToggleNavigationCommand.Execute(null);
                        window.UpdateLayout();
                        if (window.NavigationColumn.ActualWidth < 140)
                            throw new ObkException("Expanding the sidebar did not restore its width.");
                        window.ViewModel.Grouping = ListGrouping.Date;
                        await window.ViewModel.FolderReady;
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        window.UpdateLayout();
                        var groupHeader = Descendants(window.Messages).OfType<System.Windows.Controls.Primitives.ToggleButton>()
                            .FirstOrDefault(t => t.Name == "GroupHeader") ?? throw new ObkException("Grouped messages have no group header.");
                        groupHeader.IsChecked = false;
                        window.UpdateLayout();
                        if (Descendants(window.Messages).OfType<System.Windows.Controls.ListBoxItem>().Any(i => i.IsVisible))
                            throw new ObkException("Collapsing a message group did not hide its messages.");
                        Capture(window, Path.ChangeExtension(resultPath, ".grouped.png"));
                        groupHeader.IsChecked = true;
                        window.ViewModel.Grouping = ListGrouping.None;
                        await window.ViewModel.FolderReady;
                        window.Width = 1280;
                        window.Height = 760;
                        window.ViewModel.OpenSettingsCommand.Execute(null);
                        window.UpdateLayout();
                        if (window.SettingsPage.Visibility != Visibility.Visible || window.Messages.IsVisible ||
                            window.AppearanceSection.IsExpanded || window.RefreshSection.IsExpanded ||
                            window.AccountsSection.IsExpanded || window.AboutSection.IsExpanded)
                            throw new ObkException("Settings did not open as a page with every section collapsed.");
                        Capture(window, Path.ChangeExtension(resultPath, ".settings.png"));
                        window.AppearanceSection.IsExpanded = true;
                        window.ViewModel.SetThemeCommand.Execute("Light");
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        if (window.ViewModel.Theme.IsDark || window.LightThemeButton.Tag is not true)
                            throw new ObkException("Choosing Light in Settings did not change the theme.");
                        window.UpdateLayout();
                        Capture(window, Path.ChangeExtension(resultPath, ".settings-appearance.png"));
                        window.AppearanceSection.IsExpanded = false;
                        window.RefreshSection.IsExpanded = true;
                        window.UpdateLayout();
                        Capture(window, Path.ChangeExtension(resultPath, ".settings-refresh.png"));
                        await window.ViewModel.Theme.ToggleAsync();
                        window.UpdateLayout();
                        Capture(window, Path.ChangeExtension(resultPath, ".settings-refresh-dark.png"));
                        await window.ViewModel.Theme.ToggleAsync();
                        window.RefreshSection.IsExpanded = false;
                        var settingsRow = window.ViewModel.Accounts.Single(a => a.Login.Username == "installation-check");
                        if (!settingsRow.PasswordSaved || window.ViewModel.Accounts.Single(a => a.Login.Username == "previous-account").PasswordSaved)
                            throw new ObkException("Settings did not report which accounts have saved passwords.");
                        await window.ViewModel.RenameAccountAsync(settingsRow, "Renamed pupil");
                        if (window.ViewModel.AccountLabel != "Renamed pupil" || store.LastAccount()!.ChildName != "Renamed pupil")
                            throw new ObkException("Renaming the active child in Settings did not update and persist its name.");
                        await window.ViewModel.RenameAccountAsync(
                            window.ViewModel.Accounts.Single(a => a.Login.Username == "installation-check"), "Installation check pupil");
                        window.AppearanceSection.IsExpanded = false;
                        window.AccountsSection.IsExpanded = true;
                        window.UpdateLayout();
                        Capture(window, Path.ChangeExtension(resultPath, ".settings-accounts.png"));
                        window.AccountsSection.IsExpanded = false;
                        window.AboutSection.IsExpanded = true;
                        window.UpdateLayout();
                        Capture(window, Path.ChangeExtension(resultPath, ".settings-about.png"));
                        window.ViewModel.CloseSettingsCommand.Execute(null);
                        window.UpdateLayout();
                        if (window.SettingsPage.IsVisible || !window.Messages.IsVisible)
                            throw new ObkException("Back to messages did not restore the message workspace.");
                        window.Width = 880;
                        window.Height = 620;
                        window.UpdateLayout();
                        string? switchUsername = null;
                        _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
                        {
                            var picker = window.OwnedWindows.OfType<LoginWindow>().Single();
                            switchUsername = picker.Username.Text;
                            picker.Close();
                        }));
                        window.ViewModel.SwitchSchoolCommand.Execute(null);
                        if (switchUsername != "" || window.Account?.Username != "installation-check")
                            throw new ObkException("Cancelling Switch school did not return to the unchanged current account.");
                        var login = new LoginWindow(window, null, false, "", showSavedAccounts: true);
                        login.Show();
                        await login.DirectoryReady;
                        if (login.AvailableSchoolCount < 1000)
                            throw new ObkException("The bundled school directory was not loaded by the sign-in window.");
                        if (login.RememberedProfileCount != 2 || login.SavedAccountsPanel.Visibility != Visibility.Visible)
                            throw new ObkException("Previously used accounts were not offered during initial sign-in.");
                        login.UpdateLayout();
                        Capture(login, Path.ChangeExtension(resultPath, ".login-accounts.png"));
                        login.SchoolSearch.Text = "bit";
                        await Dispatcher.Yield(DispatcherPriority.Input);
                        login.UpdateLayout();
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        if (login.SchoolMatches.Items.Count != 6 || login.SavedAccountsPanel.Visibility == Visibility.Visible)
                            throw new ObkException("Searching did not show six compact matches in place of saved accounts.");
                        if (SystemParameters.WorkArea.Height >= 760 &&
                            login.ContentScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible)
                            throw new ObkException("Six school matches required a scrollbar in the sign-in window.");
                        Capture(login, Path.ChangeExtension(resultPath, ".login-six.png"));
                        login.SchoolSearch.Text = "zssteken";
                        await Dispatcher.Yield(DispatcherPriority.Input);
                        if (login.SchoolMatches.Visibility != Visibility.Visible ||
                            login.SchoolMatches.Items.Count != 1)
                            throw new ObkException("School search did not narrow the visible list to the matching school.");
                        login.UpdateLayout();
                        Capture(login, Path.ChangeExtension(resultPath, ".login-search.png"));
                        login.SchoolMatches.SelectedIndex = 0;
                        login.CommitSchoolSelection();
                        if (login.SelectedSchoolPanel.Visibility != Visibility.Visible ||
                            login.CredentialsPanel.Visibility != Visibility.Visible ||
                            !login.SchoolUrl.Text.Contains("zssteken", StringComparison.OrdinalIgnoreCase))
                            throw new ObkException("Selecting a school search result did not populate its URL.");
                        login.Username.Text = "school-account";
                        login.Password.Password = "secret";
                        login.ChildName.Text = "Child";
                        login.Remember.IsChecked = true;
                        login.UpdateLayout();
                        Capture(login, Path.ChangeExtension(resultPath, ".login.png"));
                        login.ChangeSchoolButton.RaiseEvent(
                            new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        await Dispatcher.Yield(DispatcherPriority.Input);
                        if (login.Username.Text.Length != 0 || login.Password.Password.Length != 0 ||
                            login.ChildName.Text.Length != 0 || login.Remember.IsChecked == true)
                            throw new ObkException("Changing schools did not clear the previous account fields.");
                        login.UseRememberedProfile(1);
                        if (login.Username.Text != "installation-check" ||
                            login.ChildName.Text != "Installation check pupil" || login.Remember.IsChecked != true)
                            throw new ObkException("Selecting a remembered account did not restore its profile.");
                        login.Remember.IsChecked = false;
                        for (var wait = 0; wait < 100 && !login.Remember.IsEnabled; wait++) await Task.Delay(50);
                        if (store.RememberedLogins().Any(profile => profile.Username == "installation-check"))
                            throw new ObkException("Unchecking Remember did not forget the saved password.");
                        login.Password.Password = "fictional-only";
                        login.LanguageButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        var languageForm = login.LanguageForm ?? throw new ObkException("Sign-in language switch did not preserve its form.");
                        var readerState = window.ViewModel.CaptureState();
                        foreach (var language in new[] { "cs", "uk", "de" })
                        {
                            window = await window.ChangeLanguageAsync();
                            if (LanguageSettings.Code != language)
                                throw new ObkException($"Language switching selected {LanguageSettings.Code} instead of {language}.");
                            if (window.ViewModel.SelectedMessage?.Key != readerState.MessageIds[readerState.Folder] ||
                                window.ViewModel.SearchText != readerState.Search || window.ViewModel.Grouping != readerState.Grouping)
                                throw new ObkException("Language switching lost reader state.");
                            foreach (var size in new[] { "Small", "Medium", "Large" })
                            {
                                await window.ViewModel.Theme.SetReadingSizeAsync(size);
                                window.UpdateLayout();
                                Capture(window, Path.ChangeExtension(resultPath, $".{language}.{size.ToLowerInvariant()}.png"));
                            }
                            var translatedLogin = new LoginWindow(window, null, false, "", showSavedAccounts: true);
                            await translatedLogin.RestoreFormAsync(languageForm);
                            translatedLogin.Show();
                            if (translatedLogin.Username.Text != languageForm.Username ||
                                translatedLogin.Password.Password != languageForm.Password ||
                                translatedLogin.ChildName.Text != languageForm.ChildName ||
                                translatedLogin.Remember.IsChecked != languageForm.Remember)
                                throw new ObkException("Language switching lost sign-in form fields.");
                            translatedLogin.UpdateLayout();
                            Capture(translatedLogin, Path.ChangeExtension(resultPath, $".{language}.login.png"));
                            translatedLogin.Close();
                        }
                        window = await window.ChangeLanguageAsync();
                        if (LanguageSettings.Code != "en")
                            throw new ObkException("Language cycling did not return to English.");
                        if (store.LastAccount()!.Username != "installation-check")
                            throw new ObkException("Closing the sign-in window changed the active offline account.");
                    }
                    await VerifyInitialDownloadAsync(directory, resultPath);
                    if (resultPath is not null) File.WriteAllText(resultPath, "{\"ok\":true}");
                }
                catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException)
                {
                    exitCode = 1;
                    if (resultPath is not null) File.WriteAllText(resultPath, JsonSerializer.Serialize(new { ok = false, error = error.Message }));
                }
                finally
                {
                    window.Close();
                    Directory.Delete(directory, recursive: true);
                    Shutdown(exitCode);
                }
            }));
        }
        catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException)
        {
            if (resultPath is not null) File.WriteAllText(resultPath, JsonSerializer.Serialize(new { ok = false, error = error.Message }));
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            Shutdown(1);
        }
    }

    /// <summary>
    /// Drives the real sign-in and reader controls against an in-memory fictional school, pausing after
    /// authentication, at 1 / 17 attachments, and at 3 / 17 after the explicit background choice.
    /// </summary>
    private async Task VerifyInitialDownloadAsync(string directory, string? resultPath)
    {
        var store = new LocalStore(Path.Combine(directory, "login", "download.sqlite3"));
        var window = new MainWindow(store, showLogin: false, enableUpdates: false) { Width = 1280, Height = 760 };
        var model = window.ViewModel;
        var profile = new Login(InitialDownloadFixture.Url, "sample.account", ChildName: "Anna", SchoolName: "Example School");
        var fixture = new InitialDownloadFixture();
        var nextFixture = new InitialDownloadFixture();
        var fixtures = new Queue<HttpMessageHandler>([fixture, nextFixture]);
        model.ClientFactory = url => new KomensClient(url, fixtures.Dequeue(), TimeSpan.FromMinutes(2));
        LoginWindow? dialog = null;
        LoginWindow? nextDialog = null;
        static async Task Within(Task task, string step)
        {
            try { await task.WaitAsync(TimeSpan.FromSeconds(30)); }
            catch (TimeoutException) { throw new ObkException($"Initial download verification timed out waiting for {step}."); }
        }
        static async Task<bool> Until(Func<bool> condition)
        {
            for (var wait = 0; wait < 1200 && !condition(); wait++) await Task.Delay(25);
            return condition();
        }
        void Snapshot(FrameworkElement surface, string suffix)
        {
            if (resultPath is null) return;
            surface.UpdateLayout();
            Capture(surface, Path.ChangeExtension(resultPath, suffix));
        }
        async Task<MessageRow> SelectTripAsync()
        {
            await model.FolderReady;
            var trip = model.Messages.FirstOrDefault(row => row.Message.Id == "trip") ??
                throw new ObkException("The downloaded fictional message was not listed in the reader.");
            model.SelectedMessage = trip;
            await model.MessageReady;
            return trip;
        }
        try
        {
            window.Show();
            await window.InitializeAsync();
            await model.Theme.SetAsync("Light");
            LoginWindow login = new(window, profile, false, "");
            dialog = login;
            login.Show();
            await login.DirectoryReady;
            login.Password.Password = "fictional-only";
            login.SignInButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            await Within(fixture.MessagesRequested, "the message download");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (login.LoginSuccess.Visibility != Visibility.Visible || login.BackgroundDownloadPanel.IsVisible ||
                model.DownloadState is not { Authenticated: true, MessagesReady: false } ||
                store.LoadArchive(profile.Url, profile.Username, SchoolYear.Current()) is not null)
                throw new ObkException("Authentication success was not separate from foreground message downloads.");
            Snapshot(login, ".login-messages.png");
            fixture.ContinueMessages();
            await Within(fixture.OneAttachmentReady, "the first attachment");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (!login.BackgroundDownloadButton.IsVisible ||
                model.DownloadState is not { CompletedAttachments: 1, TotalAttachments: 17, CanContinueInBackground: true } ||
                store.AttachmentInfo(profile.Url, profile.Username, "file-2") is not null)
                throw new ObkException("The sign-in handoff was not offered once attachments started at 1 / 17.");
            Snapshot(login, ".login-download.light.png");
            await model.Theme.SetAsync("Dark");
            Snapshot(login, ".login-download.dark.png");
            login.BackgroundDownloadButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if (!await Until(() => login.Completed) || !model.IsSyncing || model.CanChangeAccount ||
                !model.CanUseAttachments || !model.ShowDownloadStrip)
                throw new ObkException("Choosing background did not open the reader while retaining the synchronization guard.");
            await SelectTripAsync();
            if (model.VisibleAttachments is not [var cached, var pending, ..] ||
                !model.OpenAttachmentCommand.CanExecute(cached) || model.OpenAttachmentCommand.CanExecute(pending))
                throw new ObkException("Cached and pending attachment actions were not distinguished in the background reader.");
            fixture.ContinueAfterOne();
            await Within(fixture.ThreeAttachmentsReady, "the third attachment");
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await model.AttachmentAvailabilityReady;
            if (model.DownloadState is not { CompletedAttachments: 3 } || !pending.Cached ||
                !model.OpenAttachmentCommand.CanExecute(pending))
                throw new ObkException("Committed attachment progress and open-file availability did not update while reading.");
            model.SearchText = "School trip";
            await model.FolderReady;
            if (model.Messages.Count != 1)
                throw new ObkException("Message search was not usable during attachment downloads.");
            model.SearchText = "";
            var selected = await SelectTripAsync();
            model.ExpandAttachmentsCommand.Execute(null);
            if (!window.AddAccountButton.IsEnabled)
                throw new ObkException("Adding a child was disabled during attachment downloads.");
            nextDialog = new LoginWindow(window,
                profile with { Username = "ben.account", ChildName = "Ben" }, false, "");
            nextDialog.Show();
            await nextDialog.DirectoryReady;
            if (!nextDialog.SignInButton.IsEnabled || nextDialog.OfflineButton.IsEnabled)
                throw new ObkException("Additional sign-in did not distinguish adding a child from changing offline accounts.");
            nextDialog.Password.Password = "fictional-only";
            nextDialog.SignInButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if (!await Until(() => nextDialog.Completed) || nextFixture.MessagesRequested.IsCompleted ||
                !model.DownloadNotice.Contains("Ben's download will start next.", StringComparison.Ordinal) ||
                model.Account?.Username != profile.Username)
                throw new ObkException("Adding a child did not authenticate immediately and wait without changing the reader.");
            Snapshot(window, ".reader-download.dark.png");
            await model.Theme.SetAsync("Light");
            Snapshot(window, ".reader-download.light.png");
            window.DownloadDetailsButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
            if (!window.DownloadDetailsPopup.IsOpen || window.DownloadDetailsText.Text != model.DownloadDetails)
                throw new ObkException("Download details did not show the live attachment status.");
            Snapshot(window.DownloadDetailsCard, ".reader-download.details.png");
            window.DownloadDetailsPopup.IsOpen = false;
            window.Width = 880;
            window.Height = 620;
            Snapshot(window, ".reader-download.small.png");
            fixture.ContinueAfterThree();
            await Within(nextFixture.MessagesRequested, "the next child's messages");
            if (!model.IsSyncing || model.Account?.Username != profile.Username ||
                !ReferenceEquals(selected, model.SelectedMessage))
                throw new ObkException("Completing the first download changed the reader or released the remaining download.");
            nextFixture.ContinueAll();
            if (!await Until(() => !model.IsSyncing)) throw new ObkException("Attachment downloads did not finish.");
            await model.AttachmentAvailabilityReady;
            if (model.ShowDownloadStrip || model.DownloadState is not { Phase: InitialDownloadPhase.Complete, CompletedAttachments: 17 } ||
                selected.Message.Id != model.SelectedMessage?.Message.Id || model.Account?.Username != profile.Username ||
                model.Accounts.Count != 2 || model.VisibleAttachments.Any(file => !file.Cached))
                throw new ObkException("Attachment completion changed the open message or left downloaded files unavailable.");
        }
        finally
        {
            fixture.ContinueAll();
            nextFixture.ContinueAll();
            await Until(() => !model.IsSyncing);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            if (dialog is { Completed: false }) dialog.Close();
            if (nextDialog is { Completed: false }) nextDialog.Close();
            window.Close();
        }
    }

    /// <summary>Renders fictional sample data for documentation screenshots; no school is contacted.</summary>
    private async Task CaptureDemoAsync(string path, bool marks = false)
    {
        var directory = Path.Combine(Path.GetTempPath(), "obk-demo-" + Guid.NewGuid().ToString("N"));
        var exitCode = 0;
        try
        {
            var store = await Task.Run(() => new LocalStore(Path.Combine(directory, "demo.sqlite3")));
            var year = SchoolYear.Current();
            var now = DateTimeOffset.Now;
            Message Make(string id, string title, string sender, TimeSpan age, string text,
                string? recipient = null, string? type = null, int files = 0) => new()
            {
                Id = id, Title = title, Text = text, Read = true, RelevantName = recipient,
                SentDate = (now - age < year.Start ? year.Start.AddDays(1) : now - age).ToString("O"),
                Sender = JsonSerializer.SerializeToElement(new { Name = sender }),
                Attachments = Enumerable.Range(1, files).Select(i => new Attachment { Id = $"{id}-{i}", Name = $"{id}-{i}.pdf" }).ToList(),
                Extra = type is null ? null : new() { ["Type"] = JsonSerializer.SerializeToElement(type) }
            };
            var folders = Folders.Empty();
            folders["received"].AddRange(
            [
                Make("trip", "Školní výlet do Brna", "Mgr. Eva Svobodová", TimeSpan.FromMinutes(40),
                    "<p>Dobrý den,</p><p>ve čtvrtek pojedeme na <b>školní výlet do Brna</b>. Sraz je v 7:30 před školou.</p>" +
                    "<p>Program a mapu najdete na https://www.example.com/vylet.</p><p>S pozdravem<br>Eva Svobodová</p>",
                    files: 2),
                Make("grades", "Hodnocení / Evaluation - Matematika", "Ing. Petr Novák", TimeSpan.FromDays(2),
                    "<p>Posílám průběžné hodnocení z matematiky za první čtvrtletí.</p>"),
                Make("meeting", "Třídní schůzky", "Mgr. Eva Svobodová", TimeSpan.FromDays(9),
                    "<p>Třídní schůzky proběhnou v úterý od 17:00.</p>", files: 1)
            ]);
            folders["sent"].AddRange(
            [
                Make("grades-reply", "Re: Hodnocení - Matematika", "Parent", TimeSpan.FromDays(1),
                    "<p>Děkuji za hodnocení.</p>", recipient: "Ing. Petr Novák"),
                Make("excuse", "omluvenka: Anna Dvořáková, 5.A", "Parent", TimeSpan.FromDays(6),
                    "<p>Omlouvám dceru z důvodu nemoci.</p>", recipient: "Mgr. Eva Svobodová", type: "OMLUVENKA")
            ]);
            folders["noticeboard"].Add(Make("holiday", "Podzimní prázdniny", "Ředitelství", TimeSpan.FromDays(12),
                "<p>Podzimní prázdniny budou 29. a 30. října.</p>"));
            var sibling = Folders.Empty();
            sibling["received"].AddRange(
            [
                Make("lunch", "Změna jídelníčku", "Školní jídelna", TimeSpan.FromDays(4), "<p>Od pondělí se mění jídelníček.</p>"),
                Make("library", "Školní knihovna", "Knihovna", TimeSpan.FromDays(16), "<p>Knihovna je otevřena i o přestávkách.</p>")
            ]);
            await Task.Run(() =>
            {
                store.SaveLogin("https://tomas.example", "tomas", "unused", false, "Tomáš", "Základní škola Lipová");
                store.SaveLogin("https://anna.example", "anna", "unused", false, "Anna", "Základní škola Lipová");
                store.SaveArchive("https://anna.example", "anna", year, "Základní škola Lipová", folders);
                store.SaveArchive("https://tomas.example", "tomas", year, "Základní škola Lipová", sibling);
                // The first load treats every listed message as opened, so leaving one out shows it as new.
                store.OpenedMessages("https://anna.example", "anna", folders.Values.SelectMany(m => m).Select(m => m.Id).Where(id => id != "trip"));
                store.OpenedMessages("https://tomas.example", "tomas", sibling.Values.SelectMany(m => m).Select(m => m.Id).Where(id => id != "lunch"));
            });
            foreach (var attachment in folders["received"].SelectMany(m => m.Attachments))
            {
                using var source = new MemoryStream(new byte[184320]);
                await store.SaveAttachmentAsync("https://anna.example", "anna", attachment, source, expectedSize: 184320, contentType: "application/pdf");
            }
            var window = new MainWindow(store, showLogin: false, enableUpdates: false) { Width = 1280, Height = 760 };
            if (marks)
            {
                LanguageSettings.Apply("en");
                AppStrings.Culture = LanguageSettings.Culture;
                MarksFixture.Prepare(store, store.KnownLogins());
            }
            MainWindow = window;
            window.Show();
            await window.InitializeAsync();
            window.ViewModel.Grouping = ListGrouping.Date;
            await window.ViewModel.FolderReady;
            window.ViewModel.SelectedMessage = window.ViewModel.Messages.Single(m => m.Message.Id == "grades");
            await window.ViewModel.MessageReady;
            if (marks)
            {
                window.ViewModel.SelectedFolder = window.ViewModel.Navigation.Single(folder => folder.Key == "marks");
                await window.ViewModel.FolderReady;
                await window.ViewModel.Marks.OpenAsync(window.ViewModel.Marks.Entries.First(entry => entry.Subject.Subject.Id == "math"));
            }
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            window.UpdateLayout();
            Capture(window, path);
            if (marks)
            {
                if (!window.MarksPage.IsVisible) throw new ObkException("Marks view was not displayed.");
                window.ViewModel.Marks.ShowBars = true;
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".bars.png"));
                window.ViewModel.Marks.ShowGraph = true;
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".history-partial.png"));
                window.ViewModel.Marks.SelectedEntry = window.ViewModel.Marks.Entries.First(entry => entry.Subject.Subject.Id == "science");
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".history-unavailable.png"));
                window.ViewModel.Marks.SelectedEntry = window.ViewModel.Marks.Entries.First(entry => entry.Subject.Subject.Id == "math-history");
                window.ViewModel.Marks.ShowGraph = true;
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".history.png"));
                await window.ViewModel.Theme.ToggleAsync();
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".history-dark.png"));
                await window.ViewModel.Theme.ToggleAsync();
                var chartOwner = window.ViewModel.Marks.ChildOverviews.First().Owner;
                window.ViewModel.Marks.ShowOverview(chartOwner);
                foreach (var dark in new[] { false, true })
                {
                    if (dark) await window.ViewModel.Theme.ToggleAsync();
                    foreach (var bars in new[] { true, false })
                    {
                        if (bars) window.ViewModel.Marks.ShowBars = true;
                        else window.ViewModel.Marks.ShowGraph = true;
                        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                        window.UpdateLayout();
                        Capture(window, Path.ChangeExtension(path,
                            ".overview-" + (bars ? "bars" : "history") + (dark ? "-dark" : "") + ".png"));
                    }
                }
                await window.ViewModel.Theme.ToggleAsync();
                window.ViewModel.Marks.IsRecent = true;
                window.ViewModel.Marks.SelectedEntry = window.ViewModel.Marks.Entries.First();
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".recent.png"));
                window.ViewModel.Marks.Grouping = MarksGrouping.Subject;
                window.ViewModel.Marks.Sort = MarksSort.Title;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".grouped.png"));
                await window.ViewModel.Theme.ToggleAsync();
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".grouped-dark.png"));
                await window.ViewModel.Theme.ToggleAsync();
                window.ViewModel.Marks.Grouping = MarksGrouping.None;
                window.ViewModel.Marks.Sort = MarksSort.Date;
                await window.ViewModel.Theme.ToggleAsync();
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".dark.png"));
                await window.ViewModel.Theme.SetListDensityAsync("Compact");
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".compact.png"));
                window.ViewModel.Marks.IsRecent = false;
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".compact-subjects.png"));
                window.ViewModel.Marks.OpenOverviewCommand.Execute(window.ViewModel.Marks.ChildOverviews.First());
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".child-overview-dark.png"));
                window.ViewModel.ShowMarksOverviewCommand.Execute(null);
                await window.ViewModel.Theme.ToggleAsync();
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                window.UpdateLayout();
                Capture(window, Path.ChangeExtension(path, ".overview-light.png"));
            }

            window.Close();
        }
        catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException)
        {
            exitCode = 1;
            MessageBox.Show(error.Message, "Screenshot failed");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
            Shutdown(exitCode);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    private static void Capture(FrameworkElement element, string path)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth),
            (int)Math.Ceiling(element.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private void UnexpectedError(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(Localized.Format(AppStrings.ErrorUnexpected, e.Exception.GetType().Name),
            AppStrings.ErrorUnexpectedTitle, MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
        Shutdown(1);
    }
}
