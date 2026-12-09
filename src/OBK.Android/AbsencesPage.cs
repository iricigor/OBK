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
    private bool showDetails;
    private int loadVersion;

    internal AbsencesPage(ReaderSession session, ReaderPage reader, bool bySubject = false, bool byMonth = true,
        bool showDetails = false)
    {
        this.session = session;
        this.reader = reader;
        this.bySubject = bySubject;
        this.byMonth = byMonth;
        this.showDetails = showDetails;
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
        var details = Toggle(SharedStrings.AbsencesShowDetails, showDetails, value => { this.showDetails = value; RenderRows(); });
        month.IsVisible = !bySubject;
        details.IsVisible = bySubject;
        var group = Toggle(SharedStrings.AbsencesGroupBySubject, bySubject, value =>
        {
            this.bySubject = value;
            month.IsVisible = !value;
            details.IsVisible = value;
            RenderRows();
        });
        var grouping = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        grouping.Add(new VerticalStackLayout { HorizontalOptions = LayoutOptions.End, Children = { group, month, details } });
        grouping.Add(info, 1);
        var toolbar = new VerticalStackLayout
        {
            Padding = new Thickness(12, 4), Spacing = 6,
            Children = { header, title }
        };
        var data = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        data.Add(grouping);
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

    internal AbsencesPage Rebuild(ReaderPage next) => new(session, next, bySubject, byMonth, showDetails);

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
            var table = child.Table(bySubject, byMonth, showDetails);
            foreach (var text in new[] { child.Summary, child.Status, table.Notice }.Where(text => text.Length != 0))
                section.Add(ReaderTheme.Metadata(new Label { Text = text }));
            if (table.HasRows) section.Add(CreateTable(table));
            records.Add(section);
        }
    }

    private static ScrollView CreateTable(AbsenceTable table)
    {
        var grid = new Grid { ColumnSpacing = 1, RowSpacing = 1, Margin = new Thickness(0, 4, 0, 0) };
        var headers = new[] { table.RowHeading }.Concat(table.Columns.Select(AbsenceTable.ColumnLabel)).ToArray();
        foreach (var _ in headers) grid.ColumnDefinitions.Add(new(GridLength.Auto));
        grid.RowDefinitions.Add(new(GridLength.Auto));
        var colorIndex = 0;
        for (var column = 0; column < headers.Length; column++)
        {
            var heading = Cell(headers[column], column);
            heading.FontAttributes = FontAttributes.Bold;
            if (column == 0 || AbsenceTable.IsSummaryColumn(table.Columns[column - 1]))
                heading.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.MessageHeaderSurface, ReaderTheme.DarkMessageHeaderSurface);
            else
            {
                var palette = ReaderTheme.AvatarColors[colorIndex++ % ReaderTheme.AvatarColors.Length];
                heading.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb(palette.LightText), Color.FromArgb(palette.DarkText));
                heading.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb(palette.LightBackground), Color.FromArgb(palette.DarkBackground));
            }
            grid.Add(heading, column);
        }
        for (var row = 0; row < table.Rows.Count; row++)
        {
            grid.RowDefinitions.Add(new(GridLength.Auto));
            var record = table.Rows[row];
            var light = record.IsTotal ? ReaderTheme.MessageHeaderSurface : row % 2 == 0 ? ReaderTheme.Surface : ReaderTheme.AlternateSurface;
            var dark = record.IsTotal ? ReaderTheme.DarkMessageHeaderSurface : row % 2 == 0 ? ReaderTheme.DarkSurface : ReaderTheme.DarkAlternateSurface;
            for (var column = 0; column < headers.Length; column++)
            {
                var value = column == 0 ? null : record.Counters[table.Columns[column - 1]];
                var cell = Cell(column == 0 ? record.Title : value?.ToString("N0", LanguageSettings.Culture) ?? "\u2014", column);
                if (record.IsTotal) cell.FontAttributes = FontAttributes.Bold;
                cell.SetAppThemeColor(BackgroundColorProperty, light, dark);
                if (value.HasValue)
                    SemanticProperties.SetDescription(cell, Localized.Format(SharedStrings.AbsencesCounter, headers[column], value));
                grid.Add(cell, column, row + 1);
            }
        }
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = grid };

        static Label Cell(string text, int column)
        {
            var label = new Label { Text = text, Padding = new Thickness(9, 6),
                MinimumWidthRequest = column == 0 ? 120 : 60, MaximumWidthRequest = column == 0 ? 220 : 160,
                HorizontalTextAlignment = column == 0 ? TextAlignment.Start : TextAlignment.Center };
            label.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Foreground, ReaderTheme.DarkForeground);
            return label;
        }
    }
}
