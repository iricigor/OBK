using Google.Android.Material.BottomSheet;
using Microsoft.Maui.Platform;
using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class AbsencesPage : ContentPage
{
    private readonly ReaderSession session;
    private readonly ReaderPage reader;
    private readonly VerticalStackLayout records = new() { Padding = new Thickness(16, 0, 16, 12), Spacing = 16 };
    private readonly Label title = new() { FontSize = 22, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
    private readonly Button scope = ReaderTheme.Subtle(new Button { LineBreakMode = LineBreakMode.WordWrap });
    private readonly ImageButton refresh = ReaderTheme.Icon("refresh", AppStrings.ReaderRefreshAll);
    private readonly ActivityIndicator activity = new() { IsVisible = false };
    private IReadOnlyList<ChildAbsences> children = [];
    private (string Url, string Username)[] scopeKeys = [];
    private bool bySubject;
    private bool byMonth;
    private readonly HashSet<string> expandedMonths = [];
    private readonly Dictionary<string, (string Key, bool Descending)> sorts = [];
    private int loadVersion;
    private BottomSheetDialog? detailSheet;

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
        var header = new Grid
        {
            ColumnDefinitions = [new(48), new(GridLength.Star), new(44), new(48)],
            Padding = new Thickness(4, 4)
        };
        header.Add(back);
        header.Add(scope, 1);
        header.Add(activity, 2);
        header.Add(refresh, 3);
        scope.Text = AppStrings.ReaderAccountPickerTitle;
        title.Text = Title;
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level1);
        var info = ReaderTheme.Icon("info", SharedStrings.AbsencesInfo);
        info.Clicked += async (_, _) => await DisplayAlertAsync(SharedStrings.AbsencesInfo,
            SharedStrings.AbsencesSourceNotice, AppStrings.AlertOkButton);
        var month = Toggle(SharedStrings.AbsencesGroupByMonth, byMonth, value => { this.byMonth = value; RenderRows(); });
        month.IsVisible = !bySubject;
        var group = Toggle(SharedStrings.AbsencesGroupBySubject, bySubject, value =>
        {
            this.bySubject = value;
            month.IsVisible = !value;
            RenderRows();
        });
        var groupRow = new Grid
        {
            ColumnDefinitions = [new(GridLength.Star), new(48)]
        };
        groupRow.Add(group);
        groupRow.Add(info, 1);
        var grouping = new VerticalStackLayout
        {
            Padding = new Thickness(12, 4, 4, 4), Children = { groupRow, month }
        };
        var toolbar = new VerticalStackLayout
        {
            Padding = new Thickness(12, 4), Spacing = 6,
            Children = { header, title }
        };
        var data = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        data.Add(grouping);
        var divider = new BoxView { HeightRequest = 1, VerticalOptions = LayoutOptions.End };
        divider.SetAppThemeColor(BoxView.ColorProperty, ReaderTheme.Stroke, ReaderTheme.DarkStroke);
        data.Add(divider);
        data.Add(new ScrollView { Content = records }, 0, 1);
        var dataBox = new Border
        {
            Content = data, Margin = new Thickness(12, 4, 12, 8),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }
        };
        dataBox.SetAppTheme<Brush>(Border.StrokeProperty,
            new SolidColorBrush(ReaderTheme.Stroke), new SolidColorBrush(ReaderTheme.DarkStroke));
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        layout.Add(toolbar);
        layout.Add(dataBox, 0, 1);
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
        detailSheet?.Dismiss();
        var version = ++loadVersion;
        var accounts = reader.ScopeAccounts.ToArray();
        var keys = accounts.Select(account => (account.Url, account.Username)).ToArray();
        if (!scopeKeys.SequenceEqual(keys))
        {
            scopeKeys = keys;
            children = [];
            records.Children.Clear();
            title.Text = SharedStrings.AbsencesTitle;
        }
        var loaded = await Task.Run(() => ChildAbsences.Load(session.Store, accounts));
        if (version != loadVersion) return;
        children = loaded;
        title.Text = children.Count switch
        {
            0 => SharedStrings.AbsencesTitle,
            1 => children[0].Name,
            _ => AppStrings.ReaderAllChildren
        };
        scope.IsEnabled = refresh.IsEnabled = !activity.IsRunning && accounts.Length > 0;
        RenderRows();
    }

    protected override void OnDisappearing()
    {
        detailSheet?.Dismiss();
        base.OnDisappearing();
    }

    private void RenderRows()
    {
        records.Children.Clear();
        if (scopeKeys.Length == 0)
            records.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.AbsencesNoAccounts }));
        foreach (var child in children)
        {
            var section = new VerticalStackLayout { Spacing = 4 };
            if (children.Count > 1)
            {
                var name = new Label { Text = child.Name, FontSize = 18, FontAttributes = FontAttributes.Bold };
                SemanticProperties.SetHeadingLevel(name, SemanticHeadingLevel.Level2);
                section.Add(name);
            }
            var table = child.Table(bySubject, byMonth);
            foreach (var text in new[] { child.Summary, child.Status, table.Notice }.Where(text => text.Length != 0))
                section.Add(ReaderTheme.Metadata(new Label { Text = text }));
            if (table.HasRows)
            {
                if (!table.HasSummary)
                    section.Add(ReaderTheme.Metadata(new Label { Text = table.DetailHeading, FontAttributes = FontAttributes.Bold }));
                section.Add(CreateCards(child.Name, table));
                if (table.HasSummary)
                    section.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.AbsencesRateLegend, FontSize = 12 }));
            }
            records.Add(section);
        }
    }

    private View CreateCards(string childName, AbsenceTable table)
    {
        var list = new VerticalStackLayout { Spacing = 10, Margin = new Thickness(0, 4, 0, 0) };
        var sortName = $"{childName}|{bySubject}";
        var sort = sorts.TryGetValue(sortName, out var current) && table.IsSortable(current.Key) ? current : default;
        var choices = new List<(string? Key, bool Descending, string Label)>
        {
            (null, false, AppStrings.AbsencesDefaultOrder)
        };
        foreach (var column in table.Columns.Where(table.IsSortable))
        {
            choices.Add((column, true, $"{AbsenceTable.ColumnLabel(column)} \u2193"));
            choices.Add((column, false, $"{AbsenceTable.ColumnLabel(column)} \u2191"));
        }
        if (choices.Count > 1)
        {
            var picker = new Picker { Title = AppStrings.ReaderSortHeading, MinimumHeightRequest = 48,
                ItemsSource = choices.Select(choice => choice.Label).ToArray(),
                SelectedIndex = choices.FindIndex(choice => choice.Key == sort.Key && choice.Descending == sort.Descending) };
            SemanticProperties.SetDescription(picker, AppStrings.ReaderSortHeading);
            picker.SelectedIndexChanged += (_, _) =>
            {
                if (picker.SelectedIndex < 0) return;
                var choice = choices[picker.SelectedIndex];
                if (choice.Key is null) sorts.Remove(sortName);
                else sorts[sortName] = (choice.Key, choice.Descending);
                RenderRows();
            };
            list.Add(picker);
        }
        table = table.Sorted(sort.Key, sort.Descending);
        foreach (var record in table.Rows)
        {
            var key = $"{childName}|{record.Title}";
            var expanded = record.IsGroup && expandedMonths.Contains(key);
            list.Add(CreateCard(childName, table, record));
            if (record.IsGroup)
            {
                var toggle = ReaderTheme.Subtle(new Button
                {
                    Text = expanded ? AppStrings.AbsencesHideDays : AppStrings.AbsencesShowDays,
                    MinimumHeightRequest = 48, LineBreakMode = LineBreakMode.WordWrap
                });
                SemanticProperties.SetDescription(toggle, $"{record.Title}: {toggle.Text}");
                toggle.Clicked += (_, _) =>
                {
                    if (!expandedMonths.Remove(key)) expandedMonths.Add(key);
                    RenderRows();
                };
                list.Add(toggle);
            }
            if (expanded)
                foreach (var day in record.Days!)
                {
                    var card = CreateCard(childName, table, day);
                    card.Margin = new Thickness(12, 0, 0, 0);
                    list.Add(card);
                }
        }
        return ReaderTheme.Apply(list);
    }

    private Border CreateCard(string childName, AbsenceTable table, AbsenceRow record)
    {
        var name = new Label { Text = record.Title, FontSize = 16, FontAttributes = FontAttributes.Bold,
            LineBreakMode = LineBreakMode.WordWrap };
        var chevron = ReaderTheme.Metadata(new Label { Text = "\u203a", FontSize = 24,
            VerticalOptions = LayoutOptions.Center });
        var heading = new Grid { ColumnDefinitions = [new(GridLength.Star), new(24)], ColumnSpacing = 8 };
        heading.Add(name);
        heading.Add(chevron, 1);
        var body = new VerticalStackLayout { Padding = 14, Spacing = 10, InputTransparent = true };
        body.Add(heading);
        if (table.HasSummary)
            body.Add(Summary(record));
        else
            body.Add(CounterBadges(table, record, showZeros: false));
        foreach (var label in body.GetVisualTreeDescendants().OfType<Label>())
            AutomationProperties.SetIsInAccessibleTree(label, false);
        var open = new Button { BackgroundColor = Colors.Transparent, BorderColor = Colors.Transparent,
            MinimumHeightRequest = 48 };
        var summary = table.HasSummary
            ? string.Join(", ", table.SummaryColumns.Select(column => column == "AbsenceRate"
                ? $"{AbsenceTable.ColumnLabel(column)}: {record.RateText}" : CounterText(column, record.Counters[column])))
            : string.Join(", ", table.DetailColumns.Where(column => record.Counters[column] != 0)
                .Select(column => CounterText(column, record.Counters[column])));
        SemanticProperties.SetDescription(open, $"{childName}, {record.Title}, {summary}");
        SemanticProperties.SetHint(open, AppStrings.AbsencesOpenDetails);
        open.Clicked += (_, _) => ShowDetails(childName, table, record);
        var grid = new Grid();
        grid.Add(body);
        grid.Add(open);
        var card = ReaderTheme.Panel(grid, 0);
        if (record.IsTotal)
        {
            card.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.MessageHeaderSurface, ReaderTheme.DarkMessageHeaderSurface);
            card.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(ReaderTheme.Accent), new SolidColorBrush(ReaderTheme.DarkAccent));
        }
        return card;
    }

    private void ShowDetails(string childName, AbsenceTable table, AbsenceRow record)
    {
        detailSheet?.Dismiss();
        var sheet = new BottomSheetDialog(Platform.CurrentActivity!);
        detailSheet = sheet;
        var heading = new Label { Text = record.Title, FontSize = 22, FontAttributes = FontAttributes.Bold };
        SemanticProperties.SetHeadingLevel(heading, SemanticHeadingLevel.Level2);
        var badges = new ContentView { Content = CounterBadges(table, record, showZeros: false) };
        var zeros = Toggle(AppStrings.AbsencesShowZeroCounters, false,
            show => badges.Content = ReaderTheme.Apply(CounterBadges(table, record, show)));
        var close = ReaderTheme.Subtle(new Button { Text = AppStrings.AbsencesCloseDetails, MinimumHeightRequest = 48 });
        close.Clicked += (_, _) => sheet.Dismiss();
        var body = new VerticalStackLayout { Padding = 20, Spacing = 16 };
        body.Add(heading);
        body.Add(ReaderTheme.Metadata(new Label { Text = childName }));
        if (table.HasSummary) body.Add(Summary(record));
        body.Add(new Label { Text = SharedStrings.AbsencesDetailsHeading, FontAttributes = FontAttributes.Bold });
        body.Add(badges);
        body.Add(zeros);
        body.Add(close);
        body.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.Surface, ReaderTheme.DarkSurface);
        var scroll = ReaderTheme.Apply(new ScrollView { Content = body });
        sheet.SetContentView(scroll.ToPlatform(Handler!.MauiContext!));
        sheet.DismissEvent += (_, _) =>
        {
            scroll.DisconnectHandlers();
            if (ReferenceEquals(detailSheet, sheet)) detailSheet = null;
        };
        sheet.Behavior.State = BottomSheetBehavior.StateExpanded;
        sheet.Show();
    }

    private static FlexLayout Summary(AbsenceRow record)
    {
        var summary = WrappingBadges();
        summary.Add(ReaderTheme.Metadata(new Label { Text = CounterText("TotalAbsences", record.Counters["TotalAbsences"]),
            FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 0, 12, 6) }));
        summary.Add(ReaderTheme.Metadata(new Label { Text = CounterText("LessonsCount", record.Counters["LessonsCount"]),
            Margin = new Thickness(0, 0, 12, 6) }));
        var rate = new Label { Text = $"{SharedStrings.AbsencesRate}: {record.RateText}",
            FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap };
        var (lightText, darkText, lightBack, darkBack) = record.RateLevel switch
        {
            AbsenceRateLevel.Danger => (ReaderTheme.Danger, ReaderTheme.DarkDanger, ReaderTheme.DangerSurface, ReaderTheme.DarkDangerSurface),
            AbsenceRateLevel.Warning => (Color.FromArgb("#8A4B00"), Color.FromArgb("#FFC98A"), Color.FromArgb("#FFF1DC"), Color.FromArgb("#4A3417")),
            _ => (ReaderTheme.Foreground, ReaderTheme.DarkForeground, Colors.Transparent, Colors.Transparent)
        };
        rate.SetAppThemeColor(Label.TextColorProperty, lightText, darkText);
        var pill = Badge(rate, lightBack, darkBack);
        summary.Add(pill);
        return summary;
    }

    private static Grid CounterBadges(AbsenceTable table, AbsenceRow record, bool showZeros)
    {
        var badges = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)],
            ColumnSpacing = 8, RowSpacing = 6 };
        var count = 0;
        for (var index = 0; index < table.DetailColumns.Count; index++)
        {
            var key = table.DetailColumns[index];
            var value = record.Counters[key];
            if (value == 0 && !showZeros) continue;
            var palette = ReaderTheme.AvatarColors[index % ReaderTheme.AvatarColors.Length];
            var label = new Label { Text = CounterText(key, value), FontSize = 14, LineBreakMode = LineBreakMode.WordWrap };
            label.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb(palette.LightText), Color.FromArgb(palette.DarkText));
            var badge = Badge(label, Color.FromArgb(palette.LightBackground), Color.FromArgb(palette.DarkBackground));
            badge.Margin = 0;
            if (count % 2 == 0) badges.RowDefinitions.Add(new(GridLength.Auto));
            badges.Add(badge, count % 2, count / 2);
            count++;
        }
        if (badges.Children.Count == 0)
        {
            badges.RowDefinitions.Add(new(GridLength.Auto));
            var empty = ReaderTheme.Metadata(new Label { Text = AppStrings.AbsencesNoNonzeroCounters });
            badges.Add(empty);
            Grid.SetColumnSpan(empty, 2);
        }
        return badges;
    }

    private static Border Badge(Label label, Color light, Color dark)
    {
        var badge = new Border
        {
            Content = label, Padding = new Thickness(8, 6), Margin = new Thickness(0, 0, 8, 6), StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }
        };
        badge.SetAppThemeColor(BackgroundColorProperty, light, dark);
        return badge;
    }

    private static FlexLayout WrappingBadges()
    {
        var flow = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center };
        flow.ChildAdded += (_, args) =>
        {
            if (args.Element is View child) FlexLayout.SetShrink(child, 0);
        };
        flow.SizeChanged += (_, _) =>
        {
            if (flow.Width <= 0) return;
            // Constrain each badge to a full line, never shrink it into leftover space.
            foreach (var child in flow.Children.OfType<View>())
                child.MaximumWidthRequest = Math.Max(0, flow.Width - child.Margin.HorizontalThickness);
        };
        return flow;
    }

    private static string CounterText(string key, long value) =>
        Localized.Format(SharedStrings.AbsencesCounter, AbsenceTable.ColumnLabel(key), value);
}