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
    private readonly Button scope = ReaderTheme.Subtle(new Button());
    private readonly ImageButton refresh = ReaderTheme.Icon("refresh", AppStrings.ReaderRefreshAll);
    private readonly ActivityIndicator activity = new() { IsVisible = false };
    private IReadOnlyList<ChildAbsences> children = [];
    private (string Url, string Username)[] scopeKeys = [];
    private bool bySubject;
    private bool byMonth;
    private readonly Label viewTitle = new() { FontSize = 16, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
    private readonly HashSet<string> expandedMonths = [];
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
        viewTitle.Text = ViewTitle();
        var group = Toggle(SharedStrings.AbsencesGroupBySubject, bySubject, value =>
        {
            this.bySubject = value;
            month.IsVisible = !value;
            viewTitle.Text = ViewTitle();
            RenderRows();
        });
        var switches = new FlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, JustifyContent = Microsoft.Maui.Layouts.FlexJustify.End,
            AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center, Children = { month, group }
        };
        var grouping = new Grid
        {
            ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)],
            Padding = new Thickness(16, 4, 4, 4)
        };
        grouping.Add(viewTitle);
        grouping.Add(switches, 1);
        grouping.Add(info, 2);        var toolbar = new VerticalStackLayout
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

    private string ViewTitle() => bySubject ? SharedStrings.AbsencesBySubjectTitle : SharedStrings.AbsencesByDateTitle;

    private static HorizontalStackLayout Toggle(string label, bool selected, Action<bool> changed)
    {
        var toggle = new CheckBox { IsChecked = selected, MinimumWidthRequest = 48, MinimumHeightRequest = 48 };
        toggle.SetAppThemeColor(CheckBox.ColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetDescription(toggle, label);
        toggle.CheckedChanged += (_, args) => changed(args.Value);
        var caption = new Label { Text = label, VerticalOptions = LayoutOptions.Center };
        AutomationProperties.SetIsInAccessibleTree(caption, false);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => toggle.IsChecked = !toggle.IsChecked;
        caption.GestureRecognizers.Add(tap);
        return new HorizontalStackLayout { Children = { toggle, caption } };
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
                section.Add(CreateTable(child.Name, table));
                if (table.HasSummary)
                    section.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.AbsencesRateLegend, FontSize = 12 }));
            }
            records.Add(section);
        }
    }

    private View CreateTable(string childName, AbsenceTable table)
    {
        var grid = new Grid { ColumnSpacing = 0, RowSpacing = 0, Margin = new Thickness(0, 4, 0, 0) };
        var sortName = $"{childName}|{bySubject}";
        var sort = sorts.TryGetValue(sortName, out var current) && table.IsSortable(current.Key) ? current : default;
        table = table.Sorted(sort.Key, sort.Descending);
        var headers = new[] { table.RowHeading }.Concat(table.Columns.Select(AbsenceTable.ColumnLabel)).ToArray();
        foreach (var _ in headers) grid.ColumnDefinitions.Add(new(GridLength.Auto));
        var line = 0;
        if (table.HasSummary)
        {
            grid.RowDefinitions.Add(new(GridLength.Auto));
            var summaryHeading = GroupHeading(SharedStrings.AbsencesSummaryHeading);
            grid.Add(summaryHeading, 0, 0);
            Grid.SetColumnSpan(summaryHeading, 1 + table.SummaryColumns.Count);
            var detailHeading = GroupHeading(table.DetailHeading);
            grid.Add(detailHeading, 1 + table.SummaryColumns.Count, 0);
            Grid.SetColumnSpan(detailHeading, table.DetailColumns.Count);
            line++;
        }
        grid.RowDefinitions.Add(new(GridLength.Auto));
        var colorIndex = 0;
        for (var column = 0; column < headers.Length; column++)
        {
            View heading;
            if (column == 0 || AbsenceTable.IsSummaryColumn(table.Columns[column - 1]))
            {
                var label = Cell(headers[column], column);
                label.FontAttributes = FontAttributes.Bold;
                heading = label;
            }
            else
            {
                var palette = ReaderTheme.AvatarColors[colorIndex++ % ReaderTheme.AvatarColors.Length];
                var label = new Label { Text = headers[column], FontSize = 13, FontAttributes = FontAttributes.Bold,
                    HorizontalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.WordWrap };
                label.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb(palette.LightText), Color.FromArgb(palette.DarkText));
                heading = Pill(label, Color.FromArgb(palette.LightBackground), Color.FromArgb(palette.DarkBackground));
            }
            if (column > 0 && table.IsSortable(table.Columns[column - 1]))
            {
                var key = table.Columns[column - 1];
                if (sort.Key == key && heading is Label sortedLabel) sortedLabel.Text += sort.Descending ? " \u25BE" : " \u25B4";
                if (sort.Key == key && heading is Border { Content: Label pillLabel }) pillLabel.Text += sort.Descending ? " \u25BE" : " \u25B4";
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) =>
                {
                    if (sort.Key != key) sorts[sortName] = (key, true);
                    else if (sort.Descending) sorts[sortName] = (key, false);
                    else sorts.Remove(sortName);
                    RenderRows();
                };
                heading.GestureRecognizers.Add(tap);
                SemanticProperties.SetHint(heading, SharedStrings.AbsencesSortHint);
            }
            grid.Add(heading, column, line);
        }
        line++;
        AddDivider(grid, headers.Length, line++, 1);
        foreach (var record in table.Rows)
        {
            var key = $"{childName}|{record.Title}";
            var expanded = record.IsGroup && expandedMonths.Contains(key);
            line = AddRow(grid, table, headers, record, line, isDay: false, expanded, key);
            if (expanded)
                foreach (var day in record.Days!)
                    line = AddRow(grid, table, headers, day, line, isDay: true, expanded: false, key: null);
        }
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = grid };

        static Label GroupHeading(string text)
        {
            var label = ReaderTheme.Metadata(new Label { Text = text, FontSize = 12, FontAttributes = FontAttributes.Bold,
                Padding = new Thickness(9, 2) });
            return label;
        }
    }

    private int AddRow(Grid grid, AbsenceTable table, string[] headers, AbsenceRow record, int line, bool isDay, bool expanded,
        string? key)
    {
        grid.RowDefinitions.Add(new(GridLength.Auto));
        if (record.IsTotal) AddDivider(grid, headers.Length, line - 1, 2, accent: true);
        var background = new BoxView();
        if (record.IsTotal)
            background.SetAppThemeColor(BoxView.ColorProperty, ReaderTheme.MessageHeaderSurface, ReaderTheme.DarkMessageHeaderSurface);
        else if (isDay)
            background.SetAppThemeColor(BoxView.ColorProperty, ReaderTheme.AlternateSurface, ReaderTheme.DarkAlternateSurface);
        else
            background.Color = Colors.Transparent;
        grid.Add(background, 0, line);
        Grid.SetColumnSpan(background, headers.Length);
        for (var column = 0; column < headers.Length; column++)
        {
            View view;
            if (column == 0)
            {
                var title = Cell(record.IsGroup ? $"{(expanded ? "\u25BE" : "\u25B8")}  {record.Title}" : record.Title, column);
                if (isDay) title.Padding = new Thickness(30, 8, 9, 8);
                if (isDay) ReaderTheme.Metadata(title);
                view = title;
            }
            else if (table.Columns[column - 1] == "AbsenceRate")
            {
                var rate = new Label { Text = record.RateText, FontSize = 13, HorizontalTextAlignment = TextAlignment.Center };
                rate.FontAttributes = record.RateLevel is AbsenceRateLevel.Warning or AbsenceRateLevel.Danger
                    ? FontAttributes.Bold : FontAttributes.None;
                var (lightText, darkText, lightBack, darkBack) = record.RateLevel switch
                {
                    AbsenceRateLevel.Danger => (ReaderTheme.Danger, ReaderTheme.DarkDanger, ReaderTheme.DangerSurface, ReaderTheme.DarkDangerSurface),
                    AbsenceRateLevel.Warning => (Color.FromArgb("#8A4B00"), Color.FromArgb("#FFC98A"), Color.FromArgb("#FFF1DC"), Color.FromArgb("#4A3417")),
                    AbsenceRateLevel.None or AbsenceRateLevel.Zero => (ReaderTheme.DisabledForeground, ReaderTheme.DarkDisabledForeground, Colors.Transparent, Colors.Transparent),
                    _ => (ReaderTheme.Foreground, ReaderTheme.DarkForeground, Colors.Transparent, Colors.Transparent)
                };
                rate.SetAppThemeColor(Label.TextColorProperty, lightText, darkText);
                view = Pill(rate, lightBack, darkBack);
            }
            else
            {
                var columnKey = table.Columns[column - 1];
                var value = record.Counters[columnKey];
                var cell = Cell(AbsenceTable.Format(value), column);
                if (value == 0)
                    cell.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.DisabledForeground, ReaderTheme.DarkDisabledForeground);
                else if (isDay)
                    ReaderTheme.Metadata(cell);
                if (columnKey == "TotalAbsences") cell.FontAttributes = FontAttributes.Bold;
                SemanticProperties.SetDescription(cell, Localized.Format(SharedStrings.AbsencesCounter, headers[column], value));
                view = cell;
            }
            if (record.IsTotal && view is Label label) label.FontAttributes = FontAttributes.Bold;
            if (record.IsGroup && view is Label groupLabel && column == 0) groupLabel.FontAttributes = FontAttributes.Bold;
            grid.Add(view, column, line);
        }
        if (record.IsGroup && key is not null)
        {
            var target = new BoxView { Color = Colors.Transparent };
            SemanticProperties.SetDescription(target, Localized.Format(SharedStrings.AbsencesToggleMonth, record.Title));
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                if (!expandedMonths.Remove(key)) expandedMonths.Add(key);
                RenderRows();
            };
            target.GestureRecognizers.Add(tap);
            grid.Add(target, 0, line);
            Grid.SetColumnSpan(target, headers.Length);
        }
        line++;
        if (!record.IsTotal) AddDivider(grid, headers.Length, line++, 1);
        return line;
    }

    private static void AddDivider(Grid grid, int columns, int line, double height, bool accent = false)
    {
        if (!accent) grid.RowDefinitions.Add(new(GridLength.Auto));
        var divider = new BoxView { HeightRequest = height, VerticalOptions = accent ? LayoutOptions.End : LayoutOptions.Fill };
        if (accent) divider.SetAppThemeColor(BoxView.ColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        else divider.SetAppThemeColor(BoxView.ColorProperty, ReaderTheme.Stroke, ReaderTheme.DarkStroke);
        grid.Add(divider, 0, line);
        Grid.SetColumnSpan(divider, columns);
    }

    private static Border Pill(Label label, Color light, Color dark)
    {
        var pill = new Border
        {
            Content = label, Padding = new Thickness(8, 4), Margin = new Thickness(4, 5), StrokeThickness = 0,
            MinimumWidthRequest = 64, VerticalOptions = LayoutOptions.Center,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }
        };
        pill.SetAppThemeColor(Border.BackgroundColorProperty, light, dark);
        return pill;
    }

    private static Label Cell(string text, int column)
    {
        var label = new Label { Text = text, Padding = new Thickness(9, 8), VerticalTextAlignment = TextAlignment.Center,
            MinimumWidthRequest = column == 0 ? 140 : 64, MaximumWidthRequest = column == 0 ? 220 : 160,
            HorizontalTextAlignment = column == 0 ? TextAlignment.Start : TextAlignment.Center };
        label.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Foreground, ReaderTheme.DarkForeground);
        return label;
    }
}