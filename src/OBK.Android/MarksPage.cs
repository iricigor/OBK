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
    private readonly ImageButton searchIcon = ReaderTheme.Icon("search", SharedStrings.MarksSearch);
    private readonly ImageButton back = ReaderTheme.Icon("back", AppStrings.ReaderBackToMessages);
    private readonly ImageButton arrange = ReaderTheme.Icon("sliders", AppStrings.ReaderArrangeOptions);
    private readonly VerticalStackLayout arrangeOptions = new() { Spacing = 4 };
    private readonly Border arrangePanel;
    private readonly Border searchPanel;
    private readonly IDispatcherTimer searchTimer;
    private readonly ObservableCollection<object> listItems = [];
    private readonly HashSet<string> collapsed = [];
    private Dictionary<string, List<MarksEntry>> groupRows = [];
    private string viewKey = "";
    private bool optionsVisible;
    private string? scrollAnchor;
    private sealed record GroupHeader(string Key, string Title, int Count, bool Collapsed);
    private readonly CollectionView entries = new() { SelectionMode = SelectionMode.Single };
    private readonly Label status = ReaderTheme.Metadata(new Label
    {
        FontSize = 12, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation,
        VerticalOptions = LayoutOptions.Center
    });
    private readonly Label notice = ReaderTheme.Metadata(new Label { FontSize = 12 });
    private readonly Label calculationNotice = ReaderTheme.Metadata(new Label
    {
        Text = AppStrings.MarksCalculatedLegend, LineBreakMode = LineBreakMode.WordWrap
    }, "ListSenderSize");
    private readonly Label scopeLabel = ReaderTheme.Metadata(new Label { FontSize = 12 });
    private readonly Label empty = ReaderTheme.Metadata(new Label { Padding = 24 });
    private readonly VerticalStackLayout overall = new() { Spacing = 2 };
    private readonly Button child = ReaderTheme.Primary(new Button
    {
        WidthRequest = 56, HeightRequest = 56, Padding = 0, CornerRadius = 28,
        FontSize = 16, FontAttributes = FontAttributes.Bold
    });
    private readonly Grid childArea = new()
    {
        WidthRequest = 56, HeightRequest = 56,
        HorizontalOptions = LayoutOptions.Start, VerticalOptions = LayoutOptions.Center
    };
    private View? groupAvatar;
    private readonly ImageButton refresh = ReaderTheme.Icon("refresh", AppStrings.ReaderRefreshAll);
    private readonly ActivityIndicator progress = new() { IsVisible = false };
    private MarksCatalog catalog = new([]);
    private bool recent;
    private bool calculatedOverall;
    internal bool Busy { get; private set; }
    internal MarksPage Rebuild(ReaderPage next) => new(session, next, recent, search.Text ?? "");

    internal MarksPage(ReaderSession session, ReaderPage reader, bool recent = false, string query = "")
    {
        this.session = session;
        this.reader = reader;
        this.recent = recent;
        Title = SharedStrings.MarksTitle;
        NavigationPage.SetHasNavigationBar(this, false);
        var language = LanguageToolbar.CreateButton(this);
        back.Clicked += async (_, _) => await Navigation.PopAsync();
        search.Text = query;
        searchTimer = Dispatcher.CreateTimer();
        searchTimer.Interval = TimeSpan.FromMilliseconds(200);
        searchTimer.IsRepeating = false;
        searchTimer.Tick += async (_, _) => await PerformAsync(() => { ApplyList(); return Task.CompletedTask; });
        search.TextChanged += async (_, _) =>
        {
            clearSearch.IsVisible = !string.IsNullOrEmpty(search.Text);
            UpdateSearchAppearance();
            searchTimer.Stop();
            if (string.IsNullOrWhiteSpace(search.Text)) await PerformAsync(() => { ApplyList(); return Task.CompletedTask; });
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
        var searchContent = new Grid
        {
            ColumnDefinitions = [new(56), new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto)]
        };
        searchContent.Add(search, 1);
        searchContent.Add(clearSearch, 2);
        searchContent.Add(searchIcon, 3);
        searchContent.Add(arrange, 3);
        clearSearch.IsVisible = !string.IsNullOrEmpty(query);
        searchPanel = ReaderTheme.Panel(searchContent, 0);
        searchPanel.HeightRequest = 48;
        searchPanel.VerticalOptions = LayoutOptions.Center;
        searchPanel.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 24 };
        var focusSearch = new TapGestureRecognizer();
        focusSearch.Tapped += (_, _) => search.Focus();
        searchPanel.GestureRecognizers.Add(focusSearch);
        var searchContainer = new Grid { MinimumHeightRequest = 56, IsClippedToBounds = false, Children = { searchPanel } };
        childArea.Add(child);
        searchContainer.Add(childArea);
        var header = new Grid
        {
            Padding = new Thickness(8, 12), ColumnSpacing = 4,
            ColumnDefinitions = [new(48), new(GridLength.Star), new(48)]
        };
        header.Add(back);
        header.Add(searchContainer, 1);
        header.Add(refresh, 2);
        arrangePanel = ReaderTheme.Panel(arrangeOptions, new Thickness(12, 8));
        arrangePanel.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 };
        arrangePanel.IsVisible = false;
        arrange.Clicked += (_, _) =>
        {
            optionsVisible = !optionsVisible;
            arrangePanel.IsVisible = this.recent && optionsVisible;
            UpdateSearchAppearance();
        };
        var top = new VerticalStackLayout
        {
            Padding = new Thickness(14, 0, 14, 12), Spacing = 8,
            Children =
            {
                scopeLabel,
                ReaderTheme.Segmented([SharedStrings.MarksSubjects, SharedStrings.MarksRecent], recent ? 1 : 0,
                    index => { this.recent = index == 1; ApplyList(); }),
                arrangePanel,
                overall,
                calculationNotice,
                notice
            }
        };
        var footer = new Grid
        {
            Padding = new Thickness(16, 8), ColumnSpacing = 8,
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(48)]
        };
        progress.WidthRequest = progress.HeightRequest = 24;
        footer.Add(progress);
        footer.Add(status, 1);
        footer.Add(language, 2);
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        var headerScroll = new ScrollView { Content = top };
        layout.SizeChanged += (_, _) => headerScroll.MaximumHeightRequest = Math.Max(0, layout.Height - header.Height - footer.Height - 120);
        layout.Add(header);
        layout.Add(headerScroll, 0, 1);
        layout.Add(entries, 0, 2);
        layout.Add(footer, 0, 3);
        Content = layout;
        ReaderTheme.Apply(this);
        UpdateSearchAppearance();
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
        catalog = await Task.Run(() => MarksCatalog.Read(session.Store, reader.ScopeAccounts, estimation));
        UpdateChild();
        var loaded = catalog.Accounts.Select(account => account.Archive).OfType<MarksArchive>().ToList();
        status.Text = catalog.Accounts.Count == 0 ? AppStrings.ReaderStatusNoAccounts :
            loaded.Count == 0 ? AppStrings.ReaderStatusNoArchive :
            ReaderPage.ArchiveStatus(loaded.MinBy(archive => DateTimeOffset.Parse(archive.SyncedAt))!.SyncedAt);
        scopeLabel.Text = SharedStrings.MarksCurrentPeriod;
        notice.Text = catalog.Notice;
        notice.IsVisible = notice.Text.Length > 0;
        UpdateOverall();
        ApplyList();
        if (anchor is not null && listItems.FirstOrDefault(item => RowKey(item) == anchor) is { } restoredRow)
            Dispatcher.Dispatch(() => entries.ScrollTo(restoredRow, position: ScrollToPosition.Start, animate: false));
    }

    private void UpdateOverall()
    {
        var estimation = catalog.Estimation;
        overall.Children.Clear();
        if (catalog.Accounts.Any(account => account.Archive is not null))
            overall.Add(CreateAverageSelector(this, UpdateAverageMode));
        calculatedOverall = false;
        foreach (var marksAccount in catalog.Accounts)
        {
            var link = ReaderTheme.Apply(ReaderTheme.StartAlignedButton(new Button
            {
                Text = ReaderPage.AccountLabelConverter.Label(marksAccount.Owner) + "  ·  " + SharedStrings.MarksShowOverview,
                MinimumHeightRequest = 48, Padding = new Thickness(8, 0), LineBreakMode = LineBreakMode.WordWrap
            }));
            link.Clicked += async (_, _) =>
            {
                if (!Busy) await Navigation.PushAsync(new MarksOverviewPage(session, marksAccount.Owner));
            };
            overall.Add(link);
            foreach (var grade in GradeScale.Overall(new MarksCatalog([marksAccount], estimation), ReaderPreferences.RoundSubjectAverages))
            {
                calculatedOverall |= grade.Average?.Calculated == true || grade.Percent?.Calculated == true;
                var row = new VerticalStackLayout
                {
                    Spacing = 2,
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
    }

    private void UpdateAverageMode()
    {
        var anchor = scrollAnchor;
        UpdateOverall();
        ApplyList();
        if (anchor is not null && listItems.FirstOrDefault(item => RowKey(item) == anchor) is { } row)
            Dispatcher.Dispatch(() => entries.ScrollTo(row, position: ScrollToPosition.Start, animate: false));
    }

    internal sealed class SubjectValue : HorizontalStackLayout
    {
        private readonly Label rounded = new()
        {
            FontAttributes = FontAttributes.None, VerticalOptions = LayoutOptions.Center,
            Scale = 1.6, Margin = new Thickness(3, 0)
        };
        private readonly Label current = new()
        {
            FontAttributes = FontAttributes.Bold, MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center
        };

        internal SubjectValue()
        {
            Spacing = 8;
            HorizontalOptions = LayoutOptions.End;
            MaximumWidthRequest = 90;
            rounded.SetDynamicResource(Label.FontSizeProperty, "ListSubjectSize");
            rounded.SetBinding(Label.TextProperty, nameof(MarksEntry.RoundedValue));
            current.SetBinding(Label.TextProperty, nameof(MarksEntry.Value));
            Children.Add(rounded);
            Children.Add(current);
            BindingContextChanged += (_, _) => Update();
        }

        internal void Update()
        {
            if (BindingContext is not MarksEntry entry) return;
            var show = ReaderPreferences.RoundSubjectAverages && entry.CanShowRoundedValue;
            rounded.IsVisible = show;
            rounded.FontAttributes = entry.RoundedValue == "1" ? FontAttributes.Bold : FontAttributes.None;
            if (entry.CanShowRoundedValue && entry.Grades is { } grades)
                rounded.SetAppThemeColor(Label.TextColorProperty,
                    GradeChartView.GradeColor(grades.Average.Band, false),
                    GradeChartView.GradeColor(grades.Average.Band, true));
            current.FontAttributes = show ? FontAttributes.None : FontAttributes.Bold;
            current.SetDynamicResource(Label.FontSizeProperty, show ? "ListDateSize" : "ListSubjectSize");
            if (show) ReaderTheme.Metadata(current);
            else current.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Foreground, ReaderTheme.DarkForeground);
            SemanticProperties.SetDescription(this, show ? entry.RoundedValueHint : entry.ValueHint);
        }
    }

    internal static View CreateAverageSelector(ContentPage owner, Action changed)
    {
        var checkbox = new CheckBox
        {
            IsChecked = ReaderPreferences.RoundSubjectAverages,
            MinimumHeightRequest = 48, MinimumWidthRequest = 48
        };
        SemanticProperties.SetDescription(checkbox, SharedStrings.MarksSemesterEnd);
        SemanticProperties.SetHint(checkbox, SharedStrings.MarksAverageHelp);
        var label = new Label
        {
            Text = SharedStrings.MarksSemesterEnd, VerticalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.WordWrap
        };
        var info = ReaderTheme.Icon("info", SharedStrings.MarksAverageInfo);
        info.Clicked += async (_, _) => await owner.DisplayAlertAsync(
            SharedStrings.MarksSemesterEnd, SharedStrings.MarksAverageHelp, AppStrings.AlertOkButton);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => checkbox.IsChecked = !checkbox.IsChecked;
        label.GestureRecognizers.Add(tap);
        checkbox.CheckedChanged += async (_, args) =>
        {
            try
            {
                ReaderPreferences.RoundSubjectAverages = args.Value;
                changed();
            }
            catch (ObkException error)
            {
                await owner.DisplayAlertAsync(AppStrings.ReaderOperationFailedAlertTitle, error.Message, AppStrings.AlertOkButton);
            }
        };
        var row = new Grid
        {
            ColumnSpacing = 4,
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)]
        };
        row.Add(checkbox);
        row.Add(label, 1);
        row.Add(info, 2);
        return row;
    }

    private void UpdateChild()
    {
        if (groupAvatar is not null) childArea.Remove(groupAvatar);
        groupAvatar = null;
        var scope = reader.ScopeAccounts;
        if (scope.Count > 1)
        {
            child.Text = "";
            child.ImageSource = null;
            child.SetAppThemeColor(Button.BackgroundColorProperty, ReaderTheme.Selection, ReaderTheme.DarkSelection);
            groupAvatar = ReaderTheme.GroupAvatar(scope, 56);
            childArea.Add(groupAvatar);
            SemanticProperties.SetDescription(child, reader.ShowingAllChildren ? AppStrings.ReaderSelectedAllChildren :
                Localized.Format(AppStrings.ReaderSelectedChild, string.Join(", ", scope.Select(ReaderPage.AccountLabelConverter.Label))));
            return;
        }
        var account = scope.FirstOrDefault();
        var label = account is null ? null : ReaderPage.AccountLabelConverter.Label(account);
        child.Text = label is null ? "" : AvatarPresentation.Initials(label);
        child.ImageSource = label is null ? ImageSource.FromFile("child.png") : null;
        child.FontSize = AvatarPresentation.UseLargeInitial(account, reader.KnownAccounts) ? 24 : 16;
        ReaderTheme.SetAvatarColors(child, account);
        SemanticProperties.SetDescription(child, label is null ? AppStrings.ReaderAccountPickerTitle :
            Localized.Format(AppStrings.ReaderSelectedChild, label));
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
        searchIcon.IsVisible = !recent;
        arrangePanel.IsVisible = recent && optionsVisible;
        UpdateSearchAppearance();
        var grouping = ReaderPreferences.MarksGrouping;
        if (grouping == MarksGrouping.Child && catalog.Accounts.Count <= 1) grouping = MarksGrouping.None;
        var sort = ReaderPreferences.MarksSort;
        var key = string.Join('\n', recent, search.Text ?? "", sort, grouping,
            string.Join('|', catalog.Accounts.Select(account => account.Owner.Url + "\n" + account.Owner.Username)));
        if (viewKey != key) { collapsed.Clear(); viewKey = key; }
        var rows = recent ? catalog.AllMarks(search.Text ?? "", sort, grouping) : catalog.Subjects(search.Text ?? "");
        calculationNotice.IsVisible = !recent && (calculatedOverall || rows.Any(entry => entry.IsCalculated));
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
        var groups = new[]
        {
            (MarksGrouping.None, AppStrings.ReaderOptionNone), (MarksGrouping.Date, AppStrings.ReaderOptionDate),
            (MarksGrouping.Child, AppStrings.ReaderOptionChild), (MarksGrouping.Subject, AppStrings.ReaderOptionSubject)
        }.Where(option => option.Item1 != MarksGrouping.Child || catalog.Accounts.Count > 1).ToArray();
        var sorts = new[]
        {
            (MarksSort.Date, AppStrings.ReaderOptionDate), (MarksSort.Subject, AppStrings.ReaderOptionSubject),
            (MarksSort.Title, SharedStrings.MarksAssessmentTitle)
        };
        arrangeOptions.Add(ReaderTheme.ArrangementOptions(
            sorts.Select(option => option.Item2).ToArray(), Array.FindIndex(sorts, option => option.Item1 == sort),
            async index => await PerformAsync(() =>
            {
                ReaderPreferences.MarksSort = sorts[index].Item1;
                ApplyList();
                return Task.CompletedTask;
            }),
            groups.Select(option => option.Item2).ToArray(), Array.FindIndex(groups, option => option.Item1 == grouping),
            async index => await PerformAsync(() =>
            {
                ReaderPreferences.MarksGrouping = groups[index].Item1;
                ApplyList();
                return Task.CompletedTask;
            })));
    }

    private void UpdateSearchAppearance()
    {
        var active = search.IsFocused || !string.IsNullOrWhiteSpace(search.Text);
        searchPanel.SetAppTheme<Brush>(Border.StrokeProperty,
            new SolidColorBrush(active ? ReaderTheme.Accent : ReaderTheme.Stroke),
            new SolidColorBrush(active ? ReaderTheme.DarkAccent : ReaderTheme.DarkStroke));
        arrange.SetAppThemeColor(ImageButton.BackgroundColorProperty,
            recent && optionsVisible ? ReaderTheme.Selection : Colors.Transparent,
            recent && optionsVisible ? ReaderTheme.DarkSelection : Colors.Transparent);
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
        var detail = ReaderTheme.Metadata(new Label { LineBreakMode = LineBreakMode.WordWrap }, "ListSenderSize");
        detail.SetBinding(Label.TextProperty, nameof(MarksEntry.RowDetail));
        var fresh = new Border
        {
            WidthRequest = 10, HeightRequest = 10, StrokeThickness = 0, VerticalOptions = LayoutOptions.Center,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 5 }
        };
        fresh.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        fresh.SetBinding(IsVisibleProperty, nameof(MarksEntry.IsNew));
        var value = new SubjectValue();
        var grid = new Grid
        {
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)],
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)],
            ColumnSpacing = 8, MinimumHeightRequest = 48
        };
        grid.SetDynamicResource(Grid.PaddingProperty, "ListRowPadding");
        grid.SetDynamicResource(Grid.RowSpacingProperty, "ListLineGap");
        grid.Add(avatar);
        Grid.SetRowSpan(avatar, 3);
        avatar.SetBinding(IsVisibleProperty, nameof(MarksEntry.ShowOwner));
        grid.Add(title, 1);
        grid.Add(value, 2);
        grid.Add(subtitle, 1, 1);
        grid.Add(fresh, 2, 1);
        fresh.HorizontalOptions = LayoutOptions.End;
        grid.Add(detail, 1, 2);
        Grid.SetColumnSpan(detail, 2);
        var item = new Grid { RowDefinitions = [new(GridLength.Auto), new(1)], RowSpacing = 0 };
        item.Add(grid);
        item.Add(new BoxView(), 0, 1);
        item.BindingContextChanged += (_, _) =>
        {
            if (item.BindingContext is not MarksEntry entry) return;
            detail.IsVisible = !entry.IsSubject;
            if (entry.ShowOwner) ReaderTheme.StyleAvatar(avatar, initial, entry.Owner, reader.KnownAccounts, 20);
            title.FontAttributes = entry.IsNew ? FontAttributes.Bold : FontAttributes.None;
            title.SetAppThemeColor(Label.TextColorProperty, entry.IsNew ? ReaderTheme.Foreground : ReaderTheme.OpenedForeground,
                entry.IsNew ? ReaderTheme.DarkForeground : ReaderTheme.DarkOpenedForeground);
            item.SetAppThemeColor(BackgroundColorProperty,
                entry.IsAlternate ? ReaderTheme.AlternateSurface : ReaderTheme.Surface,
                entry.IsAlternate ? ReaderTheme.DarkAlternateSurface : ReaderTheme.DarkSurface);
            SemanticProperties.SetDescription(item, ReaderPreferences.RoundSubjectAverages
                ? entry.RoundedAccessibleName : entry.AccessibleName);
        };
        return ReaderTheme.Apply(item);
    }

    private async Task RefreshAsync()
    {
        session.ClearInitialDownloadStatus();
        var saved = await Task.Run(session.Store.RememberedLogins);
        var targets = ReaderPreferences.AlwaysRefreshAllChildren ? reader.KnownAccounts : reader.ScopeAccounts;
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
