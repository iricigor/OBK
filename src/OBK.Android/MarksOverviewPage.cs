using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class MarksOverviewPage : ContentPage
{
    private readonly ReaderSession session;
    private readonly Login owner;
    private readonly VerticalStackLayout top = new() { Spacing = 0 };
    private readonly VerticalStackLayout subjects = new() { Spacing = 0 };
    private readonly ScrollView headerScroll;
    private readonly ScrollView subjectsScroll;
    private double headerOffset;
    private double subjectsOffset;
    internal bool Busy { get; private set; }
    internal MarksOverviewPage Rebuild() => new(session, owner, headerOffset, subjectsOffset);

    internal MarksOverviewPage(ReaderSession session, Login owner, double headerOffset = 0, double subjectsOffset = 0)
    {
        this.session = session;
        this.owner = owner;
        this.headerOffset = headerOffset;
        this.subjectsOffset = subjectsOffset;
        Title = Localized.Format(SharedStrings.MarksChildOverview, ReaderPage.AccountLabelConverter.Label(owner));
        LanguageToolbar.Add(this);
        headerScroll = new ScrollView { Content = top };
        subjectsScroll = new ScrollView { Content = subjects };
        headerScroll.Scrolled += (_, args) => { if (!Busy) this.headerOffset = args.ScrollY; };
        subjectsScroll.Scrolled += (_, args) => { if (!Busy) this.subjectsOffset = args.ScrollY; };
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        layout.SizeChanged += (_, _) => headerScroll.MaximumHeightRequest = Math.Max(0, layout.Height - 120);
        layout.Add(headerScroll);
        layout.Add(subjectsScroll, 0, 1);
        Content = layout;
        ReaderTheme.Apply(this);
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (Busy) return;
        Busy = true;
        try
        {
            var settings = ReaderPreferences.GradeEstimation;
            var catalog = await Task.Run(() => MarksCatalog.Read(session.Store, [owner], settings));
            var account = catalog.Accounts.Single();
            var charts = new ChildGradeCharts(account, settings.Resolve(owner));
            top.Children.Clear();
            subjects.Children.Clear();
            var header = new VerticalStackLayout { Padding = 20, Spacing = 8 };
            header.Add(new Label { Text = charts.Title, FontSize = 22, FontAttributes = FontAttributes.Bold });
            header.Add(ReaderTheme.Metadata(new Label { Text = charts.Period, FontSize = 12 }));
            var overall = new VerticalStackLayout { Spacing = 4 };
            var updateSubjectValues = new List<Action>();
            void UpdateOverall()
            {
                overall.Children.Clear();
                foreach (var grade in GradeScale.Overall(catalog, ReaderPreferences.RoundSubjectAverages))
                {
                    overall.Add(new Label { Text = grade.Text, FontSize = 12 });
                    var gauge = GradeChartView.CompactGauge(grade);
                    SemanticProperties.SetDescription(gauge, grade.Text);
                    overall.Add(gauge);
                }
                foreach (var update in updateSubjectValues) update();
            }
            header.Add(MarksPage.CreateAverageSelector(this, UpdateOverall));
            UpdateOverall();
            header.Add(overall);
            if (charts.Subjects.Any(entry => entry.IsCalculated))
                header.Add(ReaderTheme.Metadata(new Label
                {
                    Text = AppStrings.MarksCalculatedLegend, LineBreakMode = LineBreakMode.WordWrap
                }, "ListSenderSize"));
            header.Add(ReaderTheme.Metadata(new Label { Text = charts.Coverage, FontSize = 12 }));
            if (charts.History.Available)
                header.Add(ReaderTheme.Metadata(new Label
                {
                    Text = charts.HistoryValueLabel, FontSize = 12
                }));
            if (catalog.Notice.Length > 0) header.Add(new Label { Text = catalog.Notice, FontSize = 12 });
            header.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.MessageHeaderSurface, ReaderTheme.DarkMessageHeaderSurface);
            top.Add(header);
            top.Add(new MarksChartPanel(session, charts.Bars, charts.History, async id =>
            {
                if (!Busy && charts.FindAssessment(id) is { } assessment)
                    await Navigation.PushAsync(new MarksDetailPage(session, assessment));
            }));
            var info = ReaderTheme.Subtle(new Button { Text = SharedStrings.MarksHistoryInfo });
            info.Clicked += async (_, _) => await DisplayAlertAsync(SharedStrings.MarksHistoryTitle,
                charts.History.Explanation, AppStrings.AlertOkButton);
            top.Add(info);
            foreach (var entry in charts.Subjects)
            {
                var button = ReaderTheme.StartAlignedButton(new Button
                {
                    Text = entry.Title + "  ·  " + entry.Value, MinimumHeightRequest = 48,
                    LineBreakMode = LineBreakMode.WordWrap
                });
                var values = new MarksPage.SubjectValue { BindingContext = entry, WidthRequest = 90 };
                var content = new Grid
                {
                    ColumnDefinitions = [new(GridLength.Star), new(GridLength.Auto)],
                    Padding = new Thickness(16, 8), ColumnSpacing = 8, InputTransparent = true
                };
                content.Add(new Label
                {
                    Text = entry.Title, VerticalOptions = LayoutOptions.Center,
                    LineBreakMode = LineBreakMode.WordWrap
                });
                content.Add(values, 1);
                void UpdateRow()
                {
                    var show = ReaderPreferences.RoundSubjectAverages && entry.CanShowRoundedValue;
                    button.SetAppThemeColor(Button.TextColorProperty,
                        show ? Colors.Transparent : ReaderTheme.Accent,
                        show ? Colors.Transparent : ReaderTheme.DarkAccent);
                    content.Opacity = show ? 1 : 0;
                    values.Update();
                    SemanticProperties.SetDescription(button, show ? entry.RoundedAccessibleName : entry.AccessibleName);
                }
                updateSubjectValues.Add(UpdateRow);
                UpdateRow();
                button.Clicked += async (_, _) =>
                {
                    if (!Busy) await Navigation.PushAsync(new MarksDetailPage(session, entry));
                };
                var row = new Grid();
                row.Add(button);
                row.Add(content);
                subjects.Add(row);
            }
            if (charts.Subjects.Count == 0) subjects.Add(new Label { Text = SharedStrings.MarksNoData, Padding = 20 });
            subjects.Add(ReaderTheme.Metadata(new Label { Text = charts.Details, FontSize = 12, Padding = 20 }));
            ReaderTheme.Apply(top);
            ReaderTheme.Apply(subjects);
            await headerScroll.ScrollToAsync(0, headerOffset, false);
            await subjectsScroll.ScrollToAsync(0, subjectsOffset, false);
        }
        catch (ObkException error)
        {
            await DisplayAlertAsync(AppStrings.ReaderOperationFailedAlertTitle, error.Message, AppStrings.AlertOkButton);
        }
        finally { Busy = false; }
    }
}
