using System.IO;
using System.Reflection;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using OBK.App;
using OBK.App.Localization;
using OBK.Core;
using OBK.Core.Localization;
using OBK.Verification;

namespace GuideCapture;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length is < 1 or > 2 || (args.Length == 2 && args[1] != "--translation"))
            throw new ArgumentException("Supply the guide image output directory and optionally --translation.");
        var app = new CaptureApplication(Path.GetFullPath(args[0]), args.Length == 2);
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
            { Source = new Uri("pack://application:,,,/OBK;component/Themes/Light.xaml") });
        app.Resources.MergedDictionaries.Add(new ResourceDictionary
            { Source = new Uri("pack://application:,,,/OBK;component/Themes/Controls.xaml") });
        app.Resources.Add("VisibleIf", new BooleanVisibilityConverter());
        app.Resources.Add("AnyTrue", new AnyTrueConverter());
        app.Resources.Add("ThemeBrush", new ThemeBrushConverter());
        return app.Run();
    }
}

internal sealed class CaptureApplication(string output, bool translationOnly) : OBK.App.App
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var temporary = Path.Combine(Path.GetTempPath(), "obk-guide-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(output);
        try
        {
            LanguageSettings.Apply("en");
            AppStrings.Culture = LanguageSettings.Culture;
            var store = new LocalStore(Path.Combine(temporary, "guide.sqlite3"));
            await SeedAsync(store);
            var window = new MainWindow(store, showLogin: false, enableUpdates: false)
                { Width = 1280, Height = 800 };
            MainWindow = window;
            window.Show();
            await window.InitializeAsync();
            if (translationOnly)
            {
                await CaptureTranslationAsync(window);
                Console.WriteLine("Fictional native translation captures completed; no external translator was opened.");
                Shutdown(0);
                return;
            }
            await CaptureReaderAsync(window);
            await CaptureAccountsAsync(window);
            window.Close();
            await CaptureUpdateAsync(store, temporary);

            // Use the app's existing gated, in-memory download driver, not invented progress.
            var download = typeof(OBK.App.App).GetMethod("VerifyInitialDownloadAsync",
                BindingFlags.NonPublic | BindingFlags.Instance)!;
            var downloadPath = Path.Combine(output, "windows-download.png");
            await (Task)download.Invoke(this, [temporary, downloadPath])!;
            foreach (var (source, target) in new[]
            {
                (".login-download.light.png", "windows-download-sign-in-light.png"),
                (".login-download.dark.png", "windows-download-sign-in-dark.png"),
                (".reader-download.light.png", "windows-download-reader-light.png"),
                (".reader-download.dark.png", "windows-download-reader-dark.png")
            })
                File.Move(Path.ChangeExtension(downloadPath, source), Path.Combine(output, target), overwrite: true);
            foreach (var suffix in new[] { ".login-messages.png", ".reader-download.details.png",
                ".reader-download.small.png" })
                File.Delete(Path.ChangeExtension(downloadPath, suffix));
            Console.WriteLine("Fictional native Windows captures completed.");
            Shutdown(0);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Shutdown(1);
        }
        finally
        {
            foreach (Window window in Windows.Cast<Window>().ToArray()) window.Close();
            if (Directory.Exists(temporary)) Directory.Delete(temporary, recursive: true);
        }
    }

    private static async Task SeedAsync(LocalStore store)
    {
        var year = SchoolYear.Current();
        var date = new DateTimeOffset(year.StartYear, 11, 27, 9, 0, 0, TimeSpan.FromHours(1));
        Message Make(string id, string title, string person, int days, string text, bool sent = false, bool excuse = false) => new()
        {
            Id = id, Title = title, Text = text, SentDate = date.AddDays(-days).ToString("O"),
            Sender = JsonSerializer.SerializeToElement(new { Name = sent ? "Parent" : person }),
            RelevantName = sent ? person : null, Attachments = [],
            Extra = excuse ? new() { ["Type"] = JsonSerializer.SerializeToElement("OMLUVENKA") } : null
        };
        foreach (var child in new[] { "Anna", "Tomas" })
        {
            var user = child.ToLowerInvariant();
            const string url = "https://fictional-school.example";
            store.SaveLogin(url, user, child == "Anna" ? "fictional-only" : "", child == "Anna", child, "Fictional school");
            var folders = Folders.Empty();
            var trip = Make("trip", "School trip: Friday arrangements", "Eva Novak", 0,
                "<p>This is <strong>fictional sample data</strong>.</p><p>Meet at the school entrance at 08:15. " +
                "Bring lunch and a water bottle.</p><p>Details: <a href=\"https://example.com\">example.com</a></p>");
            trip.Attachments.Add(new Attachment { Id = "trip-details", Name = "trip-details.txt" });
            folders["received"].AddRange([trip, Make("meeting", "Parent meeting next Thursday", "Petra Svoboda", 2,
                "<p>The meeting starts at 17:00. This is a fictional message.</p>")]);
            folders["noticeboard"].Add(Make("library", "School library opening hours", "School library", 3,
                "<p>The library is open after classes. This notice is fictional.</p>"));
            folders["sent"].AddRange([
                Make("reply", "Re: School trip: Friday arrangements", "Eva Novak", 1,
                    "<p>Thank you for the arrangements.</p>", sent: true),
                Make("excuse", $"Excuse: {child}, example class", "Eva Novak", 4,
                    "<p>Please excuse this fictional pupil's absence.</p>", sent: true, excuse: true)]);
            store.SaveArchive(url, user, year, "Fictional school", folders);
            store.OpenedMessages(url, user, folders.Values.SelectMany(f => f).Select(m => m.Id).Where(id => id != "trip"));
            using var content = new MemoryStream("Fictional trip details. No school is contacted."u8.ToArray());
            await store.SaveAttachmentAsync(url, user, trip.Attachments[0], content, content.Length, "text/plain");
        }
        MarksFixture.Prepare(store, store.KnownLogins());
    }

    private async Task BothAsync(MainWindow window, FrameworkElement surface, string name)
    {
        foreach (var theme in new[] { "Light", "Dark" })
        {
            await window.ViewModel.Theme.SetAsync(theme);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            await Task.Delay(100);
            surface.UpdateLayout();
            Capture(surface, Path.Combine(output, $"windows-{name}-{theme.ToLowerInvariant()}.png"));
        }
    }

    private static void Capture(FrameworkElement surface, string path)
    {
        if (surface.ActualWidth < 1 || surface.ActualHeight < 1)
            throw new InvalidOperationException($"Empty capture: {path}");
        // Nested panes retain their window offset when rendered directly.
        var window = Window.GetWindow(surface);
        var root = window is not null && surface.IsDescendantOf(window) ? window : surface;
        root.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth),
            (int)Math.Ceiling(root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var bounds = new Rect(0, 0, surface.ActualWidth, surface.ActualHeight);
        if (!ReferenceEquals(root, surface))
            bounds = surface.TransformToAncestor(root).TransformBounds(bounds);
        var crop = new Int32Rect((int)Math.Floor(bounds.X), (int)Math.Floor(bounds.Y),
            (int)Math.Ceiling(bounds.Width), (int)Math.Ceiling(bounds.Height));
        if (crop.X < 0 || crop.Y < 0 || crop.X + crop.Width > bitmap.PixelWidth ||
            crop.Y + crop.Height > bitmap.PixelHeight)
            throw new InvalidOperationException($"Capture leaves its native visual root: {path}");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new CroppedBitmap(bitmap, crop)));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private async Task CaptureReaderAsync(MainWindow window)
    {
        var model = window.ViewModel;
        await model.SelectAllChildrenAsync();
        foreach (var (key, name) in new[] { ("received", "inbox"), ("noticeboard", "noticeboard"),
            ("sent", "sent"), ("excuses", "excuses") })
        {
            model.SelectedFolder = model.Navigation.Single(folder => folder.Key == key);
            await model.FolderReady;
            model.SelectedMessage = model.Messages.First();
            await model.MessageReady;
            await BothAsync(window, window, name);
        }

        model.SelectedFolder = model.Navigation.Single(folder => folder.Key == "received");
        await model.FolderReady;
        model.SelectedMessage = model.Messages.First(row => row.Message.Id == "trip");
        await model.MessageReady;
        await BothAsync(window, (FrameworkElement)window.FindName("ReadingPane"), "message");
        model.SearchText = "trip";
        await model.FolderReady;
        model.Grouping = ListGrouping.Child;
        await BothAsync(window, window, "search");
        model.SearchText = "";
        model.Grouping = ListGrouping.Date;
        await BothAsync(window, window, "grouping");
        model.Grouping = ListGrouping.None;
        model.SelectedFolder = model.Navigation.Single(folder => folder.Key == "marks");
        await model.FolderReady;
        model.Marks.SelectedEntry = null;
        await BothAsync(window, window, "marks-subjects");
        await model.Marks.OpenAsync(model.Marks.Entries.First(entry => entry.Subject.Subject.Id == "math"));
        await BothAsync(window, window, "marks-subject");
        model.Marks.IsRecent = true;
        model.Marks.SelectedEntry = null;
        await BothAsync(window, window, "marks-recent");
        await model.Marks.OpenAsync(model.Marks.Entries.First());
        await BothAsync(window, window, "marks-assessment");
        model.OpenSettingsCommand.Execute(null);
        await BothAsync(window, window, "settings");
        foreach (var (section, name) in new[] { ("AppearanceSection", "settings-appearance"),
            ("RefreshSection", "settings-refresh"), ("AccountsSection", "settings-accounts"),
            ("AboutSection", "settings-about") })
        {
            var expander = (Expander)window.FindName(section);
            expander.IsExpanded = true;
            await BothAsync(window, window, name);
            expander.IsExpanded = false;
        }
        model.CloseSettingsCommand.Execute(null);
        model.SelectedFolder = model.Navigation.Single(folder => folder.Key == "received");
        await model.FolderReady;
        var help = (Button)window.FindName("HelpButton");
        help.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await BothAsync(window, help.ContextMenu, "help");
        help.ContextMenu.IsOpen = false;
    }

    private async Task CaptureTranslationAsync(MainWindow window)
    {
        var model = window.ViewModel;
        await model.SelectAllChildrenAsync();
        model.SelectedFolder = model.Navigation.Single(folder => folder.Key == "received");
        await model.FolderReady;
        model.SelectedMessage = model.Messages.First(row => row.Message.Id == "trip");
        await model.MessageReady;
        var reader = (FrameworkElement)window.FindName("ReadingPane");
        await BothAsync(window, reader, "translation-message");
        foreach (var (text, name) in new[]
        {
            (MessageTranslation.PlainText(model.SelectedMessage.Message), "translation-consent"),
            (new string('ě', 400), "translation-long-consent")
        })
        {
            var dialog = new TranslationWindow(window, text);
            dialog.Show();
            await BothAsync(window, dialog, name);
            dialog.Close();
        }
        model.OpenSettingsCommand.Execute(null);
        ((Expander)window.FindName("TranslationSection")).IsExpanded = true;
        await BothAsync(window, window, "translation-settings");
    }

    private async Task CaptureAccountsAsync(MainWindow window)
    {
        var chooser = new LoginWindow(window, null, false, "", showSavedAccounts: true);
        chooser.Show();
        await DirectoryReadyAsync(chooser);
        await BothAsync(window, chooser, "sign-in-accounts");
        var search = (TextBox)chooser.FindName("SchoolSearch");
        search.Text = "school.example.invalid";
        await Task.Delay(400);
        await BothAsync(window, chooser, "sign-in-school");
        ((Button)chooser.FindName("ManualUrlButton")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ((TextBox)chooser.FindName("SchoolUrl")).Text = "https://fictional-school.example";
        await BothAsync(window, chooser, "sign-in-manual");
        chooser.Close();
        var login = new LoginWindow(window,
            new Login("https://fictional-school.example", "anna", ChildName: "Anna", SchoolName: "Fictional school"),
            false, "");
        login.Show();
        await DirectoryReadyAsync(login);
        await BothAsync(window, login, "sign-in-credentials");
        login.Close();
        var row = window.ViewModel.Accounts.First(account => account.Login.Username == "anna");
        await CaptureDialogAsync(window, window.RenameAccountCommand, row, "account-rename");
        await CaptureDialogAsync(window, window.SetPasswordCommand, row, "account-password");
        var transfer = new TransferWindow(window, "Anna", () => Task.FromResult(
            new Login("https://fictional-school.example", "anna", "fictional-only", "Anna", "Fictional school")));
        transfer.Show();
        var qr = (FrameworkElement)transfer.FindName("CodePanel");
        await WaitAsync(() => qr.IsVisible, "fictional QR generation");
        await BothAsync(window, transfer, "transfer");
        transfer.Close();
    }

    private async Task CaptureDialogAsync(MainWindow window, System.Windows.Input.ICommand command, AccountRow row, string name)
    {
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _ = Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
        {
            try
            {
                var dialog = window.OwnedWindows.OfType<PromptWindow>().Single();
                await BothAsync(window, dialog, name);
                dialog.Close();
                completed.SetResult();
            }
            catch (Exception error) { completed.SetException(error); }
        }));
        command.Execute(row);
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(20));
    }

    private static async Task DirectoryReadyAsync(LoginWindow login) =>
        await (Task)typeof(LoginWindow).GetProperty("DirectoryReady", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(login)!;

    private async Task CaptureUpdateAsync(LocalStore store, string temporary)
    {
        var manager = new UpdateManager(new UpdateService(Path.Combine(temporary, "update"),
            new FictionalUpdateHandler()), new Version(1, 0, 0),
            () => false, () => throw new InvalidOperationException("Capture fixtures must never install updates."));
        var window = new MainWindow(store, showLogin: false, enableUpdates: false, updates: manager)
            { Width = 1280, Height = 800 };
        window.Show();
        await window.InitializeAsync();
        await manager.CheckOnceAsync();
        if (!manager.IsReady) throw new InvalidOperationException("Fictional update did not pass checksum validation.");
        var actions = (StackPanel)window.FindName("UpdateActions");
        var popup = actions.Children.OfType<System.Windows.Controls.Primitives.Popup>().Single();
        manager.MenuOpen = true;
        await BothAsync(window, (FrameworkElement)popup.Child, "update-menu");
        manager.MenuOpen = false;
        window.Close();
    }

    private sealed class FictionalUpdateHandler : HttpMessageHandler
    {
        private static readonly byte[] Content = "Not an executable. Fictional checksum fixture only."u8.ToArray();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            const string name = "OBK-1.0.1-windows-x64-setup.exe";
            const string prefix = "https://github.com/iricigor/OBK/releases/download/v1.0.1/";
            var uri = request.RequestUri!.AbsoluteUri;
            HttpContent body = uri switch
            {
                UpdateService.LatestReleaseUrl => new StringContent(JsonSerializer.Serialize(new
                {
                    tag_name = "v1.0.1", draft = false, prerelease = false,
                    assets = new[]
                    {
                        new { name, browser_download_url = prefix + name },
                        new { name = "SHA256SUMS.txt", browser_download_url = prefix + "SHA256SUMS.txt" }
                    }
                })),
                prefix + "SHA256SUMS.txt" => new StringContent(Convert.ToHexString(SHA256.HashData(Content)) + "  " + name),
                prefix + name => new ByteArrayContent(Content),
                _ => throw new InvalidOperationException("Unexpected capture-fixture update request.")
            };
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = body });
        }
    }

    private static async Task WaitAsync(Func<bool> ready, string step)
    {
        for (var i = 0; i < 400; i++)
        {
            if (ready()) return;
            await Task.Delay(50);
        }
        throw new TimeoutException(step);
    }
}
