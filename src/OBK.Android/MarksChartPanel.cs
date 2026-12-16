using OBK.AndroidApp.Localization;
using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class MarksChartPanel : VerticalStackLayout
{
    internal MarksChartPanel(ReaderSession session, SubjectGrades? grades, GradeHistory history,
        Action<string> open, string? selectedId = null, SubjectPercentages? percentages = null, string? barsUnavailable = null,
        bool allowSimulation = false, MarkSimulation? simulation = null, string? simulationHint = null,
        Action<bool>? simulationShown = null, MarkJoker? joker = null)
    {
        Spacing = 0;
        var host = new VerticalStackLayout { Spacing = 8, Margin = new Thickness(20, 0, 20, 12) };
        var controls = new Grid
        {
            ColumnDefinitions = allowSimulation ? [new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)]
                : [new(GridLength.Star), new(GridLength.Star)],
            ColumnSpacing = 8, Margin = new Thickness(20, 12, 20, 12)
        };
        var bars = new Button { Text = SharedStrings.MarksBars, CornerRadius = 6, BorderWidth = 1, MinimumHeightRequest = 48 };
        var graph = new Button { Text = SharedStrings.MarksGraph, CornerRadius = 6, BorderWidth = 1, MinimumHeightRequest = 48 };
        var simulate = new Button { Text = "", CornerRadius = 6, BorderWidth = 1, MinimumHeightRequest = 48 };
        // A MAUI Button cannot mix text opacities, so the two-line caption is a label drawn over it.
        var simulateCaption = new Label
        {
            InputTransparent = true, HorizontalTextAlignment = TextAlignment.Center,
            HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center
        };
        var simulateCell = new Grid { Children = { simulate, simulateCaption } };
        foreach (var button in new[] { bars, graph })
        {
            SemanticProperties.SetHint(button, SharedStrings.MarksChartToggleHint);
            ToolTipProperties.SetText(button, SharedStrings.MarksChartToggleHint);
        }
        SemanticProperties.SetHint(simulate, simulationHint ?? "");
        ToolTipProperties.SetText(simulate, simulationHint ?? "");
        var simulationChart = new Grid { HeightRequest = GradeChart.TimelineHeight };
        void RedrawSimulation()
        {
            simulationChart.Children.Clear();
            simulationChart.Add(GradeChartView.Timeline(simulation!.Timeline));
        }
        void OnSimulationChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => RedrawSimulation();
        if (simulation is not null)
        {
            // The detail page owns the experiment; detach so a discarded panel is not kept alive by it.
            Loaded += (_, _) => { simulation.PropertyChanged -= OnSimulationChanged; simulation.PropertyChanged += OnSimulationChanged; };
            Unloaded += (_, _) => simulation.PropertyChanged -= OnSimulationChanged;
        }
        var jokerChart = new Grid { HeightRequest = GradeChart.TimelineHeight };
        void RedrawJoker()
        {
            jokerChart.Children.Clear();
            var timeline = GradeChartView.Timeline(joker!.Timeline);
            timeline.MarkTapped += joker.Toggle;
            jokerChart.Add(timeline);
        }
        void OnJokerChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => RedrawJoker();
        if (joker is not null)
        {
            Loaded += (_, _) => { joker.PropertyChanged -= OnJokerChanged; joker.PropertyChanged += OnJokerChanged; };
            Unloaded += (_, _) => joker.PropertyChanged -= OnJokerChanged;
        }
        void UpdateSimulateCaption(bool selected, bool shown, bool erase)
        {
            var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
            var color = selected ? dark ? Color.FromArgb("#202020") : Colors.White : dark ? ReaderTheme.DarkAccent : ReaderTheme.Accent;
            var pale = color.WithAlpha(0.55f);
            var caption = new FormattedString { Spans = { new Span { Text = SharedStrings.SimulationOpen, TextColor = color } } };
            if (shown)
            {
                caption.Spans.Add(new Span { Text = "\n" + SharedStrings.SimulationModeNew, FontSize = 12, TextColor = erase ? pale : color });
                caption.Spans.Add(new Span { Text = " / ", FontSize = 12, TextColor = pale });
                caption.Spans.Add(new Span { Text = SharedStrings.SimulationModeErase, FontSize = 12, TextColor = erase ? color : pale });
            }
            simulateCaption.FormattedText = caption;
            var name = shown ? SharedStrings.SimulationOpen + ": " + (erase ? SharedStrings.SimulationModeErase : SharedStrings.SimulationModeNew)
                : SharedStrings.SimulationOpen;
            SemanticProperties.SetDescription(simulate, selected ? Localized.Format(AppStrings.ReaderOptionSelected, name) : name);
        }
        void Update()
        {
            var showBars = session.MarksChart == SubjectChartMode.Bars;
            var showGraph = session.MarksChart == SubjectChartMode.Graph;
            var showSimulation = allowSimulation && session.MarksChart == SubjectChartMode.Simulate;
            var showJoker = allowSimulation && session.MarksChart == SubjectChartMode.Joker;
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
            SetButton(simulate, showSimulation || showJoker);
            UpdateSimulateCaption(showSimulation || showJoker, showSimulation || showJoker, showJoker);
            host.Children.Clear();
            host.IsVisible = showBars || showGraph || showSimulation || showJoker;
            simulationShown?.Invoke(showSimulation || showJoker);
            if (showSimulation)
            {
                if (simulation is null)
                    host.Add(ReaderTheme.Metadata(new Label { Text = simulationHint ?? "", FontSize = 12,
                        HeightRequest = GradeChart.TimelineHeight }));
                else
                {
                    RedrawSimulation();
                    host.Add(simulationChart);
                    host.Add(MarkSimulationPanel.Create(simulation));
                }
            }
            if (showJoker)
            {
                if (joker is null)
                    host.Add(ReaderTheme.Metadata(new Label { Text = simulationHint ?? "", FontSize = 12,
                        HeightRequest = GradeChart.TimelineHeight }));
                else
                {
                    RedrawJoker();
                    host.Add(jokerChart);
                    host.Add(MarkJokerPanel.Create(joker));
                }
            }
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
        if (allowSimulation)
        {
            // One button cycles: off → new (add a mark) → erase (joker) → off.
            simulate.Clicked += (_, _) =>
            {
                session.MarksChart = session.MarksChart switch
                {
                    SubjectChartMode.Simulate => SubjectChartMode.Joker,
                    SubjectChartMode.Joker => SubjectChartMode.Hidden,
                    _ => SubjectChartMode.Simulate
                };
                Update();
            };
            controls.Add(simulateCell, 2);
        }
        Add(controls);
        Add(host);
        Update();
    }
}
