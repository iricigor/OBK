using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class SettingsPage : ContentPage
{
    private static readonly AppTheme[] Themes = [AppTheme.Unspecified, AppTheme.Light, AppTheme.Dark];
    private readonly Button checkUpdate = new() { Text = AppStrings.UpdateCheck };
    private readonly Button installUpdate = ReaderTheme.Primary(new Button { Text = AppStrings.UpdateDownload, IsVisible = false });
    private readonly Button cancelUpdate = ReaderTheme.Subtle(new Button { Text = AppStrings.ReaderAccountsSheetCancel, IsVisible = false });
    private readonly Label updateStatus = ReaderTheme.Metadata(new Label { Text = AppStrings.UpdateManualNotice });
    private readonly ActivityIndicator updateProgress = new() { IsVisible = false };
    private readonly Picker refreshInterval = new() { Title = SharedStrings.RefreshInterval, MinimumHeightRequest = 48 };
    private readonly SwitchRow alwaysRefreshAllChildren =
        CreateSwitchRow(AppStrings.SettingsAlwaysRefreshAllChildren, AppStrings.SettingsAlwaysRefreshAllChildrenDescription);
    private readonly SwitchRow notifications = CreateSwitchRow(AppStrings.SettingsNotifications, AppStrings.SettingsNotificationsDescription);
    private readonly SwitchRow emptyNotifications =
        CreateSwitchRow(AppStrings.SettingsEmptyNotifications, AppStrings.SettingsEmptyNotificationsDescription);
    private readonly SwitchRow translation =
        CreateSwitchRow(SharedStrings.TranslationSettings, SharedStrings.TranslationSettingsDescription);
    private readonly VerticalStackLayout notificationsBlocked = new() { Spacing = 8, IsVisible = false };
    private AvailableUpdate? availableUpdate;
    private CancellationTokenSource? updateCancellation;
    private bool notificationsDenied;
    private bool requestingNotifications;
    private bool updatingSwitches;
    internal bool Busy => updateCancellation is not null || requestingNotifications;

    private sealed record SwitchRow(Grid View, Label Title, Label Description, Switch Toggle);
    private sealed record GradeRow(Login? Owner, Grid View, Switch? Toggle, HorizontalStackLayout Controls,
        Entry Offset, Button Decrease, Button Increase);

    public SettingsPage(IReadOnlyList<Login>? accounts = null)
    {
        LanguageToolbar.Add(this);
        Title = AppStrings.SettingsPageTitle;
        var appearance = ReaderTheme.Segmented(
            [AppStrings.SettingsThemeSystem, AppStrings.SettingsThemeLight, AppStrings.SettingsThemeDark],
            Math.Max(0, Array.IndexOf(Themes, Application.Current!.UserAppTheme)), index =>
            {
                var theme = Themes[index];
                Preferences.Default.Set(App.AppearancePreference, theme.ToString());
                Application.Current!.UserAppTheme = theme;
            });
        var readingSize = ReaderTheme.Segmented(
            [AppStrings.SettingsReadingSizeSmall, AppStrings.SettingsReadingSizeMedium, AppStrings.SettingsReadingSizeLarge],
            Math.Max(0, Array.IndexOf(ReaderPreferences.ReadingSizes, ReaderPreferences.ReadingSize)),
            index => ReaderPreferences.SetReadingSize(ReaderPreferences.ReadingSizes[index]));
        var density = ReaderTheme.Segmented(
            [AppStrings.SettingsListDensityCompact, AppStrings.SettingsListDensityRelaxed],
            Math.Max(0, Array.IndexOf(ReaderPreferences.ListDensities, ReaderPreferences.ListDensity)),
            index => ReaderPreferences.SetListDensity(ReaderPreferences.ListDensities[index]));
        alwaysRefreshAllChildren.Toggle.IsToggled = ReaderPreferences.AlwaysRefreshAllChildren;
        alwaysRefreshAllChildren.Toggle.Toggled += (_, args) =>
            ReaderPreferences.AlwaysRefreshAllChildren = args.Value;
        translation.Toggle.IsToggled = ReaderPreferences.MessageTranslationEnabled;
        translation.Toggle.Toggled += (_, args) => ReaderPreferences.MessageTranslationEnabled = args.Value;
        var translationSection = Section(SharedStrings.TranslationAction, translation.View);
        translationSection.IsVisible = MessageTranslation.TargetCodes.Contains(LanguageSettings.Code);
        var repository = ReaderTheme.StartAlignedButton(new Button
        {
            Text = SharedStrings.RepositoryLink,
            LineBreakMode = LineBreakMode.WordWrap,
            MinimumHeightRequest = 48,
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 12)
        });
        repository.SetAppTheme<ImageSource>(Button.ImageSourceProperty,
            ImageSource.FromFile("external.png"), ImageSource.FromFile("external_dark.png"));
        SemanticProperties.SetHint(repository, "https://github.com/iricigor/OBK");
        repository.Clicked += async (_, _) =>
        {
            repository.IsEnabled = false;
            try
            {
                await OpenRepositoryAsync();
            }
            catch (Exception error) when (error is ObkException or FeatureNotSupportedException)
            {
                await DisplayAlertAsync(SharedStrings.RepositoryLink,
                    error is FeatureNotSupportedException ? AppStrings.ErrorNoAppForLink : error.Message,
                    AppStrings.AlertOkButton);
            }
            finally { repository.IsEnabled = true; }
        };
        checkUpdate.Clicked += async (_, _) => await PerformUpdateAsync(async cancel =>
        {
            availableUpdate = null;
            installUpdate.IsVisible = false;
            SetUpdateStatus(AppStrings.UpdateChecking);
            var installed = AndroidUpdateInstaller.InstalledVersion;
            availableUpdate = await Task.Run(async () =>
            {
                using var service = CreateUpdateService();
                return await service.CheckAndroidAsync(installed, cancel);
            }, cancel);
            SetUpdateStatus(availableUpdate is null ? AppStrings.UpdateCurrent :
                Localized.Format(AppStrings.UpdateAvailable, UpdateService.Display(availableUpdate.Version)));
            installUpdate.Text = AppStrings.UpdateDownload;
            installUpdate.IsVisible = availableUpdate is not null;
        });
        installUpdate.Clicked += async (_, _) => await PerformUpdateAsync(async cancel =>
        {
            if (availableUpdate is not { } update) return;
            SetUpdateStatus(AppStrings.UpdateDownloading);
            var path = await Task.Run(async () =>
            {
                using var service = CreateUpdateService();
                return await service.DownloadAsync(update, cancel);
            }, cancel);
            cancel.ThrowIfCancellationRequested();
            AndroidUpdateInstaller.Validate(path, update);
            installUpdate.Text = AppStrings.UpdateInstall;
            SetUpdateStatus(AppStrings.UpdateReady);
            cancelUpdate.IsVisible = false;
            var result = await AndroidUpdateInstaller.InstallAsync(path, update, () =>
                DisplayAlertAsync(AppStrings.UpdatePermissionTitle, AppStrings.UpdatePermissionExplanation,
                    AppStrings.UpdateOpenSettings, AppStrings.ReaderAccountsSheetCancel));
            var installed = result == AndroidUpdateResult.Installed;
            SetUpdateStatus(installed ? AppStrings.UpdateCurrent : AppStrings.UpdateNotInstalled);
            installUpdate.IsVisible = !installed;
            if (result == AndroidUpdateResult.NotInstalled &&
                await DisplayAlertAsync(AppStrings.UpdateAutoBlockerTitle, AppStrings.UpdateAutoBlockerExplanation,
                    AppStrings.UpdateOpenSettings, AppStrings.ReaderAccountsSheetCancel) &&
                !AndroidUpdateInstaller.OpenSecuritySettings())
                await DisplayAlertAsync(AppStrings.UpdateAutoBlockerTitle, AppStrings.UpdateAutoBlockerInstructions,
                    AppStrings.AlertOkButton);
        });
        cancelUpdate.Clicked += (_, _) => updateCancellation?.Cancel();
        checkUpdate.CornerRadius = 20;
        checkUpdate.SetAppThemeColor(Button.BorderColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        refreshInterval.ItemsSource = RefreshIntervals.Minutes.Select(RefreshIntervals.Label).ToArray();
        SemanticProperties.SetDescription(refreshInterval, SharedStrings.RefreshInterval);
        refreshInterval.SelectedIndexChanged += (_, _) =>
        {
            if (updatingSwitches || refreshInterval.SelectedIndex < 0) return;
            var minutes = RefreshIntervals.Minutes[refreshInterval.SelectedIndex];
            if (minutes == ReaderPreferences.EffectiveRefreshIntervalMinutes) return;
            ReaderPreferences.SetRefreshInterval(minutes);
            if (minutes == 0) notificationsDenied = false;
            ScheduledCheck.Schedule(ReaderPreferences.ScheduledChecks);
            UpdateChecks();
        };
        notifications.Toggle.Toggled += async (_, args) =>
        {
            // Android can echo a state set while it was still reporting the tap; only changes to the shown state count.
            if (updatingSwitches || requestingNotifications || !notifications.Toggle.IsEnabled ||
                args.Value == (ReaderPreferences.CheckNotifications && CheckNotifier.Enabled)) return;
            if (args.Value)
            {
                await EnableNotificationsAsync();
                return;
            }
            // Also saves empty-check notifications as off.
            ReaderPreferences.CheckNotifications = notificationsDenied = false;
            UpdateChecks();
        };
        emptyNotifications.Toggle.Toggled += (_, args) =>
        {
            // A greyed switch only changes when a switch above it turns it off.
            if (updatingSwitches || !emptyNotifications.Toggle.IsEnabled ||
                args.Value == ReaderPreferences.EmptyCheckNotifications) return;
            ReaderPreferences.EmptyCheckNotifications = args.Value;
        };
        var openNotificationSettings = new Button { Text = AppStrings.SettingsOpenNotificationSettings, CornerRadius = 20 };
        openNotificationSettings.SetAppThemeColor(Button.BorderColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        openNotificationSettings.Clicked += (_, _) => CheckNotifier.OpenSettings();
        notificationsBlocked.Add(BlockedNotice());
        notificationsBlocked.Add(openNotificationSettings);
        UpdateChecks();
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(12, 16), Spacing = 6,
                Children =
                {
                    Section(AppStrings.SettingsAppearance, appearance,
                        ReaderTheme.Metadata(new Label { Text = AppStrings.SettingsThemeExplanation, FontSize = 12 })),
                    Section(AppStrings.SettingsSectionReading,
                        RowTitle(AppStrings.SettingsReadingSize, AppStrings.SettingsReadingSizeDescription), readingSize,
                        new BoxView { HeightRequest = 1, Margin = new Thickness(0, 8) },
                        RowTitle(AppStrings.SettingsListDensity, AppStrings.SettingsListDensityDescription), density),
                    translationSection,
                    Section(AppStrings.SettingsRefresh, alwaysRefreshAllChildren.View),
                    GradeSettings(accounts ?? []),
                    Section(AppStrings.SettingsSectionChecks,
                        RowTitle(SharedStrings.RefreshInterval, AppStrings.SettingsChecksDescription), refreshInterval,
                        new BoxView { HeightRequest = 1, Margin = new Thickness(0, 8) },
                        notifications.View, notificationsBlocked, new BoxView { HeightRequest = 1, Margin = new Thickness(0, 8) },
                        emptyNotifications.View, ReaderTheme.Metadata(new Label { Text = AppStrings.SettingsChecksNote, FontSize = 12 })),
                    Section(AppStrings.UpdateHeading,
                        new Label { Text = Localized.Format(AppStrings.UpdateInstalledVersion, AppInfo.Current.VersionString), FontSize = 15, FontAttributes = FontAttributes.Bold },
                        updateStatus, updateProgress, checkUpdate, installUpdate, cancelUpdate),
                    Section(AppStrings.SettingsSectionAbout, repository)
                }
            }
        };
        ReaderTheme.Apply(this);
    }

    private View GradeSettings(IReadOnlyList<Login> accounts)
    {
        var master = CreateSwitchRow(SharedStrings.GradeEstimationEnabled, "");
        var perChild = CreateSwitchRow(SharedStrings.GradeEstimationPerChild, "");
        ToolTipProperties.SetText(master.Toggle, SharedStrings.MarksEstimatedNotice);
        SemanticProperties.SetHint(master.Toggle, SharedStrings.MarksEstimatedNotice);
        ToolTipProperties.SetText(perChild.Toggle, SharedStrings.GradeEstimationPerChildDescription);
        SemanticProperties.SetHint(perChild.Toggle, SharedStrings.GradeEstimationPerChildDescription);
        var rowHost = new VerticalStackLayout { Spacing = 4 };
        var error = new Label { FontSize = 12, IsVisible = false };
        var settings = ReaderPreferences.GradeEstimation;
        if (settings.PerChild && accounts.Any(owner => !settings.Children.ContainsKey(GradeEstimationSettings.ChildKey(owner))))
        {
            settings = settings.WithPerChild(true, accounts);
            ReaderPreferences.GradeEstimation = settings;
        }
        var updating = false;
        bool? shownPerChild = null;
        var rows = new List<GradeRow>();
        GradeEstimation Value(Login? owner) => owner is not null ? settings.Child(owner) : settings.Shared;
        GradeRow CreateRow(Login? owner)
        {
            var name = owner is not null ? ReaderPage.AccountLabelConverter.Label(owner) : SharedStrings.GradeEstimationOffset;
            var label = new Label { Text = name, FontSize = 15, MaxLines = owner is null ? 2 : 1,
                LineBreakMode = owner is null ? LineBreakMode.WordWrap : LineBreakMode.TailTruncation,
                VerticalOptions = LayoutOptions.Center };
            ToolTipProperties.SetText(label, owner?.SchoolName is { } school ? name + "\n" + school : name);
            var toggle = owner is not null ? new Switch { VerticalOptions = LayoutOptions.Center, ThumbColor = Colors.White } : null;
            if (toggle is not null)
            {
                toggle.SetAppThemeColor(Switch.OnColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
                SemanticProperties.SetDescription(toggle, name);
            }
            var offset = new Entry { Keyboard = Keyboard.Numeric, WidthRequest = 48, MinimumHeightRequest = 48,
                HorizontalTextAlignment = TextAlignment.Center };
            SemanticProperties.SetDescription(offset, owner is not null ? name + ": " + SharedStrings.GradeEstimationOffset : name);
            var decrease = new Button { Text = "-", MinimumWidthRequest = 48, WidthRequest = 48, MinimumHeightRequest = 48, Padding = 0 };
            var increase = new Button { Text = "+", MinimumWidthRequest = 48, WidthRequest = 48, MinimumHeightRequest = 48, Padding = 0 };
            SemanticProperties.SetDescription(decrease, name + ": " + SharedStrings.GradeEstimationDecrease);
            SemanticProperties.SetDescription(increase, name + ": " + SharedStrings.GradeEstimationIncrease);
            var controls = new HorizontalStackLayout { Spacing = 0, Children = { decrease, offset, increase } };
            var row = new Grid
            {
                ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)],
                ColumnSpacing = 4, MinimumHeightRequest = 48
            };
            row.Add(label);
            if (toggle is not null) row.Add(toggle, 1);
            row.Add(controls, 2);
            void Commit()
            {
                if (updating || !offset.IsEnabled) return;
                try { Save(settings.WithValue(owner, Value(owner) with { Offset = GradeEstimation.ParseOffset(offset.Text ?? "") })); }
                catch (ObkException failure) { error.Text = failure.Message; error.IsVisible = true; }
            }
            offset.Completed += (_, _) => Commit();
            offset.Unfocused += (_, _) => Commit();
            decrease.Clicked += (_, _) => Save(settings.WithValue(owner, Value(owner) with { Offset = Value(owner).Offset - 0.01m }));
            increase.Clicked += (_, _) => Save(settings.WithValue(owner, Value(owner) with { Offset = Value(owner).Offset + 0.01m }));
            if (toggle is not null)
                toggle.Toggled += (_, args) =>
                {
                    if (!updating && toggle.IsEnabled)
                        Save(settings.WithValue(owner, Value(owner) with { Enabled = args.Value }));
                };
            return new(owner, ReaderTheme.Apply(row), toggle, controls, offset, decrease, increase);
        }
        rows.Add(CreateRow(null));
        rows.AddRange(accounts.Select(CreateRow));
        void Update()
        {
            updating = true;
            try
            {
                var enabled = settings.Shared.Enabled;
                master.Toggle.IsToggled = enabled;
                perChild.Toggle.IsToggled = settings.PerChild;
                SetAvailable(perChild, enabled, "", "");
                SemanticProperties.SetHint(perChild.Toggle, SharedStrings.GradeEstimationPerChildDescription);
                foreach (var row in rows)
                {
                    var value = Value(row.Owner);
                    var canEdit = enabled && (row.Owner is null || value.Enabled);
                    if (row.Toggle is { } toggle)
                    {
                        toggle.IsToggled = value.Enabled;
                        toggle.IsEnabled = enabled;
                        toggle.Opacity = enabled ? 1 : 0.5;
                    }
                    row.Controls.Opacity = canEdit ? 1 : 0.4;
                    row.Offset.Text = GradeScale.Format(value.Offset);
                    row.Offset.IsEnabled = canEdit;
                    row.Decrease.IsEnabled = canEdit && value.Offset > 0.01m;
                    row.Increase.IsEnabled = canEdit && value.Offset < 0.99m;
                    var help = SharedStrings.GradeEstimationRange + "\n" +
                        Localized.Format(SharedStrings.GradeEstimationPreview, GradeScale.Format(1 + value.Offset));
                    ToolTipProperties.SetText(row.Offset, help);
                    SemanticProperties.SetHint(row.Offset, help);
                }
                if (shownPerChild != settings.PerChild)
                {
                    shownPerChild = settings.PerChild;
                    rowHost.Children.Clear();
                    foreach (var row in rows.Where(row => settings.PerChild == (row.Owner is not null))) rowHost.Add(row.View);
                    if (settings.PerChild && accounts.Count == 0)
                        rowHost.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.MarksNoAccounts, FontSize = 12 }));
                }
            }
            finally { updating = false; }
        }
        void Save(GradeEstimationSettings next)
        {
            try
            {
                ReaderPreferences.GradeEstimation = next;
                settings = next;
                error.IsVisible = false;
                Update();
            }
            catch (ObkException failure) { error.Text = failure.Message; error.IsVisible = true; }
        }
        perChild.Toggle.Toggled += (_, args) =>
        {
            if (!updating && perChild.Toggle.IsEnabled) Save(settings.WithPerChild(args.Value, accounts));
        };
        master.Toggle.Toggled += (_, args) =>
        {
            if (!updating) Save(settings.WithValue(null, settings.Shared with { Enabled = args.Value }));
        };
        Update();
        return Section(SharedStrings.GradeEstimationTitle, master.View,
            new VerticalStackLayout { Margin = new Thickness(8, 0, 0, 0), Spacing = 4,
                Children = { perChild.View, rowHost, error } });
    }

    private static VerticalStackLayout RowTitle(string title, string description) => new()
    {
        Spacing = 2,
        Children =
        {
            new Label { Text = title, FontSize = 15, FontAttributes = FontAttributes.Bold },
            ReaderTheme.Metadata(new Label { Text = description, FontSize = 12 })
        }
    };

    private static SwitchRow CreateSwitchRow(string title, string description)
    {
        var text = RowTitle(title, description);
        text.VerticalOptions = LayoutOptions.Center;
        var toggle = new Switch { VerticalOptions = LayoutOptions.Center, ThumbColor = Colors.White };
        toggle.SetAppThemeColor(Switch.OnColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetDescription(toggle, title);
        SemanticProperties.SetHint(toggle, description);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            if (toggle.IsEnabled) toggle.IsToggled = !toggle.IsToggled;
        };
        text.GestureRecognizers.Add(tap);
        var view = new Grid
        {
            ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 12, MinimumHeightRequest = 48
        };
        view.Add(text);
        view.Add(toggle, 1);
        return new(view, (Label)text.Children[0], (Label)text.Children[1], toggle);
    }

    /// <summary>A row whose parent switch is off is greyed and says what it needs.</summary>
    private static void SetAvailable(SwitchRow row, bool available, string description, string unavailable)
    {
        row.Toggle.IsEnabled = available;
        row.Description.Text = available ? description : unavailable;
        SemanticProperties.SetHint(row.Toggle, row.Description.Text);
        if (available)
        {
            row.Title.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Foreground, ReaderTheme.DarkForeground);
            ReaderTheme.Metadata(row.Description);
            return;
        }
        row.Title.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.DisabledForeground, ReaderTheme.DarkDisabledForeground);
        row.Description.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.DisabledForeground, ReaderTheme.DarkDisabledForeground);
    }

    private static Border BlockedNotice()
    {
        var icon = new Image { WidthRequest = 20, HeightRequest = 20, VerticalOptions = LayoutOptions.Start };
        ReaderTheme.SetIcon(icon, "alert");
        AutomationProperties.SetIsInAccessibleTree(icon, false);
        var text = new Label { Text = AppStrings.SettingsNotificationsBlocked, FontSize = 13 };
        text.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Danger, ReaderTheme.DarkDanger);
        var content = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 8 };
        content.Add(icon);
        content.Add(text, 1);
        var notice = new Border
        {
            Content = content, Padding = 12, StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 6 }
        };
        notice.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.DangerSurface, ReaderTheme.DarkDangerSurface);
        return notice;
    }

    /// <summary>
    /// Shows the stored check settings: a switch whose parent is off is greyed and off, and notifications show off
    /// while Android blocks them. Reading the nested settings also saves them as off under an off parent.
    /// </summary>
    private void UpdateChecks()
    {
        if (requestingNotifications) return;
        var allowed = CheckNotifier.Enabled;
        if (allowed) notificationsDenied = false;
        var checking = ReaderPreferences.ScheduledChecks;
        var notifying = ReaderPreferences.CheckNotifications && allowed;
        updatingSwitches = true;
        refreshInterval.SelectedIndex = RefreshIntervals.Minutes.ToList().IndexOf(ReaderPreferences.EffectiveRefreshIntervalMinutes);
        notifications.Toggle.IsToggled = notifying;
        emptyNotifications.Toggle.IsToggled = notifying && ReaderPreferences.EmptyCheckNotifications;
        updatingSwitches = false;
        SetAvailable(notifications, checking, AppStrings.SettingsNotificationsDescription, AppStrings.SettingsNotificationsNeedChecks);
        SetAvailable(emptyNotifications, notifying, AppStrings.SettingsEmptyNotificationsDescription,
            AppStrings.SettingsEmptyNotificationsNeedNotifications);
        notificationsBlocked.IsVisible = checking && !allowed && (notificationsDenied || ReaderPreferences.CheckNotifications);
    }

    private async Task EnableNotificationsAsync()
    {
        requestingNotifications = true;
        try
        {
            var allowed = await CheckNotifier.RequestAsync();
            ReaderPreferences.CheckNotifications = allowed;
            notificationsDenied = !allowed;
        }
        finally { requestingNotifications = false; }
        UpdateChecks();
        if (notificationsDenied) SemanticScreenReader.Default.Announce(AppStrings.SettingsNotificationsBlocked);
    }

    private void WindowResumed(object? sender, EventArgs args) => UpdateChecks();

    private static VerticalStackLayout Section(string title, params View[] content)
    {
        var heading = new Label { Text = title, FontSize = 13, FontAttributes = FontAttributes.Bold, Margin = new Thickness(8, 14, 8, 4) };
        heading.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        var body = new VerticalStackLayout { Spacing = 10 };
        foreach (var view in content) body.Add(view);
        var card = ReaderTheme.Panel(body, 16);
        card.StrokeThickness = 0;
        card.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 12 };
        return new VerticalStackLayout { Children = { heading, card } };
    }

    private static async Task OpenRepositoryAsync()
    {
        var uri = new Uri("https://github.com/iricigor/OBK");
        try
        {
            if (await Launcher.TryOpenAsync(uri)) return;
        }
        catch (global::Android.Content.ActivityNotFoundException)
        {
            // A handler may disappear between discovery and launch; retry without discovery.
        }
        if (!await Browser.OpenAsync(uri, BrowserLaunchMode.External))
            throw new ObkException(AppStrings.ErrorNoAppForLink);
    }

    private static UpdateService CreateUpdateService() => new(Path.Combine(FileSystem.CacheDirectory, "updates"));

    private void SetUpdateStatus(string text)
    {
        updateStatus.Text = text;
        SemanticScreenReader.Default.Announce(text);
    }

    private async Task PerformUpdateAsync(Func<CancellationToken, Task> action)
    {
        if (Busy) return;
        using var cancellation = new CancellationTokenSource();
        updateCancellation = cancellation;
        checkUpdate.IsEnabled = installUpdate.IsEnabled = false;
        cancelUpdate.IsVisible = updateProgress.IsVisible = updateProgress.IsRunning = true;
        try { await action(cancellation.Token); }
        catch (OperationCanceledException) { SetUpdateStatus(AppStrings.UpdateCancelled); }
        catch (Exception error) when (error is ObkException or IOException or UnauthorizedAccessException)
        {
            SetUpdateStatus(error.Message);
            await DisplayAlertAsync(AppStrings.UpdateFailedTitle, error.Message, AppStrings.AlertOkButton);
        }
        finally
        {
            updateCancellation = null;
            checkUpdate.IsEnabled = installUpdate.IsEnabled = true;
            cancelUpdate.IsVisible = updateProgress.IsVisible = updateProgress.IsRunning = false;
        }
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        UpdateChecks();
        // Returning from Android settings resumes the window without a new Appearing event.
        if (Window is not { } window) return;
        window.Resumed -= WindowResumed;
        window.Resumed += WindowResumed;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (Window is { } window) window.Resumed -= WindowResumed;
        updateCancellation?.Cancel();
    }

}
