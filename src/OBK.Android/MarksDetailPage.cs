using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class MarksDetailPage : ContentPage
{
    private readonly ReaderSession session;
    private MarksEntry entry;
    private string? openedId;
    private readonly VerticalStackLayout top = new() { Spacing = 0 };
    private readonly VerticalStackLayout content = new() { Spacing = 0 };
    private readonly Label status = ReaderTheme.Metadata(new Label { FontSize = 12, Padding = 18, IsVisible = false });
    private bool initial = true;
    internal bool Busy { get; private set; }
    internal MarksDetailPage Rebuild() => new(session, entry, openedId, initial);

    internal MarksDetailPage(ReaderSession session, MarksEntry entry, string? openedId = null, bool initial = true)
    {
        this.session = session;
        this.entry = entry;
        this.openedId = openedId ?? entry.Assessment?.Id;
        this.initial = initial;
        Title = entry.Subject.Subject.Name;
        LanguageToolbar.Add(this);
        var layout = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star)] };
        var overview = new ScrollView { Content = top };
        // Reserve space for an assessment and its metadata on short screens.
        layout.SizeChanged += (_, _) =>
            overview.MaximumHeightRequest = Math.Max(0, layout.Height - 120);
        layout.Add(overview);
        layout.Add(new ScrollView { Content = content }, 0, 1);
        Content = layout;
        ReaderTheme.Apply(this);
        Render();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        Render();
        if (initial)
        {
            initial = false;
            if (entry.Assessment is not null) await OpenAsync(entry);
        }
    }

    private void Render()
    {
        entry = entry with { Estimation = ReaderPreferences.GradeEstimation.Resolve(entry.Owner) };
        top.Children.Clear();
        content.Children.Clear();
        var header = new VerticalStackLayout
        {
            Padding = 20, Spacing = 8,
            Children =
            {
                new Label { Text = entry.Subject.Subject.Name, FontSize = 22, FontAttributes = FontAttributes.Bold },
                new Label { Text = entry.OwnerLabel, FontAttributes = FontAttributes.Bold },
                ReaderTheme.Metadata(new Label { Text = entry.Period, FontSize = 12 })
            }
        };
        header.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.MessageHeaderSurface, ReaderTheme.DarkMessageHeaderSurface);
        top.Add(header);
        var grades = entry.Grades;
        var summary = new VerticalStackLayout
        {
            Padding = new Thickness(20, 12, 20, 10), Spacing = 6
        };
        var subjectEntry = entry with { Assessment = null };
        var value = new Label { Text = subjectEntry.Value, FontSize = 16, FontAttributes = FontAttributes.Bold, VerticalOptions = LayoutOptions.Center };
        if (subjectEntry.IsCalculated)
        {
            ToolTipProperties.SetText(value, subjectEntry.ValueHint);
            SemanticProperties.SetHint(value, subjectEntry.ValueHint);
        }
        var row = new Grid { ColumnDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)], ColumnSpacing = 8 };
        row.Add(new Label { Text = entry.AverageLabel, FontSize = 12, VerticalOptions = LayoutOptions.Center });
        row.Add(value, 1);
        row.Add(new Label { Text = entry.CountText, FontSize = 12, VerticalOptions = LayoutOptions.Center }, 2);
        summary.Add(row);
        if (subjectEntry.Percent is { } percent) summary.Add(GradeChartView.PercentGauge(percent));
        if (grades is not null)
        {
            summary.Add(GradeChartView.Gauge(grades));
            if (grades.HasEstimates)
                summary.Add(ReaderTheme.Metadata(new Label { Text = grades.EstimationNotice, FontSize = 12 }));
        }
        summary.SetAppThemeColor(BackgroundColorProperty, ReaderTheme.RelatedSurface, ReaderTheme.DarkRelatedSurface);
        top.Add(summary);
        top.Add(status);
        var chartHost = new VerticalStackLayout { Spacing = 8, Margin = new Thickness(20, 0, 20, 12) };
        var controls = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8, Margin = new Thickness(20, 12, 20, 12) };
        var barsButton = new Button { Text = SharedStrings.MarksBars, CornerRadius = 6, BorderWidth = 1,
            MinimumHeightRequest = 48 };
        var graphButton = new Button { Text = SharedStrings.MarksGraph, CornerRadius = 6, BorderWidth = 1, MinimumHeightRequest = 48 };
        foreach (var button in new[] { barsButton, graphButton })
        {
            SemanticProperties.SetHint(button, SharedStrings.MarksChartToggleHint);
            ToolTipProperties.SetText(button, SharedStrings.MarksChartToggleHint);
        }
        void UpdateChart()
        {
            var showBars = session.MarksChart == SubjectChartMode.Bars;
            var showGraph = session.MarksChart == SubjectChartMode.Graph;
            void UpdateButton(Button button, bool selected)
            {
                button.SetAppThemeColor(Button.BackgroundColorProperty, selected ? ReaderTheme.Accent : ReaderTheme.Surface,
                    selected ? ReaderTheme.DarkAccent : ReaderTheme.DarkSurface);
                button.SetAppThemeColor(Button.TextColorProperty, selected ? Colors.White : ReaderTheme.Accent,
                    selected ? Color.FromArgb("#202020") : ReaderTheme.DarkAccent);
                button.SetAppThemeColor(Button.BorderColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
                SemanticProperties.SetDescription(button, selected ? Localized.Format(AppStrings.ReaderOptionSelected, button.Text) : button.Text);
            }
            UpdateButton(barsButton, showBars);
            UpdateButton(graphButton, showGraph);
            chartHost.Children.Clear();
            chartHost.IsVisible = showBars || showGraph;
            if (showBars && grades is not null)
            {
                var timeline = GradeChartView.Timeline(grades);
                timeline.SelectedId = openedId;
                timeline.MarkTapped += async id =>
                {
                    if (!Busy && entry.Assessments.FirstOrDefault(item => item.Assessment!.Id == id) is { } assessment)
                        await OpenAsync(assessment);
                };
                chartHost.Add(timeline);
            }
            else if (showBars)
                chartHost.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.MarksBarsUnavailable, FontSize = 12,
                    HeightRequest = GradeChart.TimelineHeight }));
            if (showGraph)
            {
                var history = entry.History;
                var tile = new Grid { HeightRequest = GradeChart.HistoryHeight };
                if (history.Available) tile.Add(GradeChartView.History(history));
                else tile.Add(ReaderTheme.Metadata(new Label { Text = history.Brief, FontSize = 12, Margin = new Thickness(0, 0, 52, 0) }));
                var info = ReaderTheme.Icon("info", SharedStrings.MarksHistoryInfo);
                info.HorizontalOptions = LayoutOptions.End;
                info.VerticalOptions = LayoutOptions.Start;
                ToolTipProperties.SetText(info, history.Explanation);
                SemanticProperties.SetHint(info, history.Explanation);
                info.Clicked += async (_, _) =>
                    await DisplayAlertAsync(SharedStrings.MarksHistoryTitle, history.Explanation, AppStrings.AlertOkButton);
                tile.Add(info);
                chartHost.Add(tile);
            }
            ReaderTheme.Apply(chartHost);
        }
        barsButton.Clicked += (_, _) =>
        {
            session.MarksChart = session.MarksChart == SubjectChartMode.Bars ? SubjectChartMode.Hidden : SubjectChartMode.Bars;
            UpdateChart();
        };
        graphButton.Clicked += (_, _) =>
        {
            session.MarksChart = session.MarksChart == SubjectChartMode.Graph ? SubjectChartMode.Hidden : SubjectChartMode.Graph;
            UpdateChart();
        };
        controls.Add(barsButton);
        controls.Add(graphButton, 1);
        top.Add(controls);
        top.Add(chartHost);
        UpdateChart();
        content.Add(new Label { Text = SharedStrings.MarksAssessments, Padding = new Thickness(20, 8), FontAttributes = FontAttributes.Bold });
        if (entry.Subject.Marks.Count == 0) content.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.MarksEmpty, Padding = 20 }));
        foreach (var assessment in entry.Assessments)
        {
            var button = ReaderTheme.StartAlignedButton(new Button
            {
                Text = assessment.Value + "  ·  " + assessment.Title, LineBreakMode = LineBreakMode.WordWrap
            });
            button.SetDynamicResource(Button.PaddingProperty, "AssessmentButtonPadding");
            SemanticProperties.SetDescription(button, assessment.AccessibleName);
            button.Clicked += async (_, _) => { if (!Busy) await OpenAsync(assessment); };
            content.Add(button);
            var info = ReaderTheme.Metadata(new Label
            {
                Text = assessment.Detail +
                    (assessment.IsNew ? " · " + SharedStrings.MarksNew : ""),
                FontSize = 12
            });
            info.SetDynamicResource(Label.PaddingProperty, "AssessmentDetailPadding");
            content.Add(info);
            if (assessment.Assessment!.Id == openedId)
            {
                var detail = ReaderTheme.Panel(new Label { Text = assessment.AssessmentDetail, FontSize = 13 }, 16);
                detail.Margin = new Thickness(20, 0, 20, 16);
                content.Add(detail);
            }
        }
        var notes = new VerticalStackLayout { Padding = 20, Spacing = 12 };
        if (!string.IsNullOrWhiteSpace(entry.Subject.TemporaryMark))
            notes.Add(new Label { Text = Localized.Format(SharedStrings.MarksProvisional, entry.Subject.TemporaryMark) });
        if (!string.IsNullOrWhiteSpace(entry.Subject.TemporaryMarkNote))
            notes.Add(new Label { Text = entry.Subject.TemporaryMarkNote, FontSize = 13 });
        if (!string.IsNullOrWhiteSpace(entry.Subject.SubjectNote))
            notes.Add(new Label { Text = entry.Subject.SubjectNote, FontSize = 13 });
        notes.Add(ReaderTheme.Metadata(new Label { Text = entry.SnapshotText, FontSize = 12 }));
        notes.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.MarksLimit, FontSize = 12 }));
        content.Add(notes);
        ReaderTheme.Apply(top);
        ReaderTheme.Apply(content);
    }

    private async Task OpenAsync(MarksEntry assessment)
    {
        if (assessment.Assessment is not { } mark) return;
        Busy = true;
        openedId = mark.Id;
        try
        {
            await Task.Run(() => session.Store.AcknowledgeMark(entry.Owner.Url, entry.Owner.Username,
                mark.SubjectId, mark.Id, mark.Version));
            var snapshot = await Task.Run(() => session.Store.LoadMarks(entry.Owner.Url, entry.Owner.Username)) ??
                throw new ObkException(SharedStrings.ErrorMarksNotDownloaded);
            var subject = snapshot.Data.Subjects.SingleOrDefault(subject => subject.Subject.Id == entry.Subject.Subject.Id) ??
                throw new ObkException(SharedStrings.ErrorMarksChanged);
            entry = new(entry.Owner, subject, snapshot);
            status.Text = "";
            status.IsVisible = false;
        }
        catch (ObkException error)
        {
            status.Text = error.Message;
            status.IsVisible = true;
            await DisplayAlertAsync(AppStrings.ReaderOperationFailedAlertTitle, error.Message, AppStrings.AlertOkButton);
        }
        finally { Busy = false; Render(); }
    }
}
