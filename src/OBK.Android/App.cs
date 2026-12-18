using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

public sealed class App : Application
{
    private bool switchingLanguage;
    private static NotificationDestination? notificationRequested;
    private static string LanguagePath => Path.Combine(FileSystem.AppDataDirectory, "language.json");
    internal const string AppearancePreference = "reader_appearance";
    public App()
    {
        UserAppTheme = Preferences.Default.Get(AppearancePreference, nameof(AppTheme.Unspecified)) switch
        {
            nameof(AppTheme.Unspecified) => AppTheme.Unspecified,
            nameof(AppTheme.Light) => AppTheme.Light,
            nameof(AppTheme.Dark) => AppTheme.Dark,
            _ => throw new InvalidOperationException("Unknown saved appearance preference.")
        };
        Resources.Add(new Style(typeof(Button))
        {
            Setters =
            {
                new Setter { Property = VisualElement.MinimumHeightRequestProperty, Value = 48d },
                new Setter { Property = Button.FontSizeProperty, Value = 14d },
                new Setter { Property = Button.PaddingProperty, Value = new Thickness(12, 8) },
                new Setter { Property = Button.CornerRadiusProperty, Value = 6 },
                new Setter { Property = Button.BorderWidthProperty, Value = 1d },
            }
        });
        Resources.Add(new Style(typeof(Entry))
        {
            Setters = { new Setter { Property = VisualElement.MinimumHeightRequestProperty, Value = 48d } }
        });
        Resources.Add(new Style(typeof(Picker))
        {
            Setters = { new Setter { Property = VisualElement.MinimumHeightRequestProperty, Value = 48d } }
        });
        Resources.Add(new Style(typeof(SearchBar))
        {
            Setters = { new Setter { Property = VisualElement.MinimumHeightRequestProperty, Value = 48d } }
        });
        ReaderPreferences.Initialize();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window();
        window.Created += async (_, _) =>
        {
            var failure = await ApplySavedLanguageAsync();
            var surface = BuildNavigation();
            window.Page = surface.Shell;
            (Platform.CurrentActivity as MainActivity)?.ShowUpdatePrompt();
            try { ScheduledCheck.Schedule(ReaderPreferences.ScheduledChecks); }
            catch (ObkException error)
            {
                await surface.Reader.DisplayAlertAsync(AppStrings.ReaderOperationFailedAlertTitle, error.Message, AppStrings.AlertOkButton);
            }
            if (failure is not null)
                await surface.Reader.DisplayAlertAsync(AppStrings.ReaderOperationFailedAlertTitle, failure, AppStrings.AlertOkButton);
        };
        window.Page = new ContentPage { Content = new ActivityIndicator { IsRunning = true } };
        return window;
    }

    /// <summary>Applies the saved UI language, or the device language; returns a load failure to show, if any.</summary>
    internal static async Task<string?> ApplySavedLanguageAsync()
    {
        var osLanguage = Java.Util.Locale.Default?.ToLanguageTag() ?? "und";
        var language = LanguageSettings.Detect(osLanguage);
        string? failure = null;
        try { language = await LanguageSettings.LoadAsync(LanguagePath, osLanguage); }
        catch (ObkException error) { failure = error.Message; }
        LanguageSettings.Apply(language);
        AppStrings.Culture = LanguageSettings.Culture;
        return failure;
    }

    private ReaderPage? CurrentReader =>
        Windows.FirstOrDefault()?.Page is FlyoutPage { Detail: NavigationPage { RootPage: ReaderPage reader } } ? reader : null;

    /// <summary>Remembers a tapped check notification until the offline reader is ready.</summary>
    internal static void RequestNotification(NotificationDestination destination) => notificationRequested = destination;

    internal static NotificationDestination? TakeNotificationRequest()
    {
        var requested = notificationRequested;
        notificationRequested = null;
        return requested;
    }

    internal Task ShowRequestedNotificationAsync() => CurrentReader?.ShowNotificationAsync() ?? Task.CompletedTask;

