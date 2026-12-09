using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class AbsencesPage : ContentPage
{
    private readonly ReaderSession session;
    private readonly ReaderPage reader;
    private readonly CollectionView records = new() { SelectionMode = SelectionMode.None };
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
        var title = new Label { Text = Title, FontSize = 22, FontAttributes = FontAttributes.Bold };
        SemanticProperties.SetHeadingLevel(title, SemanticHeadingLevel.Level1);
        var group = new CheckBox { IsChecked = bySubject, MinimumWidthRequest = 48, MinimumHeightRequest = 48 };
        group.SetAppThemeColor(CheckBox.ColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
        SemanticProperties.SetDescription(group, SharedStrings.AbsencesGroupBySubject);
        group.CheckedChanged += (_, args) => { this.bySubject = args.Value; RenderRows(); };
        var groupLabel = new Label { Text = SharedStrings.AbsencesGroupBySubject, VerticalOptions = LayoutOptions.Center };
        AutomationProperties.SetIsInAccessibleTree(groupLabel, false);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => group.IsChecked = !group.IsChecked;
        groupLabel.GestureRecognizers.Add(tap);
        var grouping = new HorizontalStackLayout { Children = { group, groupLabel } };
        var toolbar = new VerticalStackLayout
        {
            Padding = new Thickness(12, 4), Spacing = 6,
            Children = { header, title, grouping, ReaderTheme.Metadata(new Label { Text = SharedStrings.AbsencesSourceNotice }) }
        };
        records.ItemTemplate = new DataTemplate(CreateRow);
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        layout.Add(toolbar);
        layout.Add(records, 0, 1);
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
        scope.Text = accounts.Length > 0 ? reader.ScopeLabel : AppStrings.ReaderAccountsSheetAddChild;
        records.EmptyView = accounts.Length == 0
            ? ReaderTheme.Metadata(new Label { Text = SharedStrings.AbsencesNoAccounts, Margin = 12 }) : null;
        if (!scopeKeys.SequenceEqual(keys))
        {
            scopeKeys = keys;
            children = [];
            records.ItemsSource = null;
        }
        var loaded = await Task.Run(() => ChildAbsences.Load(session.Store, accounts));
        if (version != loadVersion) return;
        children = loaded;
        scope.IsEnabled = refresh.IsEnabled = !activity.IsRunning && accounts.Length > 0;
        RenderRows();
    }

    private void RenderRows() => records.ItemsSource = children.SelectMany(child =>
        new[] { new DisplayRow(child.Name, string.Join("\n", new[] { child.Summary, child.Status }
            .Where(text => text.Length > 0)), true) }
        .Concat(child.Rows(bySubject).Select(row => new DisplayRow(row.Title, row.Details, false)))).ToArray();

    private static View CreateRow()
    {
        var title = new Label { FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.WordWrap };
        title.SetBinding(Label.TextProperty, nameof(DisplayRow.Title));
        var detail = ReaderTheme.Metadata(new Label { LineBreakMode = LineBreakMode.WordWrap });
        detail.SetBinding(Label.TextProperty, nameof(DisplayRow.Details));
        var row = new VerticalStackLayout { Padding = new Thickness(16, 8), Spacing = 3, Children = { title, detail } };
        row.BindingContextChanged += (_, _) =>
        {
            var heading = row.BindingContext is DisplayRow { Header: true };
            title.FontSize = heading ? 18 : 15;
            row.Padding = heading ? new(16, 16, 16, 4) : new(24, 4, 16, 8);
            title.IsVisible = row.BindingContext is DisplayRow { Title.Length: > 0 };
            detail.IsVisible = row.BindingContext is DisplayRow { Details.Length: > 0 };
            SemanticProperties.SetHeadingLevel(title, heading ? SemanticHeadingLevel.Level2 : SemanticHeadingLevel.None);
        };
        return row;
    }

    private sealed record DisplayRow(string Title, string Details, bool Header);
}
