using Microsoft.Maui.Controls.Shapes;
using Microsoft.Maui.Layouts;
using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

/// <summary>The read-only events agenda: the child's upcoming dates first, with school-wide and past events on request.</summary>
internal sealed class EventsPage : ContentPage
{
    private readonly ReaderSession session;
    private readonly ReaderPage reader;
    private readonly VerticalStackLayout records = new() { Padding = new Thickness(12, 4, 12, 12), Spacing = 8 };
    private readonly Entry search = new()
    {
        ReturnType = ReturnType.Done, ClearButtonVisibility = ClearButtonVisibility.Never,
        BackgroundColor = Colors.Transparent, VerticalOptions = LayoutOptions.Center, Placeholder = SharedStrings.EventsSearch
    };
    private readonly ImageButton clearSearch = ReaderTheme.Icon("close", AppStrings.ReaderClearSearch);
    private readonly ImageButton searchIcon = ReaderTheme.Icon("search", SharedStrings.EventsSearch);
    private readonly ReaderChildPicker childPicker;
    private readonly Border searchPanel;
    private readonly IDispatcherTimer searchTimer;
    private readonly ReaderFooter footer;
    private readonly Label status = ReaderTheme.Metadata(new Label
    {
        FontSize = 12, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation,
        VerticalOptions = LayoutOptions.Center
    });
    private readonly ImageButton refresh = ReaderTheme.Icon("refresh", AppStrings.ReaderRefreshAll);
    private readonly ActivityIndicator activity = new() { IsVisible = false, InputTransparent = true };
    private IReadOnlyList<ChildEvents> children = [];
    private (string Url, string Username)[] scopeKeys = [];
    private bool showAll;
    private bool showPast;
    private int loadVersion;

