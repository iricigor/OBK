using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;
using System.Collections.ObjectModel;

namespace OBK.AndroidApp;

internal sealed class MarksPage : ContentPage
{
    private readonly ReaderSession session;
    private readonly ReaderPage reader;
    private readonly Entry search = new()
    {
        Placeholder = SharedStrings.MarksSearch, ReturnType = ReturnType.Done,
        ClearButtonVisibility = ClearButtonVisibility.Never, BackgroundColor = Colors.Transparent,
        VerticalOptions = LayoutOptions.Center
    };
    private readonly ImageButton clearSearch = ReaderTheme.Icon("close", AppStrings.ReaderClearSearch);
    private readonly ImageButton arrange = ReaderTheme.Icon("sliders", AppStrings.ReaderArrangeOptions);
    private readonly VerticalStackLayout arrangeOptions = new() { Spacing = 4 };
    private readonly ScrollView arrangeScroll;
    private readonly Border arrangePanel;
    private readonly IDispatcherTimer searchTimer;
    private readonly ObservableCollection<object> listItems = [];
    private readonly HashSet<string> collapsed = [];
    private Dictionary<string, List<MarksEntry>> groupRows = [];
    private string viewKey = "";
    private bool optionsVisible;
    private string? scrollAnchor;
    private sealed record GroupHeader(string Key, string Title, int Count, bool Collapsed);
    private readonly CollectionView entries = new() { SelectionMode = SelectionMode.Single };
    private readonly Label status = ReaderTheme.Metadata(new Label { FontSize = 12 });
    private readonly Label notice = ReaderTheme.Metadata(new Label { FontSize = 12 });
    private readonly Label scopeLabel = ReaderTheme.Metadata(new Label { FontSize = 12 });
    private readonly Label empty = ReaderTheme.Metadata(new Label { Padding = 24 });
    private readonly VerticalStackLayout overall = new() { Spacing = 8 };
    private readonly Button child = ReaderTheme.Subtle(new Button { Text = AppStrings.ReaderDrawerChildren });
    private readonly ImageButton refresh = ReaderTheme.Icon("refresh", AppStrings.ReaderRefreshAll);
    private readonly ActivityIndicator progress = new() { IsVisible = false };
    private MarksCatalog catalog = new([]);
    private bool recent;
    internal bool Busy { get; private set; }
    internal MarksPage Rebuild(ReaderPage next) => new(session, next, recent, search.Text ?? "");

