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
    private int loadVersion;

    internal AbsencesPage(ReaderSession session, ReaderPage reader, bool bySubject = false)
    {
        this.session = session;
        this.reader = reader;
        this.bySubject = bySubject;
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
        var group = new CheckBox { IsChecked = bySubject, MinimumWidthRequest = 48, MinimumHeightRequest = 48 };
        group.SetAppThemeColor(CheckBox.ColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetDescription(group, SharedStrings.AbsencesGroupBySubject);
        group.CheckedChanged += (_, args) => { this.bySubject = args.Value; RenderRows(); };
        var groupLabel = new Label { Text = SharedStrings.AbsencesGroupBySubject, VerticalOptions = LayoutOptions.Center,
            MaximumWidthRequest = 120 };
        AutomationProperties.SetIsInAccessibleTree(groupLabel, false);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => group.IsChecked = !group.IsChecked;
        groupLabel.GestureRecognizers.Add(tap);
        var grouping = new HorizontalStackLayout { Children = { group, groupLabel, info } };
        var heading = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 6 };
        heading.Add(title);
        heading.Add(grouping, 1);
        var toolbar = new VerticalStackLayout
        {
            Padding = new Thickness(12, 4), Spacing = 6,
            Children = { header, heading }
        };
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        layout.Add(toolbar);
        layout.Add(new ScrollView { Content = records }, 0, 1);
        Content = layout;
        ReaderTheme.Apply(this);
    }

    internal AbsencesPage Rebuild(ReaderPage next) => new(session, next, bySubject);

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
            var table = child.Table(bySubject);
            foreach (var text in new[] { child.Summary, child.Status, table.Notice }.Where(text => text.Length != 0))
                section.Add(ReaderTheme.Metadata(new Label { Text = text }));
            if (table.HasRows) section.Add(CreateTable(table));
            records.Add(section);
        }
    }

    private static ScrollView CreateTable(AbsenceTable table)
    {
        var grid = new Grid { ColumnSpacing = 1, RowSpacing = 1, Margin = new Thickness(0, 4, 0, 0) };
        var columns = new[] { table.RowHeading }.Concat(table.Columns).ToArray();
        foreach (var _ in columns) grid.ColumnDefinitions.Add(new(GridLength.Auto));
        grid.RowDefinitions.Add(new(GridLength.Auto));
        for (var column = 0; column < columns.Length; column++)
        {
            var heading = Cell(columns[column], column);
            heading.FontAttributes = FontAttributes.Bold;
            var palette = ReaderTheme.AvatarColors[column % ReaderTheme.AvatarColors.Length];
            heading.SetAppThemeColor(Label.TextColorProperty, Color.FromArgb(palette.LightText), Color.FromArgb(palette.DarkText));
            heading.SetAppThemeColor(BackgroundColorProperty, Color.FromArgb(palette.LightBackground), Color.FromArgb(palette.DarkBackground));
            grid.Add(heading, column);
        }
        for (var row = 0; row < table.Rows.Count; row++)
        {
            grid.RowDefinitions.Add(new(GridLength.Auto));
            var record = table.Rows[row];
            var light = row % 2 == 0 ? ReaderTheme.Surface : ReaderTheme.AlternateSurface;
            var dark = row % 2 == 0 ? ReaderTheme.DarkSurface : ReaderTheme.DarkAlternateSurface;
            var label = Cell(record.Title, 0);
            label.SetAppThemeColor(BackgroundColorProperty, light, dark);
            grid.Add(label, 0, row + 1);
            for (var column = 1; column < columns.Length; column++)
            {
                var key = columns[column];
                var value = record.Counters[key];
                var cell = Cell(value.ToString("N0", LanguageSettings.Culture), column);
                cell.SetAppThemeColor(BackgroundColorProperty, light, dark);
                SemanticProperties.SetDescription(cell, Localized.Format(SharedStrings.AbsencesCounter, key, value));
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