    internal EventsPage(ReaderSession session, ReaderPage reader, bool showAll = false, bool showPast = false, string query = "")
    {
        this.session = session;
        this.reader = reader;
        this.showAll = showAll;
        this.showPast = showPast;
        search.Text = query;
        Title = SharedStrings.EventsTitle;
        NavigationPage.SetHasNavigationBar(this, false);
        var menu = ReaderTheme.Icon("menu", AppStrings.ReaderNavigationMenu);
        menu.Clicked += (_, _) => reader.OpenMenu();
        footer = new(this, status, activity);
        childPicker = new(reader, async () =>
        {
            if (reader.AccountsAvailable) await Navigation.PushAsync(reader.CreateAccountPickerPage());
        });
        refresh.Clicked += async (_, _) =>
        {
            if (!reader.AccountsAvailable) return;
            refresh.IsEnabled = childPicker.IsEnabled = menu.IsEnabled = footer.Language.IsEnabled = false;
            status.Text = AppStrings.ReaderRefreshAll;
            activity.IsRunning = activity.IsVisible = true;
            try { await reader.RefreshAccountsAsync(); }
            finally
            {
                activity.IsRunning = activity.IsVisible = false;
                menu.IsEnabled = footer.Language.IsEnabled = true;
                await LoadAsync();
            }
        };
        var searchContent = new Grid { ColumnDefinitions = [new(56), new(GridLength.Star), new(GridLength.Auto), new(48)] };
        searchContent.Add(search, 1);
        searchContent.Add(clearSearch, 2);
        searchContent.Add(searchIcon, 3);
        clearSearch.IsVisible = !string.IsNullOrEmpty(query);
        searchPanel = ReaderTheme.Panel(searchContent, 0);
        searchPanel.HeightRequest = 48;
        searchPanel.VerticalOptions = LayoutOptions.Center;
        searchPanel.StrokeShape = new RoundRectangle { CornerRadius = 24 };
        var focusSearch = new TapGestureRecognizer();
        focusSearch.Tapped += (_, _) => search.Focus();
        searchPanel.GestureRecognizers.Add(focusSearch);
        var searchContainer = new Grid { MinimumHeightRequest = 56, IsClippedToBounds = false };
        searchContainer.Add(searchPanel);
        searchContainer.Add(childPicker);
        searchTimer = Dispatcher.CreateTimer();
        searchTimer.Interval = TimeSpan.FromMilliseconds(200);
        searchTimer.IsRepeating = false;
        searchTimer.Tick += (_, _) => RenderRows();
        search.TextChanged += (_, _) =>
        {
            clearSearch.IsVisible = !string.IsNullOrEmpty(search.Text);
            UpdateSearchAppearance();
            searchTimer.Stop();
            if (string.IsNullOrWhiteSpace(search.Text)) RenderRows();
            else searchTimer.Start();
        };
        search.Focused += (_, _) => UpdateSearchAppearance();
        search.Unfocused += (_, _) => UpdateSearchAppearance();
        search.Completed += (_, _) => search.Unfocus();
        search.HandlerChanged += (_, _) =>
        {
            if (search.Handler?.PlatformView is global::Android.Widget.EditText native) native.Background = null;
        };
        clearSearch.Clicked += (_, _) => { search.Text = ""; search.Focus(); };
        searchIcon.Clicked += (_, _) => search.Focus();
        var header = new Grid { ColumnDefinitions = [new(48), new(GridLength.Star), new(48)], Padding = new Thickness(8, 12), ColumnSpacing = 4 };
        header.Add(menu);
        header.Add(searchContainer, 1);
        header.Add(refresh, 2);
        var info = ReaderTheme.Icon("info", SharedStrings.EventsScopeHelp);
        info.Clicked += async (_, _) => await DisplayAlertAsync(SharedStrings.EventsShowAll, SharedStrings.EventsScopeHelp,
            AppStrings.AlertOkButton);
        var all = new Grid { ColumnDefinitions = [new(GridLength.Star), new(48)] };
        all.Add(Toggle(SharedStrings.EventsShowAll, showAll, value => { this.showAll = value; RenderRows(); }));
        all.Add(info, 1);
        var switches = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)] };
        switches.Add(all);
        switches.Add(Toggle(SharedStrings.EventsShowPast, showPast, value => { this.showPast = value; RenderRows(); }), 1);
        var toolbar = new VerticalStackLayout
        {
            Spacing = 4, Children = { header, new VerticalStackLayout
            {
                Padding = new Thickness(12, 0), Spacing = 0,
                Children = { switches }
            } }
        };
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        layout.Add(toolbar);
        layout.Add(new ScrollView { Content = records }, 0, 1);
        layout.Add(footer, 0, 2);
        Content = layout;
        ReaderTheme.Apply(this);
        UpdateSearchAppearance();
    }

    internal EventsPage Rebuild(ReaderPage next) => new(session, next, showAll, showPast, search.Text ?? "");

    private void UpdateSearchAppearance()
    {
        var active = search.IsFocused || !string.IsNullOrWhiteSpace(search.Text);
        searchPanel.SetAppTheme<Brush>(Border.StrokeProperty,
            new SolidColorBrush(active ? ReaderTheme.Accent : ReaderTheme.Stroke),
            new SolidColorBrush(active ? ReaderTheme.DarkAccent : ReaderTheme.DarkStroke));
    }

    private static Grid Toggle(string label, bool selected, Action<bool> changed)
    {
        var toggle = new CheckBox { IsChecked = selected, MinimumWidthRequest = 48, MinimumHeightRequest = 48 };
        toggle.SetAppThemeColor(CheckBox.ColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetDescription(toggle, label);
        toggle.CheckedChanged += (_, args) => changed(args.Value);
        var caption = new Label { Text = label, VerticalOptions = LayoutOptions.Center, LineBreakMode = LineBreakMode.WordWrap };
        AutomationProperties.SetIsInAccessibleTree(caption, false);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => toggle.IsChecked = !toggle.IsChecked;
        caption.GestureRecognizers.Add(tap);
        var row = new Grid { ColumnDefinitions = [new(48), new(GridLength.Star)], MinimumHeightRequest = 48 };
        row.Add(toggle);
        row.Add(caption, 1);
        return row;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        searchTimer.Stop();
        footer.DismissHelp();
    }

    internal async Task LoadAsync()
    {
        var version = ++loadVersion;
        var accounts = reader.ScopeAccounts.ToArray();
        var keys = accounts.Select(account => (account.Url, account.Username)).ToArray();
        if (!scopeKeys.SequenceEqual(keys))
        {
            scopeKeys = keys;
            children = [];
            records.Children.Clear();
        }
        var loaded = await Task.Run(() => ChildEvents.Load(session.Store, accounts));
        if (version != loadVersion) return;
        children = loaded;
        childPicker.Update();
        var snapshots = children.Select(child => child.Archive?.Snapshot).OfType<EventSnapshot>().ToArray();
        status.Text = accounts.Length == 0 ? AppStrings.ReaderStatusNoAccounts :
            snapshots.Length == 0 ? AppStrings.ReaderStatusNoArchive :
            ReaderPage.ArchiveStatus(snapshots.Min(snapshot => snapshot.DownloadedAt).ToString("O"));
        childPicker.IsEnabled = refresh.IsEnabled = !activity.IsRunning && accounts.Length > 0;
        RenderRows();
    }

    private void RenderRows()
    {
        records.Children.Clear();
        var agenda = EventAgenda.Build(children, showAll, showPast, search.Text ?? "", DateOnly.FromDateTime(DateTime.Today));
        foreach (var notice in agenda.Notices)
            records.Add(ReaderTheme.Metadata(new Label { Text = notice, FontSize = 12, LineBreakMode = LineBreakMode.WordWrap }));
        if (!agenda.HasRows && agenda.EmptyText.Length > 0)
            records.Add(ReaderTheme.Metadata(new Label { Text = agenda.EmptyText, LineBreakMode = LineBreakMode.WordWrap }));
        string? group = null;
        foreach (var row in agenda.Rows)
        {
            if (row.Group != group)
            {
                group = row.Group;
                var heading = new Label { Text = group, FontSize = 13, FontAttributes = FontAttributes.Bold, Margin = new Thickness(4, 8, 4, 0) };
                heading.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
                SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
                records.Add(heading);
            }
            records.Add(CreateRow(row));
        }
        ReaderTheme.Apply(records);
    }

    private View CreateRow(EventAgendaRow row)
    {
        var title = new Grid { ColumnDefinitions = [new(24), new(GridLength.Star)] };
        title.Add(ReaderTheme.Apply(new Label
        {
            Text = row.Title, FontSize = 15, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap
        }), 1);
        if (row.Event.Type.Length > 0)
        {
            var typeIcon = new Image { WidthRequest = 20, HeightRequest = 20, VerticalOptions = LayoutOptions.Center };
            ReaderTheme.SetIcon(typeIcon, "events");
            SemanticProperties.SetDescription(typeIcon, row.Event.Type);
            title.Add(typeIcon);
        }
        var metadata = new Grid
        {
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star)],
            ColumnSpacing = row.TeacherInitialsText.Length > 0 ? 6 : 0
        };
        if (row.TeacherInitialsText.Length > 0)
        {
            var badge = new Border
            {
                Content = ReaderTheme.Metadata(new Label
                {
                    Text = row.TeacherInitialsText, FontSize = 12, MaximumWidthRequest = 110,
                    LineBreakMode = LineBreakMode.WordWrap
                }),
                Padding = new Thickness(6, 1), StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                VerticalOptions = LayoutOptions.Start
            };
            badge.SetAppTheme<Brush>(Border.StrokeProperty,
                new SolidColorBrush(ReaderTheme.Stroke), new SolidColorBrush(ReaderTheme.DarkStroke));
            metadata.Add(badge);
        }
        metadata.Add(ReaderTheme.Metadata(new Label
        {
            Text = string.Join(" \u00B7 ", new[] { row.DateText, row.Summary }.Where(text => text.Length > 0)),
            FontSize = 12, LineBreakMode = LineBreakMode.WordWrap, VerticalOptions = LayoutOptions.Center
        }), 1);
        var body = new VerticalStackLayout
        {
            Padding = new Thickness(12, 8), Spacing = 4,
            Children =
            {
                title, metadata
            }
        };
        if (row.HasOwners) body.Add(Owners(row.Owners));
        body.InputTransparent = true;
        AutomationProperties.SetIsInAccessibleTree(body, false);
        var open = new Button { BackgroundColor = Colors.Transparent, BorderColor = Colors.Transparent, MinimumHeightRequest = 48 };
        SemanticProperties.SetDescription(open, row.AccessibleName);
        SemanticProperties.SetHint(open, SharedStrings.EventsOpenDetails);
        open.Clicked += async (_, _) =>
        {
            if (Navigation.NavigationStack.LastOrDefault() == this) await Navigation.PushAsync(new EventDetailPage(row));
        };
        var target = new Grid();
        target.Add(body);
        target.Add(open);
        return ReaderTheme.Panel(target, 0);
    }

    /// <summary>Child chips: filled in the child's colour when the event concerns the child, outlined when only listed.</summary>
    internal static FlexLayout Owners(IReadOnlyList<EventOwner> owners)
    {
        var chips = new FlexLayout { Direction = FlexDirection.Row, Wrap = FlexWrap.Wrap, AlignItems = FlexAlignItems.Center };
        foreach (var owner in owners)
        {
            var colors = ReaderTheme.AvatarColors[AvatarPresentation.PaletteIndex(owner.Account.Url + "|" + owner.Account.Username)];
            var label = new Label
            {
                Text = owner.Name, FontSize = 12, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation,
                FontAttributes = owner.Concerns ? FontAttributes.Bold : FontAttributes.None
            };
            var chip = new Border
            {
                Content = label, Padding = new Thickness(8, 2), Margin = new Thickness(0, 0, 6, 4),
                StrokeThickness = owner.Concerns ? 0 : 1, StrokeShape = new RoundRectangle { CornerRadius = 10 }
            };
            if (owner.Concerns)
            {
                chip.SetAppThemeColor(VisualElement.BackgroundColorProperty,
                    Color.FromArgb(colors.LightBackground), Color.FromArgb(colors.DarkBackground));
                label.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb(colors.LightText), Color.FromArgb(colors.DarkText));
            }
            else
            {
                chip.BackgroundColor = Colors.Transparent;
                chip.SetAppTheme<Brush>(Border.StrokeProperty,
                    new SolidColorBrush(ReaderTheme.Stroke), new SolidColorBrush(ReaderTheme.DarkStroke));
                ReaderTheme.Metadata(label);
            }
            SemanticProperties.SetDescription(chip, owner.AccessibleName);
            chips.Add(chip);
        }
        return chips;
    }
}
