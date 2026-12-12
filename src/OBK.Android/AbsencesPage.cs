using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class AbsencesPage : ContentPage
{
    private readonly ReaderSession session;
    private readonly ReaderPage reader;
    private readonly VerticalStackLayout records = new() { Padding = new Thickness(12, 4, 12, 12), Spacing = 16 };
    private readonly Button scope = ReaderTheme.Subtle(new Button
    {
        FontSize = 13, MaximumWidthRequest = 124, MinimumHeightRequest = 48, LineBreakMode = LineBreakMode.WordWrap
    });
    private readonly ImageButton refresh = ReaderTheme.Icon("refresh", AppStrings.ReaderRefreshAll);
    private readonly ActivityIndicator activity = new() { IsVisible = false, InputTransparent = true };
    private IReadOnlyList<ChildAbsences> children = [];
    private (string Url, string Username)[] scopeKeys = [];
    private bool bySubject;
    private bool byMonth;
    private readonly HashSet<string> expandedRows = [];
    private readonly HashSet<string> allCounters = [];
    private readonly Dictionary<string, (string Key, bool Descending)> sorts = [];
    private int loadVersion;

    internal AbsencesPage(ReaderSession session, ReaderPage reader, bool bySubject = false, bool byMonth = true)
    {
        this.session = session;
        this.reader = reader;
        this.bySubject = bySubject;
        this.byMonth = byMonth;
        Title = SharedStrings.AbsencesTitle;
        NavigationPage.SetHasNavigationBar(this, false);
        var back = ReaderTheme.Icon("back", AppStrings.ReaderBackToMessages);
        back.Clicked += async (_, _) => await Navigation.PopAsync();
        scope.Clicked += async (_, _) =>
        {
            if (reader.AccountsAvailable) await Navigation.PushAsync(reader.CreateAccountPickerPage());
        };
        refresh.Clicked += async (_, _) =>
        {
            if (!reader.AccountsAvailable) return;
            refresh.IsEnabled = scope.IsEnabled = false;
            activity.IsRunning = activity.IsVisible = true;
            try { await reader.RefreshAccountsAsync(); }
            finally
            {
                activity.IsRunning = activity.IsVisible = false;
                await LoadAsync();
            }
        };
        var title = new Label { Text = Title, FontSize = 18, FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center };
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level1);
        var header = new Grid
        {
            ColumnDefinitions = [new(48), new(GridLength.Star), new(GridLength.Auto), new(48)],
            Padding = new Thickness(4, 4)
        };
        header.Add(back);
        header.Add(title, 1);
        header.Add(scope, 2);
        header.Add(refresh, 3);
        header.Add(activity, 3);
        scope.Text = AppStrings.ReaderAccountPickerTitle;
        var month = Toggle(SharedStrings.AbsencesGroupByMonth, byMonth,
            value => { this.byMonth = value; RenderRows(); });
        month.IsVisible = !bySubject;
        var tabs = ReaderTheme.Segmented([SharedStrings.AbsencesDate, SharedStrings.MarksSubjects], bySubject ? 1 : 0, index =>
        {
            this.bySubject = index == 1;
            month.IsVisible = !this.bySubject;
            RenderRows();
        });
        foreach (var button in tabs.GetVisualTreeDescendants().OfType<Button>())
        {
            button.MinimumHeightRequest = 48;
            button.LineBreakMode = LineBreakMode.WordWrap;
        }
        var toolbar = new VerticalStackLayout
        {
            Spacing = 4, Children = { header, new VerticalStackLayout
            {
                Padding = new Thickness(12, 0), Spacing = 0, Children = { tabs, month }
            } }
        };
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        layout.Add(toolbar);
        layout.Add(new ScrollView { Content = records }, 0, 1);
        Content = layout;
        ReaderTheme.Apply(this);
    }

    internal AbsencesPage Rebuild(ReaderPage next) => new(session, next, bySubject, byMonth);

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
            expandedRows.Clear();
            allCounters.Clear();
        }
        var loaded = await Task.Run(() => ChildAbsences.Load(session.Store, accounts));
        if (version != loadVersion) return;
        children = loaded;
        var name = children.Count switch
        {
            0 => AppStrings.ReaderAccountPickerTitle,
            1 => children[0].Name,
            _ => AppStrings.ReaderAllChildren
        };
        scope.Text = $"{name} \u2304";
        SemanticProperties.SetDescription(scope, name);
        SemanticProperties.SetHint(scope, AppStrings.ReaderAccountPickerTitle);
        scope.IsEnabled = refresh.IsEnabled = !activity.IsRunning && accounts.Length > 0;
        RenderRows();
    }

    private void RenderRows()
    {
        records.Children.Clear();
        if (scopeKeys.Length == 0)
            records.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.AbsencesNoAccounts }));
        foreach (var child in children)
        {
            var section = new VerticalStackLayout { Spacing = 10 };
            if (children.Count > 1)
            {
                var name = new Label { Text = child.Name, FontSize = 16, FontAttributes = FontAttributes.Bold };
                SemanticProperties.SetHeadingLevel(name, SemanticHeadingLevel.Level2);
                section.Add(name);
            }
            var table = child.Table(bySubject, byMonth);
            foreach (var text in new[] { bySubject ? "" : child.Summary, child.Status, table.Notice }.Where(text => text.Length != 0))
                section.Add(ReaderTheme.Metadata(new Label { Text = text, FontSize = 12 }));
            if (table.HasRows)
            {
                var sortName = $"{child.Name}|{bySubject}";
                var sort = sorts.TryGetValue(sortName, out var current) && table.IsSortable(current.Key) ? current : default;
                table = table.Sorted(sort.Key, sort.Descending);
                foreach (var total in table.Rows.Where(row => row.IsTotal))
                    section.Add(CreateRow(child.Name, table, total));
                foreach (var row in table.Rows.Where(row => !row.IsTotal))
                    section.Add(CreateRow(child.Name, table, row));
                section.Add(CreateTools(table, sortName));
            }
            records.Add(ReaderTheme.Apply(section));
        }
    }

    private View CreateTools(AbsenceTable table, string sortName)
    {
        var info = ReaderTheme.Icon("info", SharedStrings.AbsencesInfo);
        info.Clicked += async (_, _) => await DisplayAlertAsync(SharedStrings.AbsencesInfo,
            SharedStrings.AbsencesSourceNotice, AppStrings.AlertOkButton);
        var arrange = ReaderTheme.Icon("sliders", AppStrings.ReaderSortHeading);
        var choices = new List<(string? Key, bool Descending, string Label)>
        {
            (null, false, AppStrings.AbsencesDefaultOrder)
        };
        foreach (var column in table.Columns.Where(table.IsSortable))
        {
            choices.Add((column, true, $"{AbsenceTable.ColumnLabel(column)} \u2193"));
            choices.Add((column, false, $"{AbsenceTable.ColumnLabel(column)} \u2191"));
        }
        arrange.IsVisible = choices.Count > 1;
        arrange.Clicked += async (_, _) =>
        {
            var selected = await DisplayActionSheetAsync(AppStrings.ReaderSortHeading, AppStrings.ReaderAccountsSheetCancel,
                null, choices.Select(choice => choice.Label).ToArray());
            var index = choices.FindIndex(choice => choice.Label == selected);
            if (index < 0) return;
            var choice = choices[index];
            if (choice.Key is null) sorts.Remove(sortName);
            else sorts[sortName] = (choice.Key, choice.Descending);
            RenderRows();
        };
        var legend = ReaderTheme.Metadata(new Label
        {
            Text = table.HasSummary ? SharedStrings.AbsencesRateLegend : table.DetailHeading, FontSize = 11,
            VerticalOptions = LayoutOptions.Center, HorizontalTextAlignment = TextAlignment.Center
        });
        var tools = new Grid { ColumnDefinitions = [new(48), new(GridLength.Star), new(48)] };
        tools.Add(info);
        tools.Add(legend, 1);
        tools.Add(arrange, 2);
        return tools;
    }

    private View CreateRow(string childName, AbsenceTable table, AbsenceRow record)
    {
        var key = $"{childName}|{bySubject}|{record.Title}";
        var root = new VerticalStackLayout { Spacing = 6 };
        var header = new Grid { Padding = new Thickness(12, 6), ColumnSpacing = 8, MinimumHeightRequest = 48 };
        var name = new Label
        {
            Text = record.IsTotal
                ? Localized.Format(AppStrings.AbsencesOverall, record.Counters["TotalAbsences"], record.Counters["LessonsCount"])
                : record.Title,
            FontSize = record.IsTotal ? 12 : 14, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center,
            LineBreakMode = LineBreakMode.WordWrap
        };
        var chevron = ReaderTheme.Metadata(new Label { FontSize = 16, VerticalOptions = LayoutOptions.Center,
            HorizontalTextAlignment = TextAlignment.Center });
        if (table.HasSummary)
        {
            header.ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto), new(GridLength.Auto), new(16)];
            header.Add(name);
            if (!record.IsTotal)
                header.Add(new Label
                {
                    Text = $"{record.Counters["TotalAbsences"].ToString("N0", LanguageSettings.Culture)} / {record.Counters["LessonsCount"].ToString("N0", LanguageSettings.Culture)}",
                    FontSize = 12, VerticalOptions = LayoutOptions.Center
                }, 1);
            var rate = new Label { Text = record.RateText, FontSize = 13, VerticalOptions = LayoutOptions.Center };
            rate.FontAttributes = record.RateLevel is AbsenceRateLevel.Warning or AbsenceRateLevel.Danger
                ? FontAttributes.Bold : FontAttributes.None;
            var (light, dark) = record.RateLevel switch
            {
                AbsenceRateLevel.Danger => (ReaderTheme.Danger, ReaderTheme.DarkDanger),
                AbsenceRateLevel.Warning => (Color.FromArgb("#8A4B00"), Color.FromArgb("#FFC98A")),
                _ => (ReaderTheme.Foreground, ReaderTheme.DarkForeground)
            };
            rate.SetAppThemeColor(Label.TextColorProperty, light, dark);
            header.Add(rate, 2);
            header.Add(chevron, 3);
        }
        else
        {
            header.ColumnDefinitions = [new(GridLength.Star), new(16)];
            header.RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto)];
            header.Add(name);
            header.Add(chevron, 1);
            var summary = ReaderTheme.Metadata(new Label { Text = CompactCounters(table, record), FontSize = 12,
                LineBreakMode = LineBreakMode.WordWrap });
            header.Add(summary, 0, 1);
        }
        foreach (var label in header.GetVisualTreeDescendants().OfType<Label>())
            AutomationProperties.SetIsInAccessibleTree(label, false);
        var open = new Button { BackgroundColor = Colors.Transparent, BorderColor = Colors.Transparent,
            MinimumHeightRequest = 48 };
        SemanticProperties.SetHint(open, AppStrings.AbsencesOpenDetails);
        var target = new Grid();
        target.Add(header);
        target.Add(open);
        var details = new ContentView { IsVisible = false };
        var body = new VerticalStackLayout { Spacing = 0, Children = { target, details } };
        var border = ReaderTheme.Panel(body, 0);
        root.Add(border);
        var days = new VerticalStackLayout { Margin = new Thickness(12, 0, 0, 0), Spacing = 6, IsVisible = false };
        if (record.IsGroup) root.Add(days);
        void Update()
        {
            var expanded = expandedRows.Contains(key);
            chevron.Text = expanded ? "\u2303" : "\u2304";
            var summary = table.HasSummary
                ? $"{CounterText("TotalAbsences", record.Counters["TotalAbsences"])}, {CounterText("LessonsCount", record.Counters["LessonsCount"])}, {SharedStrings.AbsencesRate}: {record.RateText}"
                : CompactCounters(table, record);
            SemanticProperties.SetDescription(open,
                $"{childName}, {record.Title}, {summary}, {(expanded ? AppStrings.ReaderGroupExpanded : AppStrings.ReaderGroupCollapsed)}");
            if (expanded && details.Content is null)
                details.Content = ReaderTheme.Apply(CreateDetails(table, record, key));
            details.IsVisible = expanded;
            if (expanded && record.IsGroup && days.Children.Count == 0)
                foreach (var day in record.Days!)
                    days.Add(ReaderTheme.Apply(CreateRow(childName, table, day)));
            days.IsVisible = expanded;
        }
        open.Clicked += (_, _) =>
        {
            if (!expandedRows.Remove(key)) expandedRows.Add(key);
            Update();
        };
        Update();
        return root;
    }

    private View CreateDetails(AbsenceTable table, AbsenceRow record, string key)
    {
        var badges = new ContentView { Content = CounterBadges(table, record, allCounters.Contains(key)) };
        var all = ReaderTheme.StartAlignedButton(ReaderTheme.Subtle(new Button
        {
            Text = allCounters.Contains(key) ? AppStrings.AbsencesNonzeroCounters : AppStrings.AbsencesAllCounters,
            FontSize = 12, MinimumHeightRequest = 48, Padding = 0, LineBreakMode = LineBreakMode.WordWrap
        }));
        all.Clicked += (_, _) =>
        {
            if (!allCounters.Remove(key)) allCounters.Add(key);
            badges.Content = ReaderTheme.Apply(CounterBadges(table, record, allCounters.Contains(key)));
            all.Text = allCounters.Contains(key) ? AppStrings.AbsencesNonzeroCounters : AppStrings.AbsencesAllCounters;
        };
        var divider = new BoxView { HeightRequest = 1 };
        divider.SetAppThemeColor(BoxView.ColorProperty, ReaderTheme.Stroke, ReaderTheme.DarkStroke);
        return new VerticalStackLayout
        {
            Padding = new Thickness(12, 4, 12, 0), Spacing = 8, Children = { badges, divider, all }
        };
    }

    private static Grid CounterBadges(AbsenceTable table, AbsenceRow record, bool showZeros)
    {
        var badges = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)],
            ColumnSpacing = 8, RowSpacing = 6 };
        var count = 0;
        foreach (var key in table.DetailColumns)
        {
            var value = record.Counters[key];
            if (value == 0 && !showZeros) continue;
            var label = new Label { Text = ShortCounter(key, value), FontSize = 12, LineBreakMode = LineBreakMode.WordWrap };
            SemanticProperties.SetDescription(label, CounterText(key, value));
            var badge = ReaderTheme.Panel(label, new Thickness(10, 5));
            badge.HorizontalOptions = LayoutOptions.Start;
            badge.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 };
            badge.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.RelatedSurface, ReaderTheme.DarkSelection);
            if (count % 2 == 0) badges.RowDefinitions.Add(new(GridLength.Auto));
            badges.Add(badge, count % 2, count / 2);
            count++;
        }
        if (count == 0)
        {
            badges.RowDefinitions.Add(new(GridLength.Auto));
            var empty = ReaderTheme.Metadata(new Label { Text = AppStrings.AbsencesNoNonzeroCounters, FontSize = 12 });
            badges.Add(empty);
            Grid.SetColumnSpan(empty, 2);
        }
        return badges;
    }

    private static string CompactCounters(AbsenceTable table, AbsenceRow record)
    {
        var counters = table.DetailColumns.Where(key => record.Counters[key] != 0)
            .Select(key => ShortCounter(key, record.Counters[key])).ToArray();
        return counters.Length == 0 ? AppStrings.AbsencesNoNonzeroCounters : string.Join(" \u00b7 ", counters);
    }

    private static string ShortCounter(string key, long value) => $"{value.ToString("N0", LanguageSettings.Culture)} {key switch
    {
        "Base" => AppStrings.AbsencesBadgeBase,
        "Late" => AppStrings.AbsencesBadgeLate,
        "Soon" => AppStrings.AbsencesBadgeEarly,
        "School" => AppStrings.AbsencesBadgeSchool,
        "DistanceTeaching" => AppStrings.AbsencesBadgeRemote,
        "Unsolved" => AppStrings.AbsencesBadgePending,
        "Ok" => AppStrings.AbsencesBadgeApproved,
        "Missed" => AppStrings.AbsencesBadgeMissed,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown absence counter.")
    }}";

    private static string CounterText(string key, long value) =>
        Localized.Format(SharedStrings.AbsencesCounter, AbsenceTable.ColumnLabel(key), value);
}