    internal MarksPage(ReaderSession session, ReaderPage reader, bool recent = false, string query = "")
    {
        this.session = session;
        this.reader = reader;
        this.recent = recent;
        Title = SharedStrings.MarksTitle;
        LanguageToolbar.Add(this);
        search.Text = query;
        searchTimer = Dispatcher.CreateTimer();
        searchTimer.Interval = TimeSpan.FromMilliseconds(200);
        searchTimer.IsRepeating = false;
        searchTimer.Tick += async (_, _) => await PerformAsync(() => { ApplyList(); return Task.CompletedTask; });
        search.TextChanged += async (_, _) =>
        {
            clearSearch.IsVisible = !string.IsNullOrEmpty(search.Text);
            searchTimer.Stop();
            if (string.IsNullOrWhiteSpace(search.Text)) await PerformAsync(() => { ApplyList(); return Task.CompletedTask; });
            else searchTimer.Start();
        };
        search.Completed += (_, _) => search.Unfocus();
        search.HandlerChanged += (_, _) =>
        {
            if (search.Handler?.PlatformView is global::Android.Widget.EditText native) native.Background = null;
        };
        clearSearch.Clicked += (_, _) => { search.Text = ""; search.Focus(); };
        child.Clicked += async (_, _) =>
        {
            if (Busy) return;
            await Navigation.PushAsync(new AccountPickerPage(reader.KnownAccounts, reader.ActiveAccount, reader.ShowingAllChildren,
                async login =>
                {
                    await reader.ChangeMarksScopeAsync(login);
                    await Navigation.PopAsync();
                }));
        };
        refresh.Clicked += async (_, _) => await PerformAsync(RefreshAsync);
        entries.ItemTemplate = new RowTemplates(new DataTemplate(CreateRow), new DataTemplate(CreateHeader));
        entries.ItemsSource = listItems;
        entries.Scrolled += (_, args) =>
        {
            if (!Busy && args.FirstVisibleItemIndex >= 0 && args.FirstVisibleItemIndex < listItems.Count)
                scrollAnchor = RowKey(listItems[args.FirstVisibleItemIndex]);
        };
        entries.EmptyView = empty;
        entries.SelectionChanged += async (_, args) =>
        {
            if (Busy || args.CurrentSelection.FirstOrDefault() is not MarksEntry entry) return;
            entries.SelectedItem = null;
            await Navigation.PushAsync(new MarksDetailPage(session, entry));
        };
        var heading = new Grid
        {
            ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)],
            ColumnSpacing = 8, Padding = new Thickness(12, 4)
        };
        heading.Add(child);
        heading.Add(progress, 1);
        heading.Add(refresh, 2);
        var glyph = new Image { WidthRequest = 20, HeightRequest = 20, InputTransparent = true, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center };
        ReaderTheme.SetIcon(glyph, "search_muted");
        var searchContent = new Grid
        {
            ColumnDefinitions = [new(40), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)]
        };
        search.Margin = new Thickness(8, 0, 0, 0);
        searchContent.Add(glyph);
        searchContent.Add(search, 1);
        searchContent.Add(clearSearch, 2);
        searchContent.Add(arrange, 3);
        clearSearch.IsVisible = !string.IsNullOrEmpty(query);
        var searchPanel = ReaderTheme.Panel(searchContent, 0);
        searchPanel.HeightRequest = 48;
        searchPanel.VerticalOptions = LayoutOptions.Center;
        searchPanel.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 24 };
        var focusSearch = new TapGestureRecognizer();
        focusSearch.Tapped += (_, _) => search.Focus();
        searchPanel.GestureRecognizers.Add(focusSearch);
        var searchContainer = new Grid { MinimumHeightRequest = 56, Children = { searchPanel } };
        arrangeScroll = new ScrollView { Content = arrangeOptions, MaximumHeightRequest = 160 };
        arrangePanel = ReaderTheme.Panel(arrangeScroll, new Thickness(16, 12));
        arrangePanel.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 };
        arrangePanel.IsVisible = false;
        arrange.Clicked += (_, _) => { optionsVisible = !optionsVisible; arrangePanel.IsVisible = this.recent && optionsVisible; };
        var top = new VerticalStackLayout
        {
            Padding = new Thickness(14, 0, 14, 12), Spacing = 8,
            Children =
            {
                heading, scopeLabel, searchContainer,
                ReaderTheme.Segmented([SharedStrings.MarksSubjects, SharedStrings.MarksRecent], recent ? 1 : 0,
                    index => { this.recent = index == 1; ApplyList(); }),
                arrangePanel,
                overall,
                notice
            }
        };
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        var headerScroll = new ScrollView { Content = top };
        layout.SizeChanged += (_, _) => headerScroll.MaximumHeightRequest = Math.Max(0, layout.Height - 120);
        layout.Add(headerScroll);
        layout.Add(entries, 0, 1);
        layout.Add(new VerticalStackLayout { Padding = new Thickness(14, 8), Children = { status } }, 0, 2);
        Content = layout;
        ReaderTheme.Apply(this);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (!Busy) await LoadScopeAsync();
    }

    internal Task LoadScopeAsync() => PerformAsync(LoadAsync);

    private async Task LoadAsync()
    {
        var anchor = scrollAnchor;
        var estimation = ReaderPreferences.GradeEstimation;
        catalog = await Task.Run(() => MarksCatalog.Read(session.Store, reader.MarksScope, estimation));
        child.Text = reader.ShowingAllChildren ? AppStrings.ReaderAllChildren :
            reader.ActiveAccount is { } account ? ReaderPage.AccountLabelConverter.Label(account) : AppStrings.ReaderDrawerChildren;
        scopeLabel.Text = SharedStrings.MarksCurrentPeriod;
        notice.Text = catalog.Notice;
        notice.IsVisible = notice.Text.Length > 0;
        overall.Children.Clear();
        foreach (var marksAccount in catalog.Accounts)
        {
            var link = ReaderTheme.StartAlignedButton(new Button
            {
                Text = ReaderPage.AccountLabelConverter.Label(marksAccount.Owner) + "  ·  " + SharedStrings.MarksShowOverview,
                MinimumHeightRequest = 48, LineBreakMode = LineBreakMode.WordWrap
            });
            link.Clicked += async (_, _) =>
            {
                if (!Busy) await Navigation.PushAsync(new MarksOverviewPage(session, marksAccount.Owner));
            };
            overall.Add(link);
            foreach (var grade in GradeScale.Overall(new MarksCatalog([marksAccount], estimation)))
            {
                var row = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        ReaderTheme.Metadata(new Label { Text = grade.Text, FontSize = 12, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation }),
                        GradeChartView.CompactGauge(grade)
                    }
                };
                SemanticProperties.SetDescription(row, grade.Text);
                overall.Add(row);
            }
        }
        ApplyList();
        if (anchor is not null && listItems.FirstOrDefault(item => RowKey(item) == anchor) is { } restoredRow)
            Dispatcher.Dispatch(() => entries.ScrollTo(restoredRow, position: ScrollToPosition.Start, animate: false));
    }

    private static string RowKey(object row) => row switch
    {
        MarksEntry entry => entry.Key + "\n" + entry.Assessment?.Id,
        GroupHeader header => "group:" + header.Key,
        _ => throw new InvalidOperationException()
    };

    private void ApplyList()
    {
        overall.IsVisible = !recent && overall.Children.Count > 0;
        arrange.IsVisible = recent;
        arrangePanel.IsVisible = recent && optionsVisible;
        var grouping = ReaderPreferences.MarksGrouping;
        if (grouping == MarksGrouping.Child && catalog.Accounts.Count <= 1) grouping = MarksGrouping.None;
        var sort = ReaderPreferences.MarksSort;
        var key = string.Join('\n', recent, search.Text ?? "", sort, grouping,
            string.Join('|', catalog.Accounts.Select(account => account.Owner.Url + "\n" + account.Owner.Username)));
        if (viewKey != key) { collapsed.Clear(); viewKey = key; }
        var rows = recent ? catalog.AllMarks(search.Text ?? "", sort, grouping) : catalog.Subjects(search.Text ?? "");
        groupRows = [];
        listItems.Clear();
        if (recent && grouping != MarksGrouping.None)
        {
            foreach (var group in rows.GroupBy(row => row.GroupKey))
            {
                var members = group.ToList();
                groupRows[group.Key] = members;
                var folded = collapsed.Contains(group.Key);
                listItems.Add(new GroupHeader(group.Key, members[0].GroupLabel, members.Count, folded));
                if (!folded) foreach (var row in members) listItems.Add(row);
            }
        }
        else foreach (var row in rows) listItems.Add(row);
        RenderArrangeOptions(grouping, sort);
        empty.Text = !string.IsNullOrWhiteSpace(search.Text) ? SharedStrings.MarksNoMatches :
            catalog.Accounts.Count == 0 ? SharedStrings.MarksNoAccounts :
            catalog.Accounts.All(account => account.Archive is null) ? SharedStrings.MarksNoData : SharedStrings.MarksEmpty;
    }

    private void RenderArrangeOptions(MarksGrouping grouping, MarksSort sort)
    {
        arrangeOptions.Children.Clear();
        arrangeOptions.Add(ReaderTheme.Metadata(new Label { Text = AppStrings.ReaderGroupHeading, FontSize = 12, FontAttributes = FontAttributes.Bold }));
        var groups = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        foreach (var (value, label) in new[]
        {
            (MarksGrouping.None, AppStrings.ReaderOptionNone), (MarksGrouping.Date, AppStrings.ReaderOptionDate),
            (MarksGrouping.Child, AppStrings.ReaderOptionChild), (MarksGrouping.Subject, AppStrings.ReaderOptionSubject)
        })
        {
            if (value == MarksGrouping.Child && catalog.Accounts.Count <= 1) continue;
            groups.Add(ReaderTheme.Chip(label, value == grouping, async (_, _) => await PerformAsync(() =>
            {
                ReaderPreferences.MarksGrouping = value;
                ApplyList();
                return Task.CompletedTask;
            })));
        }
        arrangeOptions.Add(groups);
        arrangeOptions.Add(ReaderTheme.Metadata(new Label { Text = AppStrings.ReaderSortHeading, FontSize = 12, FontAttributes = FontAttributes.Bold }));
        var sorts = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
        foreach (var (value, label) in new[]
        {
            (MarksSort.Date, AppStrings.ReaderOptionDate), (MarksSort.Subject, AppStrings.ReaderOptionSubject),
            (MarksSort.Title, SharedStrings.MarksAssessmentTitle)
        })
            sorts.Add(ReaderTheme.Chip(label, value == sort, async (_, _) => await PerformAsync(() =>
            {
                ReaderPreferences.MarksSort = value;
                ApplyList();
                return Task.CompletedTask;
            })));
        arrangeOptions.Add(sorts);
        var hide = ReaderTheme.StartAlignedButton(new Button { Text = AppStrings.ReaderHideOptions, FontAttributes = FontAttributes.Bold, Padding = new Thickness(0, 8) });
        hide.Clicked += (_, _) => { optionsVisible = false; arrangePanel.IsVisible = false; };
        arrangeOptions.Add(hide);
        ReaderTheme.Apply(arrangeOptions);
    }

    private View CreateHeader()
    {
        var chevron = new Image { WidthRequest = 18, HeightRequest = 18, VerticalOptions = LayoutOptions.Center };
        var label = ReaderTheme.Metadata(new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center,
            MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });
        var count = ReaderTheme.Metadata(new Label { FontSize = 12, VerticalOptions = LayoutOptions.Center });
        var content = new Grid
        {
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)],
            ColumnSpacing = 8, Padding = new Thickness(12, 6), InputTransparent = true
        };
        content.Add(chevron);
        content.Add(label, 1);
        content.Add(count, 2);
        AutomationProperties.SetIsInAccessibleTree(content, false);
        var toggle = new Button { BackgroundColor = Colors.Transparent, BorderWidth = 0, Padding = 0 };
        SemanticProperties.SetHeadingLevel(toggle, SemanticHeadingLevel.Level2);
        SemanticProperties.SetHint(toggle, AppStrings.ReaderGroupHint);
        toggle.Clicked += (_, _) =>
        {
            if (toggle.BindingContext is GroupHeader header) Dispatcher.Dispatch(() => ToggleGroup(header.Key));
        };
        var grid = new Grid { MinimumHeightRequest = 48, Children = { content, toggle } };
        grid.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.AlternateSurface, ReaderTheme.DarkAlternateSurface);
        grid.BindingContextChanged += (_, _) =>
        {
            if (grid.BindingContext is not GroupHeader header) return;
            ReaderTheme.SetIcon(chevron, header.Collapsed ? "chevron_right" : "chevron_down");
            label.Text = header.Title;
            count.Text = header.Count.ToString(LanguageSettings.Culture);
            SemanticProperties.SetDescription(toggle, GroupDescription(header));
        };
        return grid;
    }

    private static string GroupDescription(GroupHeader header) => Localized.Format(AppStrings.ReaderGroupDescription, header.Title,
        Localized.Plural(header.Count, SharedStrings.MarksCountOne, SharedStrings.MarksCountFew, SharedStrings.MarksCountMany),
        header.Collapsed ? AppStrings.ReaderGroupCollapsed : AppStrings.ReaderGroupExpanded);

    private void ToggleGroup(string key)
    {
        if (Busy) return;
        var index = listItems.TakeWhile(item => item is not GroupHeader header || header.Key != key).Count();
        if (index == listItems.Count || !groupRows.TryGetValue(key, out var rows)) return;
        var header = (GroupHeader)listItems[index];
        if (header.Collapsed)
        {
            collapsed.Remove(key);
            for (var i = 0; i < rows.Count; i++) listItems.Insert(index + 1 + i, rows[i]);
        }
        else
        {
            collapsed.Add(key);
            for (var i = 0; i < rows.Count; i++) listItems.RemoveAt(index + 1);
        }
        header = header with { Collapsed = !header.Collapsed };
        listItems[index] = header;
        SemanticScreenReader.Default.Announce(GroupDescription(header));
    }

    private sealed class RowTemplates(DataTemplate row, DataTemplate header) : DataTemplateSelector
    {
        protected override DataTemplate OnSelectTemplate(object item, BindableObject container) =>
            item is GroupHeader ? header : row;
    }

    protected override void OnDisappearing()
    {
        searchTimer.Stop();
        base.OnDisappearing();
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        base.OnSizeAllocated(width, height);
        if (height > 0) arrangeScroll.MaximumHeightRequest = Math.Max(100, height / 4);
    }

    private View CreateRow()
    {
        var initial = new Label { FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
        var avatar = new Border
        {
            Content = initial, WidthRequest = 40, HeightRequest = 40, StrokeThickness = 0, VerticalOptions = LayoutOptions.Center,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 20 }
        };
        var title = new Label { MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation };
        title.SetDynamicResource(Label.FontSizeProperty, "ListSubjectSize");
        title.SetBinding(Label.TextProperty, nameof(MarksEntry.Title));
        var subtitle = ReaderTheme.Metadata(new Label { MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation }, "ListSenderSize");
        subtitle.SetBinding(Label.TextProperty, nameof(MarksEntry.RowSubtitle));
        var detail = ReaderTheme.Metadata(new Label { MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation, MaximumWidthRequest = 130 }, "ListDateSize");
        detail.SetBinding(Label.TextProperty, nameof(MarksEntry.RowDetail));
        var fresh = new Border
        {
            WidthRequest = 10, HeightRequest = 10, StrokeThickness = 0, VerticalOptions = LayoutOptions.Center,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 5 }
        };
        fresh.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        fresh.SetBinding(IsVisibleProperty, nameof(MarksEntry.IsNew));
        var value = new Label { FontAttributes = FontAttributes.Bold, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation, HorizontalOptions = LayoutOptions.End, MaximumWidthRequest = 90 };
        value.SetDynamicResource(Label.FontSizeProperty, "ListSubjectSize");
        value.SetBinding(Label.TextProperty, nameof(MarksEntry.Value));
        var indicators = new HorizontalStackLayout
        {
            Spacing = 4, HorizontalOptions = LayoutOptions.End, VerticalOptions = LayoutOptions.Center, Children = { detail, fresh }
        };
        var grid = new Grid
        {
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)],
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)],
            ColumnSpacing = 8, MinimumHeightRequest = 48
        };
        grid.SetDynamicResource(Grid.PaddingProperty, "ListRowPadding");
        grid.SetDynamicResource(Grid.RowSpacingProperty, "ListLineGap");
        grid.Add(avatar);
        Grid.SetRowSpan(avatar, 2);
        avatar.SetBinding(IsVisibleProperty, nameof(MarksEntry.ShowOwner));
        grid.Add(title, 1);
        grid.Add(value, 2);
        grid.Add(subtitle, 1, 1);
        grid.Add(indicators, 2, 1);
        var item = new Grid { RowDefinitions = [new(GridLength.Auto), new(1)], RowSpacing = 0 };
        item.Add(grid);
        item.Add(new BoxView(), 0, 1);
        item.BindingContextChanged += (_, _) =>
        {
            if (item.BindingContext is not MarksEntry entry) return;
            if (entry.ShowOwner) ReaderTheme.StyleAvatar(avatar, initial, entry.Owner, reader.KnownAccounts, 20);
            title.FontAttributes = entry.IsNew ? FontAttributes.Bold : FontAttributes.None;
            title.SetAppThemeColor(Label.TextColorProperty, entry.IsNew ? ReaderTheme.Foreground : ReaderTheme.OpenedForeground,
                entry.IsNew ? ReaderTheme.DarkForeground : ReaderTheme.DarkOpenedForeground);
            item.SetAppThemeColor(BackgroundColorProperty,
                entry.IsAlternate ? ReaderTheme.AlternateSurface : ReaderTheme.Surface,
                entry.IsAlternate ? ReaderTheme.DarkAlternateSurface : ReaderTheme.DarkSurface);
        };
        item.SetBinding(SemanticProperties.DescriptionProperty, nameof(MarksEntry.AccessibleName));
        return ReaderTheme.Apply(item);
    }

    private async Task RefreshAsync()
    {
        session.ClearInitialDownloadStatus();
        var saved = await Task.Run(session.Store.RememberedLogins);
        var targets = ReaderPreferences.AlwaysRefreshAllChildren ? reader.KnownAccounts : reader.MarksScope;
        var failures = new List<string>();
        var completed = 0;
        foreach (var owner in targets)
        {
            var label = ReaderPage.AccountLabelConverter.Label(owner);
            status.Text = Localized.Format(SharedStrings.MarksRefreshing, label);
            try
            {
                var password = saved.FirstOrDefault(login => login.Url == owner.Url && login.Username == owner.Username)?.Password;
                if (password is null)
                {
                    var prompt = new PasswordPage(label);
                    await Navigation.PushAsync(prompt);
                    password = await prompt.Result;
                }
                if (password is null)
                {
                    failures.Add(Localized.Format(SharedStrings.ErrorInContext, label, SharedStrings.ErrorMissingCredentials));
                    continue;
                }
                await session.SynchronizeAsync(owner, password, null, new Progress<string>(text => status.Text = text));
                completed++;
            }
            catch (ObkException error) { failures.Add(Localized.Format(SharedStrings.ErrorInContext, label, error.Message)); }
        }
        await reader.ReloadFromStoreAsync();
        await LoadAsync();
        status.Text = Localized.Format(AppStrings.ReaderRefreshSummary, completed, targets.Count) +
            (failures.Count > 0 ? Environment.NewLine + string.Join(Environment.NewLine, failures) : "");
        if (failures.Count > 0)
            await DisplayAlertAsync(AppStrings.ReaderRefreshAlertTitle, status.Text, AppStrings.AlertOkButton);
    }

    private async Task PerformAsync(Func<Task> operation)
    {
        if (Busy) return;
        Busy = true;
        child.IsEnabled = refresh.IsEnabled = entries.IsEnabled = false;
        progress.IsRunning = progress.IsVisible = true;
        try { await operation(); }
        catch (ObkException error)
        {
            status.Text = error.Message;
            await DisplayAlertAsync(AppStrings.ReaderOperationFailedAlertTitle, error.Message, AppStrings.AlertOkButton);
        }
        finally
        {
            Busy = false;
            child.IsEnabled = refresh.IsEnabled = entries.IsEnabled = true;
            progress.IsRunning = progress.IsVisible = false;
        }
    }

    private sealed class PasswordPage : ContentPage
    {
        private readonly TaskCompletionSource<string?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private bool finishing;
        public Task<string?> Result => result.Task;
        public PasswordPage(string label)
        {
            Title = SharedStrings.MarksTitle;
            var field = new Entry { IsPassword = true };
            var submit = ReaderTheme.Primary(new Button { Text = AppStrings.ReaderRefreshAll });
            var cancel = ReaderTheme.Subtle(new Button { Text = AppStrings.ReaderAccountsSheetCancel });
            async Task FinishAsync(string? password)
            {
                if (finishing) return;
                finishing = true;
                field.Text = "";
                submit.IsEnabled = cancel.IsEnabled = false;
                await Navigation.PopAsync();
                result.TrySetResult(password);
            }
            submit.Clicked += async (_, _) =>
            {
                if (string.IsNullOrEmpty(field.Text))
                {
                    await DisplayAlertAsync(AppStrings.ReaderOperationFailedAlertTitle, SharedStrings.ErrorMissingCredentials, AppStrings.AlertOkButton);
                    return;
                }
                await FinishAsync(field.Text);
            };
            cancel.Clicked += async (_, _) => await FinishAsync(null);
            Content = new VerticalStackLayout
            {
                Padding = 24, Spacing = 16,
                Children = { new Label { Text = Localized.Format(SharedStrings.MarksPassword, label) }, field, submit, cancel }
            };
            ReaderTheme.Apply(this);
        }
        protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
        {
            if (!finishing) result.TrySetResult(null);
            base.OnNavigatedFrom(args);
        }
    }
}