    /// <summary>A scheduled check updated cached data; a running reader reloads without contacting the school.</summary>
    internal Task ArchivesChangedAsync() => CurrentReader?.ReloadFromStoreAsync() ?? Task.CompletedTask;

    internal void UpdateAvailabilityIndicator()
    {
        if (Windows.FirstOrDefault()?.Page is ReaderNavigation navigation)
            navigation.UpdateAvailabilityIndicator();
    }

    internal async Task SwitchLanguageAsync(ContentPage source)
    {
        if (switchingLanguage) throw new ObkException(SharedStrings.ErrorLanguageBusy);
        var stack = source.Navigation.NavigationStack;
        if (stack.FirstOrDefault() is not ReaderPage reader ||
            reader.Busy || reader.InitialDownloadRunning || stack.OfType<SignInPage>().Any(page => page.Busy) ||
            stack.OfType<MessagePage>().Any(page => page.Busy) ||
            stack.OfType<SettingsPage>().Any(page => page.Busy) ||
            stack.OfType<AccountsPage>().Any(page => page.Busy) ||
            stack.OfType<AccountPickerPage>().Any(page => page.Busy) ||
            stack.OfType<MarksDetailPage>().Any(page => page.Busy) ||
            stack.OfType<MarksOverviewPage>().Any(page => page.Busy) ||
            stack.Skip(1).Any(page => page is not (SignInPage or MessagePage or SettingsPage or AccountsPage or AccountPickerPage or MarksPage or MarksDetailPage or MarksOverviewPage or AbsencesPage or EventsPage or EventDetailPage)))
            throw new ObkException(SharedStrings.ErrorLanguageBusy);
        switchingLanguage = true;
        try
        {
            var next = LanguageSettings.NextCode;
            await LanguageSettings.SaveAsync(LanguagePath, next);
            LanguageSettings.Apply(next);
            AppStrings.Culture = LanguageSettings.Culture;
            var surface = BuildNavigation(reader);
            foreach (var page in stack.Skip(1))
            {
                Page replacement = page switch
                {
                    SignInPage signIn => signIn.Rebuild(surface.Reader.AccountSavedAsync),
                    MessagePage message => message.Rebuild(surface.Reader.OpenRelatedAsync),
                    SettingsPage => surface.Reader.CreateSettingsPage(),
                    AccountsPage => surface.Reader.CreateAccountsPage(),
                    AccountPickerPage => surface.Reader.CreateAccountPickerPage(),
                    MarksPage marks => marks.Rebuild(surface.Reader),
                    MarksDetailPage detail => detail.Rebuild(),
                    MarksOverviewPage overview => overview.Rebuild(),
                    AbsencesPage absences => absences.Rebuild(surface.Reader),
                    EventsPage events => events.Rebuild(surface.Reader),
                    EventDetailPage eventDetail => eventDetail.Rebuild(),
                    _ => throw new ObkException(SharedStrings.ErrorLanguageBusy)
                };
                await surface.Navigation.PushAsync(replacement, animated: false);
            }
            source.Window!.Page = surface.Shell;
            (Platform.CurrentActivity as MainActivity)?.ShowUpdatePrompt();
        }
        finally { switchingLanguage = false; }
    }

