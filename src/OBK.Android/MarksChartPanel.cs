using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class MarksChartPanel : VerticalStackLayout
{
    internal MarksChartPanel(ReaderSession session, SubjectGrades? grades, GradeHistory history,
        Action<string> open, string? selectedId = null, SubjectPercentages? percentages = null, string? barsUnavailable = null,
        Func<Task>? simulate = null, bool canSimulate = false, string? simulateHint = null)
    {
        Spacing = 0;
        var host = new VerticalStackLayout { Spacing = 8, Margin = new Thickness(20, 0, 20, 12) };
        var controls = new Grid
        {
            ColumnDefinitions = simulate is null ? [new(GridLength.Star), new(GridLength.Star)]
                : [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)],
            ColumnSpacing = 8, Margin = new Thickness(20, 12, 20, 12)
        };
        var bars = new Button { Text = SharedStrings.MarksBars, CornerRadius = 6, BorderWidth = 1, MinimumHeightRequest = 48 };
        var graph = new Button { Text = SharedStrings.MarksGraph, CornerRadius = 6, BorderWidth = 1, MinimumHeightRequest = 48 };
        foreach (var button in new[] { bars, graph })
        {
            SemanticProperties.SetHint(button, SharedStrings.MarksChartToggleHint);
            ToolTipProperties.SetText(button, SharedStrings.MarksChartToggleHint);
        }
        void Update()
        {
            var showBars = session.MarksChart == SubjectChartMode.Bars;
            var showGraph = session.MarksChart == SubjectChartMode.Graph;
            void SetButton(Button button, bool selected)
            {
                button.SetAppThemeColor(Button.BackgroundColorProperty, selected ? ReaderTheme.Accent : ReaderTheme.Surface,
                    selected ? ReaderTheme.DarkAccent : ReaderTheme.DarkSurface);
                button.SetAppThemeColor(Button.TextColorProperty, selected ? Colors.White : ReaderTheme.Accent,
                    selected ? Color.FromArgb("#202020") : ReaderTheme.DarkAccent);
                button.SetAppThemeColor(Button.BorderColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
                SemanticProperties.SetDescription(button, selected
                    ? Localized.Format(AppStrings.ReaderOptionSelected, button.Text) : button.Text);
            }
            SetButton(bars, showBars);
            SetButton(graph, showGraph);
            host.Children.Clear();
            host.IsVisible = showBars || showGraph;
            if (showBars)
            {
                if (percentages?.Items.Count > 0 || grades is not null)
                {
                    var timeline = percentages is not null ? GradeChartView.Timeline(percentages) : GradeChartView.Timeline(grades!);
                    timeline.SelectedId = selectedId;
                    timeline.MarkTapped += open;
                    host.Add(timeline);
                }
                else host.Add(ReaderTheme.Metadata(new Label { Text = barsUnavailable ?? SharedStrings.MarksBarsUnavailable,
                    FontSize = 12, HeightRequest = GradeChart.TimelineHeight }));
            }
            if (showGraph)
            {
                var tile = new Grid { HeightRequest = GradeChart.HistoryHeight };
                if (history.Available) tile.Add(GradeChartView.History(history));
                else tile.Add(ReaderTheme.Metadata(new Label { Text = history.Brief, FontSize = 12,
                    Margin = new Thickness(0, 0, 52, 0) }));
                var info = ReaderTheme.Icon("info", SharedStrings.MarksHistoryInfo);
                info.HorizontalOptions = LayoutOptions.End;
                info.VerticalOptions = LayoutOptions.Start;
                ToolTipProperties.SetText(info, history.Explanation);
                SemanticProperties.SetHint(info, history.Explanation);
                info.Clicked += async (_, _) =>
                {
                    if (Window?.Page is Page page)
                        await page.DisplayAlertAsync(SharedStrings.MarksHistoryTitle, history.Explanation, AppStrings.AlertOkButton);
                };
                tile.Add(info);
                host.Add(tile);
            }
            ReaderTheme.Apply(host);
        }
        bars.Clicked += (_, _) =>
        {
            session.MarksChart = session.MarksChart == SubjectChartMode.Bars ? SubjectChartMode.Hidden : SubjectChartMode.Bars;
            Update();
        };
        graph.Clicked += (_, _) =>
        {
            session.MarksChart = session.MarksChart == SubjectChartMode.Graph ? SubjectChartMode.Hidden : SubjectChartMode.Graph;
            Update();
        };
        controls.Add(bars);
        controls.Add(graph, 1);
        if (simulate is not null)
        {
            var simulateButton = new Button
            {
                Text = SharedStrings.SimulationOpen, CornerRadius = 6, BorderWidth = 1, MinimumHeightRequest = 48,
                Opacity = canSimulate ? 1 : 0.45
            };
            simulateButton.SetAppThemeColor(Button.BackgroundColorProperty, ReaderTheme.Surface, ReaderTheme.DarkSurface);
            simulateButton.SetAppThemeColor(Button.TextColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
            simulateButton.SetAppThemeColor(Button.BorderColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
            SemanticProperties.SetHint(simulateButton, simulateHint ?? "");
            // Stays tappable when unavailable so the reason can be read; Android shows no tooltips on disabled buttons.
            simulateButton.Clicked += async (_, _) =>
            {
                if (canSimulate) await simulate();
                else if (Window?.Page is Page page)
                    await page.DisplayAlertAsync(SharedStrings.SimulationOpen, simulateHint ?? "", AppStrings.AlertOkButton);
            };
            controls.Add(simulateButton, 2);
        }
        Add(controls);
        Add(host);
        Update();
    }
}
