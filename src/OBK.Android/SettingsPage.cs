using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class SettingsPage : ContentPage
{
    private static readonly AppTheme[] Themes = [AppTheme.Unspecified, AppTheme.Light, AppTheme.Dark];
    private readonly Button checkUpdate = SettingsAction(new Button { Text = AppStrings.UpdateCheck });
    private readonly Button installUpdate = ReaderTheme.Primary(SettingsAction(new Button { Text = AppStrings.UpdateInstall, IsVisible = false }));
    private readonly Label updateStatus = ReaderTheme.Metadata(new Label { Text = AppStrings.UpdateManualNotice });
    private readonly ActivityIndicator updateProgress = new() { IsVisible = false };
    private readonly UpdateIndicatorView checkUpdateIndicator;
    private readonly Picker refreshInterval = new() { Title = SharedStrings.RefreshInterval, MinimumHeightRequest = 48 };
    private readonly SwitchRow alwaysRefreshAllChildren =
        CreateSwitchRow(AppStrings.SettingsAlwaysRefreshAllChildren, AppStrings.SettingsAlwaysRefreshAllChildrenDescription);
    private readonly SwitchRow notifications = CreateSwitchRow(AppStrings.SettingsNotifications, AppStrings.SettingsNotificationsDescription);
    private readonly SwitchRow emptyNotifications =
        CreateSwitchRow(AppStrings.SettingsEmptyNotifications, AppStrings.SettingsEmptyNotificationsDescription);
    private readonly SwitchRow translation =
        CreateSwitchRow(SharedStrings.TranslationSettings, SharedStrings.TranslationSettingsDescription);
    private readonly VerticalStackLayout notificationsBlocked = new() { Spacing = 8, IsVisible = false };
    private PlayUpdateManager? updates;
    private bool notificationsDenied;
    private bool requestingNotifications;
    private bool updatingSwitches;
    private readonly List<SettingsGroup> groups = [];
    private sealed record SettingsGroup(string Title, Func<string> Summary, Button Header,
        VerticalStackLayout Body, Image Chevron, UpdateIndicatorView? Indicator);
    internal bool Busy => updates?.Busy == true || requestingNotifications;

    private sealed record SwitchRow(Grid View, Label Title, Label Description, Switch Toggle);
    private sealed record GradeRow(Login? Owner, Grid View, Switch? Toggle, HorizontalStackLayout Controls,
        Entry Offset, Button Decrease, Button Increase);

    private readonly CheckBox companionTip = new() { MinimumHeightRequest = 48, MinimumWidthRequest = 48 };

    public SettingsPage(IReadOnlyList<Login> accounts, Func<Task> scanAccount)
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
                UpdateGroups();
            });
        var readingSize = ReaderTheme.Segmented(
            [AppStrings.SettingsReadingSizeSmall, AppStrings.SettingsReadingSizeMedium, AppStrings.SettingsReadingSizeLarge],
            Math.Max(0, Array.IndexOf(ReaderPreferences.ReadingSizes, ReaderPreferences.ReadingSize)),
            index => { ReaderPreferences.SetReadingSize(ReaderPreferences.ReadingSizes[index]); UpdateGroups(); });
        var density = ReaderTheme.Segmented(
            [AppStrings.SettingsListDensityCompact, AppStrings.SettingsListDensityRelaxed],
            Math.Max(0, Array.IndexOf(ReaderPreferences.ListDensities, ReaderPreferences.ListDensity)),
            index => { ReaderPreferences.SetListDensity(ReaderPreferences.ListDensities[index]); UpdateGroups(); });
        var pdfMode = ReaderTheme.Segmented(
            [SharedStrings.PdfFirstPage, SharedStrings.PdfFullDocument], (int)ReaderPreferences.PdfDisplayMode,
            index => ReaderPreferences.PdfDisplayMode = (PdfDisplayMode)index);
        alwaysRefreshAllChildren.Toggle.IsToggled = ReaderPreferences.AlwaysRefreshAllChildren;
        alwaysRefreshAllChildren.Toggle.Toggled += (_, args) =>
            ReaderPreferences.AlwaysRefreshAllChildren = args.Value;
        translation.Toggle.IsToggled = ReaderPreferences.MessageTranslationEnabled;
        translation.Toggle.Toggled += (_, args) => ReaderPreferences.MessageTranslationEnabled = args.Value;
        translation.View.IsVisible = MessageTranslation.TargetCodes.Contains(LanguageSettings.Code);
        AddHelp(alwaysRefreshAllChildren, AppStrings.SettingsAlwaysRefreshAllChildrenDescription);
        AddHelp(translation, SharedStrings.TranslationSettingsDescription);
        AddHelp(notifications, AppStrings.SettingsNotificationsDescription + "\n\n" + AppStrings.SettingsChecksNote);
        AddHelp(emptyNotifications, AppStrings.SettingsEmptyNotificationsDescription);
        var repository = CreateAboutLink(SharedStrings.RepositoryLink, "https://github.com/iricigor/OBK");
        var googlePlay = CreateAboutLink(AppStrings.SettingsGooglePlayLink,
            "https://play.google.com/store/apps/details?id=online.igor.iric.obk");
        checkUpdate.Clicked += async (_, _) =>
        {
            if (!requestingNotifications && updates is not null) await updates.CheckAsync();
        };
        installUpdate.Clicked += async (_, _) =>
        {
            if (!requestingNotifications && updates is not null) await updates.CompleteAsync();
        };
        checkUpdateIndicator = new UpdateIndicatorView(checkUpdate);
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
        var intervalChevron = new Image { WidthRequest = 18, HeightRequest = 18,
            VerticalOptions = LayoutOptions.Center, InputTransparent = true };
        ReaderTheme.SetIcon(intervalChevron, "chevron_down");
        AutomationProperties.SetIsInAccessibleTree(intervalChevron, false);
        refreshInterval.WidthRequest = 100 * (Platform.AppContext.Resources?.Configuration?.FontScale ?? 1);
        var intervalControl = new Grid { ColumnDefinitions = [new(GridLength.Star), new(18)] };
        intervalControl.Add(refreshInterval);
        intervalControl.Add(intervalChevron, 1);
        var openInterval = new TapGestureRecognizer();
        openInterval.Tapped += (_, _) => refreshInterval.Focus();
        intervalControl.GestureRecognizers.Add(openInterval);
        var intervalRow = new Grid
        {
            ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(48)],
            ColumnSpacing = 8, MinimumHeightRequest = 48
        };
        intervalRow.Add(new Label { Text = SharedStrings.RefreshInterval, FontSize = 15,
            FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center });
        intervalRow.Add(intervalControl, 1);
        intervalRow.Add(Help(SharedStrings.RefreshInterval,
            () => AppStrings.SettingsChecksDescription + "\n\n" + AppStrings.SettingsChecksNote), 2);
        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(12, 12), Spacing = 4,
                Children =
                {
                    Group(AppStrings.SettingsSectionReading, ReaderTheme.ChildrenSection, ReadingSummary,
                        ReadingRow(AppStrings.SettingsAppearance, appearance, AppStrings.SettingsThemeExplanation),
                        ReadingRow(AppStrings.SettingsReadingSize, readingSize, AppStrings.SettingsReadingSizeDescription),
                        ReadingRow(AppStrings.SettingsListDensity, density, AppStrings.SettingsListDensityDescription),
                        ReadingRow(SharedStrings.PdfDisplaySetting, pdfMode), translation.View),
                    Group(AppStrings.SettingsChildrenSync, ReaderTheme.SchoolSection,
                        () => RefreshIntervals.Label(ReaderPreferences.EffectiveRefreshIntervalMinutes) + " · " + SharedStrings.GradeEstimationTitle,
                        Section(AppStrings.SettingsRefresh, alwaysRefreshAllChildren.View), GradeSettings(accounts),
                        Section(AppStrings.SettingsSectionChecks,
                            intervalRow, notifications.View, notificationsBlocked, emptyNotifications.View)),
                    Group(AppStrings.ReaderDrawerApplication, ReaderTheme.ApplicationSection,
                        () => Localized.Format(AppStrings.UpdateInstalledVersion, AppInfo.Current.VersionString) + " · " + AppStrings.CompanionSection,
                        Section(AppStrings.UpdateHeading,
                            updateStatus, updateProgress, checkUpdateIndicator, installUpdate),
                        CompanionSection(scanAccount),
                        Section(AppStrings.SettingsSectionAbout, repository, googlePlay))
                }
            }
        };
        UpdateGroups();
        ReaderTheme.Apply(this);
    }

    private string ReadingSummary()
    {
        var theme = Application.Current!.UserAppTheme switch
        {
            AppTheme.Light => AppStrings.SettingsThemeLight,
            AppTheme.Dark => AppStrings.SettingsThemeDark,
            _ => AppStrings.SettingsThemeSystem
        };
        var size = ReaderPreferences.ReadingSize switch
        {
            "Small" => AppStrings.SettingsReadingSizeSmall,
            "Large" => AppStrings.SettingsReadingSizeLarge,
            _ => AppStrings.SettingsReadingSizeMedium
        };
        var density = ReaderPreferences.CompactDensity ? AppStrings.SettingsListDensityCompact : AppStrings.SettingsListDensityRelaxed;
        return $"{theme} · {size} · {density}";
    }

    private Grid Group(string title, ReaderTheme.DrawerSectionColors colors, Func<string> summary, params View[] sections)
    {
        var header = ReaderTheme.StartAlignedButton(new Button
        {
            MinimumHeightRequest = 64, Padding = new Thickness(12, 8), FontSize = 15,
            LineBreakMode = LineBreakMode.WordWrap
        });
        var chevron = new Image { WidthRequest = 20, HeightRequest = 20, InputTransparent = true,
            VerticalOptions = LayoutOptions.Center, Margin = new Thickness(0, 0, 12, 0) };
        ReaderTheme.SetIcon(chevron, "chevron_down");
        AutomationProperties.SetIsInAccessibleTree(chevron, false);
        var headerRow = new Grid();
        chevron.HorizontalOptions = LayoutOptions.End;
        var indicator = title == AppStrings.ReaderDrawerApplication ? new UpdateIndicatorView(header, 48) : null;
        header.Padding = new Thickness(12, 8, indicator is null ? 44 : 72, 8);
        headerRow.Add(indicator is not null ? indicator : header);
        headerRow.Add(chevron);
        var body = new VerticalStackLayout { Padding = new Thickness(12, 0, 12, 12), Spacing = 12, IsVisible = false };
        foreach (var section in sections) body.Add(section);
        var content = new VerticalStackLayout { Spacing = 0, Children = { headerRow, body } };
        var rail = new ContentView { InputTransparent = true };
        rail.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb(colors.Rail), Color.FromArgb(colors.DarkRail));
        AutomationProperties.SetIsInAccessibleTree(rail, false);
        var group = new Grid { ColumnDefinitions = [new(6), new(GridLength.Star)] };
        group.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb(colors.Tint), Color.FromArgb(colors.DarkTint));
        group.Add(rail);
        group.Add(content, 1);
        var state = new SettingsGroup(title, summary, header, body, chevron, indicator);
        groups.Add(state);
        header.Clicked += (_, _) =>
        {
            var open = !body.IsVisible;
            foreach (var item in groups) item.Body.IsVisible = item == state && open;
            UpdateGroups();
        };
        return group;
    }

    private void UpdateGroups()
    {
        foreach (var group in groups)
        {
            var expanded = group.Body.IsVisible;
            group.Header.Text = group.Title + "\n" + group.Summary();
            ReaderTheme.SetDrawerItemSelected(group.Header, expanded);
            group.Chevron.Rotation = expanded ? 180 : 0;
            group.Indicator?.Update(updates?.HasAvailableUpdate == true);
            var update = group.Indicator is not null && updates?.HasAvailableUpdate == true ? ", " + AppStrings.UpdateAvailable : "";
            SemanticProperties.SetDescription(group.Header, group.Header.Text + ", " +
                (expanded ? AppStrings.ReaderGroupExpanded : AppStrings.ReaderGroupCollapsed) + update);
            SemanticProperties.SetHint(group.Header, AppStrings.ReaderGroupHint);
        }
    }

    private ImageButton Help(string title, Func<string> description)
    {
        var info = ReaderTheme.Icon("info", title);
        info.Clicked += async (_, _) => await DisplayAlertAsync(title, description(), AppStrings.AlertOkButton);
        return info;
    }

    private Grid ReadingRow(string title, View control, string? description = null)
    {
        var label = new Label { Text = title, FontSize = 15, FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center };
        var row = new Grid
        {
            ColumnDefinitions = [new(GridLength.Star), new(new GridLength(2, GridUnitType.Star)), new(48)],
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)],
            ColumnSpacing = 8, RowSpacing = 4, MinimumHeightRequest = 48
        };
        row.Add(label);
        row.Add(control, 1);
        if (description is not null) row.Add(Help(title, () => description), 2);
        row.SizeChanged += (_, _) =>
        {
            var fontScale = Platform.AppContext.Resources?.Configuration?.FontScale ?? 1;
            var stacked = row.Width < 300 * fontScale;
            Grid.SetColumn(control, stacked ? 0 : 1);
            Grid.SetRow(control, stacked ? 1 : 0);
            Grid.SetColumnSpan(control, stacked ? 3 : 1);
            Grid.SetColumnSpan(label, stacked ? 2 : 1);
        };
        return row;
    }

    private static Button SettingsAction(Button button)
    {
        ReaderTheme.StartAlignedButton(button);
        button.MinimumHeightRequest = 48;
        button.CornerRadius = 6;
        button.Padding = new Thickness(12, 8);
        button.FontSize = 14;
        button.LineBreakMode = LineBreakMode.WordWrap;
        button.BorderWidth = 1;
        button.SetAppThemeColor(Button.BackgroundColorProperty, ReaderTheme.Surface, ReaderTheme.DarkSurface);
        button.SetAppThemeColor(Button.BorderColorProperty, ReaderTheme.Stroke, ReaderTheme.DarkStroke);
        return button;
    }

    private Grid HelpTitle(string title, string description) => HelpTitle(title, () => description);

    private Grid HelpTitle(string title, Func<string> description)
    {
        var row = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        var heading = new Label { Text = title, FontSize = 12, FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center };
        heading.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        row.Add(heading);
        row.Add(Help(title, description), 1);
        return row;
    }

    private void AddHelp(SwitchRow row, string description) => AddHelp(row, () => description);

    private void AddHelp(SwitchRow row, Func<string> description)
    {
        row.View.ColumnDefinitions.Add(new(GridLength.Auto));
        row.View.Add(Help(row.Title.Text, description), 2);
    }

    private View CompanionSection(Func<Task> scanAccount)
    {
        var scan = SettingsAction(new Button { Text = AppStrings.SignInScanFromPc });
        scan.Clicked += async (_, _) =>
        {
            if (Busy) return;
            scan.IsEnabled = false;
            try { await scanAccount(); }
            finally { scan.IsEnabled = true; }
        };
        SemanticProperties.SetDescription(companionTip, AppStrings.CompanionShowTip);
        companionTip.IsChecked = ReaderPreferences.ShowCompanionTip;
        companionTip.CheckedChanged += (_, args) => ReaderPreferences.ShowCompanionTip = args.Value;
        var tipLabel = new Label { Text = AppStrings.CompanionShowTip, VerticalOptions = LayoutOptions.Center };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => companionTip.IsChecked = !companionTip.IsChecked;
        tipLabel.GestureRecognizers.Add(tap);
        var row = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)], ColumnSpacing = 8 };
        row.Add(companionTip);
        row.Add(tipLabel, 1);
        return Section(HelpTitle(AppStrings.CompanionSection, AppStrings.CompanionHint),
            scan, SettingsAction(CompanionGuide.Link(this)), row);
    }

    private View GradeSettings(IReadOnlyList<Login> accounts)
    {
        var master = CreateSwitchRow(SharedStrings.GradeEstimationEnabled, "");
        var perChild = CreateSwitchRow(SharedStrings.GradeEstimationPerChild, "");
        AddHelp(perChild, SharedStrings.GradeEstimationPerChildDescription);
        ToolTipProperties.SetText(master.Toggle, SharedStrings.MarksEstimatedNotice);
        SemanticProperties.SetHint(master.Toggle, SharedStrings.MarksEstimatedNotice);
        ToolTipProperties.SetText(perChild.Toggle, SharedStrings.GradeEstimationPerChildDescription);
        SemanticProperties.SetHint(perChild.Toggle, SharedStrings.GradeEstimationPerChildDescription);
        var rowHost = new VerticalStackLayout { Spacing = 4 };
        var error = new Label { FontSize = 12, IsVisible = false };
        var settings = ReaderPreferences.GradeEstimation;
        AddHelp(master, () => SharedStrings.MarksEstimatedNotice + "\n\n" + SharedStrings.GradeEstimationRange + "\n" +
            Localized.Format(SharedStrings.GradeEstimationPreview, GradeScale.Format(1 + settings.Shared.Offset)));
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
            var label = new Label { Text = name, FontSize = 15,
                LineBreakMode = LineBreakMode.WordWrap,
                VerticalOptions = LayoutOptions.Center };
            ToolTipProperties.SetText(label, owner?.SchoolName is { } school ? name + "\n" + school : name);
            var toggle = owner is not null ? new Switch { VerticalOptions = LayoutOptions.Center, ThumbColor = Colors.White } : null;
            if (toggle is not null)
            {
                toggle.SetAppThemeColor(Switch.OnColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
                SemanticProperties.SetDescription(toggle, name);
            }
            var offset = new Entry { Keyboard = Keyboard.Numeric, WidthRequest = 64, MinimumHeightRequest = 48,
                HorizontalTextAlignment = TextAlignment.Center };
            SemanticProperties.SetDescription(offset, owner is not null ? name + ": " + SharedStrings.GradeEstimationOffset : name);
            var decrease = new Button { Text = "-", MinimumWidthRequest = 48, WidthRequest = 48, MinimumHeightRequest = 48, Padding = 0 };
            var increase = new Button { Text = "+", MinimumWidthRequest = 48, WidthRequest = 48, MinimumHeightRequest = 48, Padding = 0 };
            SemanticProperties.SetDescription(decrease, name + ": " + SharedStrings.GradeEstimationDecrease);
            SemanticProperties.SetDescription(increase, name + ": " + SharedStrings.GradeEstimationIncrease);
            var controls = new HorizontalStackLayout { Spacing = 4, Children = { decrease, offset, increase } };
            var row = new Grid
            {
                ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)],
                ColumnSpacing = 4, MinimumHeightRequest = 48,
                RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)], RowSpacing = 4
            };
            row.Add(label);
            if (toggle is not null) row.Add(toggle, 1);
            row.Add(controls, 2);
            row.SizeChanged += (_, _) =>
            {
                var fontScale = Platform.AppContext.Resources?.Configuration?.FontScale ?? 1;
                offset.WidthRequest = 64 * fontScale;
                var stacked = row.Width < 300 * fontScale;
                Grid.SetColumn(controls, stacked ? 0 : 2);
                Grid.SetRow(controls, stacked ? 1 : 0);
                Grid.SetColumnSpan(controls, stacked ? 3 : 1);
                controls.HorizontalOptions = LayoutOptions.End;
            };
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
                UpdateGroups();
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
            ReaderTheme.Metadata(new Label { Text = description, FontSize = 12, IsVisible = false })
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
        row.Description.IsVisible = !available && !string.IsNullOrEmpty(unavailable);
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
        UpdateGroups();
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
        var heading = new Label { Text = title, FontSize = 12, FontAttributes = FontAttributes.Bold };
        heading.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        return Section(heading, content);
    }

    private static VerticalStackLayout Section(View heading, params View[] content)
    {
        var body = new VerticalStackLayout { Spacing = 4 };
        foreach (var view in content) body.Add(view);
        return new VerticalStackLayout { Spacing = 4, Children = { heading, body } };
    }

    private Button CreateAboutLink(string text, string url)
    {
        var uri = new Uri(url);
        var link = SettingsAction(new Button
        {
            Text = text,
            LineBreakMode = LineBreakMode.WordWrap,
            MinimumHeightRequest = 48,
            ContentLayout = new Button.ButtonContentLayout(Button.ButtonContentLayout.ImagePosition.Right, 12)
        });
        link.SetAppTheme<ImageSource>(Button.ImageSourceProperty,
            ImageSource.FromFile("external.png"), ImageSource.FromFile("external_dark.png"));
        SemanticProperties.SetHint(link, url);
        link.Clicked += async (_, _) =>
        {
            if (!link.IsEnabled) return;
            link.IsEnabled = false;
            try
            {
                await OpenExternalLinkAsync(uri);
            }
            catch (Exception error) when (error is ObkException or FeatureNotSupportedException)
            {
                await DisplayAlertAsync(text,
                    error is FeatureNotSupportedException ? AppStrings.ErrorNoAppForLink : error.Message,
                    AppStrings.AlertOkButton);
            }
            finally { link.IsEnabled = true; }
        };
        return link;
    }

    private static async Task OpenExternalLinkAsync(Uri uri)
    {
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

    private void UpdateAppUpdates()
    {
        var text = updates is null ? AppStrings.UpdateUnavailable : PlayUpdateClient.Text(updates.State);
        if (updateStatus.Text != text)
        {
            updateStatus.Text = text;
            SemanticScreenReader.Default.Announce(text);
        }
        checkUpdate.IsEnabled = !requestingNotifications && updates?.CanCheck == true;
        checkUpdateIndicator.Update(updates?.HasAvailableUpdate == true);
        installUpdate.IsVisible = updates?.CanRestart == true;
        updateProgress.IsVisible = updateProgress.IsRunning = updates?.Busy == true ||
            updates?.State is PlayUpdateState.Downloading or PlayUpdateState.Installing;
        UpdateGroups();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        companionTip.IsChecked = ReaderPreferences.ShowCompanionTip;
        UpdateChecks();
        if (updates is not null) updates.Changed -= UpdateAppUpdates;
        updates = (Platform.CurrentActivity as MainActivity)?.Updates;
        if (updates is not null) updates.Changed += UpdateAppUpdates;
        UpdateAppUpdates();
        // Returning from Android settings resumes the window without a new Appearing event.
        if (Window is not { } window) return;
        window.Resumed -= WindowResumed;
        window.Resumed += WindowResumed;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        if (Window is { } window) window.Resumed -= WindowResumed;
        if (updates is not null) updates.Changed -= UpdateAppUpdates;
        updates = null;
    }

}