    private static (ReaderNavigation Shell, NavigationPage Navigation, ReaderPage Reader) BuildNavigation(ReaderPage? previous = null)
    {
        var flyout = new ReaderNavigation { FlyoutLayoutBehavior = FlyoutLayoutBehavior.Popover };
        var reader = previous?.Rebuild(() => flyout.IsPresented = true) ?? new ReaderPage(() => flyout.IsPresented = true);
        var navigation = new NavigationPage(reader);
        navigation.SetAppThemeColor(NavigationPage.BarBackgroundColorProperty, Color.FromArgb("#EAEFF5"), Color.FromArgb("#1B2129"));
        navigation.SetAppThemeColor(NavigationPage.BarTextColorProperty, Color.FromArgb("#1A1A1A"), Colors.White);
        var settings = ReaderTheme.DrawerItem(AppStrings.SettingsPageTitle, "settings");
        var settingsIndicator = new UpdateIndicatorView(settings);
        flyout.SettingsIndicator = settingsIndicator;
        flyout.UpdateAvailabilityIndicator();
        settings.Clicked += async (_, _) =>
        {
            flyout.IsPresented = false;
            await reader.OpenSettingsAsync();
        };
        var accounts = ReaderTheme.DrawerItem(AppStrings.SettingsManageAccounts, "accounts");
        accounts.Clicked += async (_, _) =>
        {
            flyout.IsPresented = false;
            await reader.AccountActionsAsync();
        };
        var children = new VerticalStackLayout { Spacing = 0 };
        var addChild = ReaderTheme.DrawerItem(AppStrings.ReaderAccountsSheetAddChild, "add");
        addChild.Clicked += async (_, _) =>
        {
            flyout.IsPresented = false;
            await reader.AddAccountAsync();
        };
        var folders = new VerticalStackLayout { Spacing = 0 };
        var marks = ReaderTheme.DrawerItem(SharedStrings.MarksTitle, "marks");
        marks.Clicked += async (_, _) =>
        {
            flyout.IsPresented = false;
            await reader.OpenMarksAsync();
        };
        var absences = ReaderTheme.DrawerItem(SharedStrings.AbsencesTitle, "absences");
        absences.Clicked += async (_, _) =>
        {
            flyout.IsPresented = false;
            await reader.OpenAbsencesAsync();
        };
        var events = ReaderTheme.DrawerItem(SharedStrings.EventsTitle, "events");
        events.Clicked += async (_, _) =>
        {
            flyout.IsPresented = false;
            await reader.OpenEventsAsync();
        };
        var folderButtons = new Button[reader.FolderLabels.Count];
        var folderBadges = new Grid[reader.FolderLabels.Count];
        // Reorder the drawer only; reader indices still drive selection, badges and refresh destinations.
        foreach (var index in new[] { 1, 0, 2, 3 })
        {
            var button = ReaderTheme.DrawerItem(reader.FolderLabels[index], ReaderPage.FolderIcons[index]);
            button.Clicked += async (_, _) =>
            {
                if (reader.Busy) return;
                reader.SelectFolder(index);
                flyout.IsPresented = false;
                await navigation.PopToRootAsync();
            };
            var badge = new Grid { InputTransparent = true, HorizontalOptions = LayoutOptions.End };
            folders.Add(new Grid { Children = { button, badge } });
            folderButtons[index] = button;
            folderBadges[index] = badge;
        }
        folders.Add(marks);
        folders.Add(absences);
        folders.Add(events);
        flyout.IsPresentedChanged += (_, _) =>
        {
            if (!flyout.IsPresented) return;
            accounts.IsEnabled = reader.CanAddChild;
            addChild.IsEnabled = reader.CanAddChild;
            children.Children.Clear();
            if (reader.KnownAccounts.Count > 1)
                children.Add(ReaderTheme.AllChildrenChoice(reader.KnownAccounts, reader.ShowingAllChildren, reader.NewCountAll, async (_, _) =>
                {
                    if (reader.Busy) return;
                    flyout.IsPresented = false;
                    await reader.SelectAllChildrenAsync();
                    if (navigation.CurrentPage is AbsencesPage absencesPage) await absencesPage.LoadAsync();
                    else if (reader.CurrentEvents is not null) await reader.OpenEventsAsync();
                    else if (reader.CurrentMarks is not null) await reader.OpenMarksAsync();
                }, drawer: true));
            foreach (var login in reader.KnownAccounts)
                children.Add(ReaderTheme.AccountChoice(login, reader.KnownAccounts, reader.ActiveAccount, async (_, _) =>
                {
                    if (reader.Busy) return;
                    flyout.IsPresented = false;
                    await reader.SelectAccountAsync(login);
                    if (navigation.CurrentPage is AbsencesPage absencesPage) await absencesPage.LoadAsync();
                    else if (reader.CurrentEvents is not null) await reader.OpenEventsAsync();
                    else if (reader.CurrentMarks is not null) await reader.OpenMarksAsync();
                }, compact: true, newCount: reader.NewCount(login), drawer: true));
            children.IsEnabled = reader.AccountsAvailable;
            marks.IsEnabled = reader.AccountsAvailable;
            absences.IsEnabled = reader.AccountsAvailable;
            events.IsEnabled = reader.AccountsAvailable;
            var current = navigation.CurrentPage;
            ReaderTheme.SetDrawerItemSelected(marks, reader.CurrentMarks is not null);
            ReaderTheme.SetDrawerItemSelected(absences, current is AbsencesPage);
            ReaderTheme.SetDrawerItemSelected(events, reader.CurrentEvents is not null);
            for (var index = 0; index < folderButtons.Length; index++)
            {
                var button = folderButtons[index];
                var count = reader.FolderNewCount(index);
                var badge = ReaderTheme.Badge(count);
                badge.Margin = new Thickness(0, 0, 8, 0);
                folderBadges[index].Children.Clear();
                folderBadges[index].Add(badge);
                button.IsEnabled = !reader.Busy;
                var selectedFolder = current is not AbsencesPage && reader.CurrentMarks is null && reader.CurrentEvents is null &&
                    index == reader.FolderIndex;
                ReaderTheme.SetDrawerItemSelected(button, selectedFolder);
                var description = selectedFolder ?
                    Localized.Format(AppStrings.ReaderSelectedFolder, reader.FolderLabels[index]) : reader.FolderLabels[index];
                SemanticProperties.SetDescription(button, count > 0
                    ? description + ", " + Localized.Format(AppStrings.ReaderNewCount, count) : description);
            }
        };
        var drawer = ReaderTheme.Apply(new ContentPage
        {
            Title = "OBK",
            Content = new ScrollView
            {
                Content = new VerticalStackLayout
                {
                    Padding = new Thickness(0, 0, 0, 12), Spacing = 4,
                    Children =
                    {
                        new VerticalStackLayout
                        {
                            Padding = new Thickness(20, 14, 16, 6), Spacing = 2,
                            Children =
                            {
                                new Label { Text = "OBK", FontSize = 20, FontAttributes = FontAttributes.Bold },
                                ReaderTheme.Metadata(new Label { Text = "Offline Bakalari Komens", FontSize = 12 })
                            }
                        },
                        ReaderTheme.DrawerSection(AppStrings.ReaderDrawerChildren, ReaderTheme.ChildrenSection, children, addChild),
                        ReaderTheme.DrawerSection(AppStrings.ReaderDrawerSchool, ReaderTheme.SchoolSection, folders),
                        ReaderTheme.DrawerSection(AppStrings.ReaderDrawerApplication, ReaderTheme.ApplicationSection,
                            accounts, settingsIndicator)
                    }
                }
            }
        });
        drawer.SetAppThemeColor(VisualElement.BackgroundColorProperty, ReaderTheme.DrawerSurface, ReaderTheme.DarkDrawerSurface);
        flyout.Flyout = drawer;
        flyout.Detail = navigation;
        return (flyout, navigation, reader);
    }

    private sealed class ReaderNavigation : FlyoutPage, IFlyoutView
    {
        internal UpdateIndicatorView? SettingsIndicator { get; set; }
        internal void UpdateAvailabilityIndicator() =>
            SettingsIndicator?.Update((Platform.CurrentActivity as MainActivity)?.Updates?.HasAvailableUpdate == true);

        double IFlyoutView.FlyoutWidth => 280;

        protected override bool OnBackButtonPressed()
        {
            if (!IsPresented) return base.OnBackButtonPressed();
            IsPresented = false;
            return true;
        }
    }
}
