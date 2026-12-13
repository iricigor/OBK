using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

// Mark, weight and result controls shown below the Simulate chart.
internal static class MarkSimulationPanel
{
    internal static View Create(MarkSimulation simulation)
    {
        var layout = new VerticalStackLayout { Spacing = 10, BindingContext = simulation };
        layout.Add(new Label { Text = SharedStrings.SimulationGrade, FontAttributes = FontAttributes.Bold });
        var choices = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star),
            new(GridLength.Star), new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 6 };
        var buttons = new List<Button>();
        void UpdateSelection()
        {
            for (var index = 0; index < buttons.Count; index++)
            {
                var button = buttons[index];
                var selected = simulation.Grade == index + 1;
                button.SetAppThemeColor(Button.BackgroundColorProperty, selected ? ReaderTheme.Accent : ReaderTheme.Surface,
                    selected ? ReaderTheme.DarkAccent : ReaderTheme.DarkSurface);
                button.SetAppThemeColor(Button.TextColorProperty, selected ? Colors.White : ReaderTheme.Accent,
                    selected ? Color.FromArgb("#202020") : ReaderTheme.DarkAccent);
                SemanticProperties.SetDescription(button, selected
                    ? Localized.Format(Localization.AppStrings.ReaderOptionSelected, button.Text)
                    : SharedStrings.SimulationGrade + ": " + button.Text);
            }
        }
        for (var grade = 1; grade <= 5; grade++)
        {
            var value = grade;
            var button = new Button { Text = grade.ToString(LanguageSettings.Culture), FontSize = 18,
                Padding = 0, MinimumHeightRequest = 48, BorderWidth = 1, CornerRadius = 6 };
            button.SetAppThemeColor(Button.BorderColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
            button.Clicked += (_, _) => { simulation.Grade = value; UpdateSelection(); };
            buttons.Add(button);
            choices.Add(button, grade - 1);
        }
        layout.Add(choices);
        var weightRow = new Grid { ColumnDefinitions = [new(GridLength.Star), new(96)], ColumnSpacing = 12 };
        weightRow.Add(new Label { Text = SharedStrings.SimulationWeight, FontAttributes = FontAttributes.Bold,
            VerticalOptions = LayoutOptions.Center });
        var weight = new Entry { Keyboard = Keyboard.Numeric, HorizontalTextAlignment = TextAlignment.Center };
        weight.SetBinding(Entry.TextProperty, new Binding(nameof(MarkSimulation.WeightText), mode: BindingMode.TwoWay));
        SemanticProperties.SetDescription(weight, SharedStrings.SimulationWeight);
        SemanticProperties.SetHint(weight, SharedStrings.SimulationWeightHelp);
        weightRow.Add(weight, 1);
        layout.Add(weightRow);
        var error = new Label { FontSize = 13 };
        error.SetAppThemeColor(Label.TextColorProperty, ReaderTheme.Danger, ReaderTheme.DarkDanger);
        error.SetBinding(Label.TextProperty, nameof(MarkSimulation.Error));
        error.SetBinding(VisualElement.IsVisibleProperty, nameof(MarkSimulation.HasError));
        layout.Add(error);
        var result = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 16, RowSpacing = 4,
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)] };
        var heading = new Label { Text = SharedStrings.SimulationResult, FontSize = 18, FontAttributes = FontAttributes.Bold };
        result.Add(heading, 0, 0);
        Grid.SetColumnSpan(heading, 2);
        result.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.MarksAverage, FontSize = 13 }), 0, 1);
        result.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.MarksSemesterEndEstimate, FontSize = 13 }), 1, 1);
        View Comparison(string current, string resultPath, bool colored)
        {
            var value = new Label { FontSize = 32, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.End };
            value.SetBinding(Label.TextProperty, resultPath);
            if (colored)
            {
                void Color()
                {
                    if (simulation.ResultBand is { } band)
                        value.TextColor = GradeChartView.GradeColor(band, Application.Current?.RequestedTheme == AppTheme.Dark);
                    else value.ClearValue(Label.TextColorProperty);
                }
                simulation.PropertyChanged += (_, _) => Color();
                Color();
            }
            return new HorizontalStackLayout
            {
                Spacing = 0,
                Children =
                {
                    ReaderTheme.Metadata(new Label { Text = current + " → ", FontSize = 20, VerticalTextAlignment = TextAlignment.End }),
                    value
                }
            };
        }
        result.Add(Comparison(simulation.Current.Text, nameof(MarkSimulation.ResultAverageText), false), 0, 2);
        result.Add(Comparison(simulation.CurrentSemester, nameof(MarkSimulation.ResultSemesterText), true), 1, 2);
        var card = new Border
        {
            Content = result, Padding = new Thickness(16, 14), StrokeThickness = 2,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }
        };
        card.SetAppThemeColor(Border.BackgroundColorProperty, ReaderTheme.RelatedSurface, ReaderTheme.DarkRelatedSurface);
        card.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(ReaderTheme.Accent), new SolidColorBrush(ReaderTheme.DarkAccent));
        layout.Add(card);
        var prompt = ReaderTheme.Metadata(new Label { Text = SharedStrings.SimulationChooseGrade, FontSize = 12 });
        prompt.SetBinding(VisualElement.IsVisibleProperty, nameof(MarkSimulation.NeedsGrade));
        layout.Add(prompt);
        layout.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.SimulationWeightHelp, FontSize = 12 }));
        layout.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.SimulationNotice, FontSize = 12 }));
        if (simulation.HasSkipped)
            layout.Add(ReaderTheme.Metadata(new Label { Text = simulation.SkippedNotice, FontSize = 12 }));
        if (simulation.HasEstimates)
            layout.Add(ReaderTheme.Metadata(new Label { Text = simulation.EstimationNotice, FontSize = 12 }));
        var reset = ReaderTheme.StartAlignedButton(new Button { Text = SharedStrings.SimulationReset });
        reset.Clicked += (_, _) => { simulation.Reset(); UpdateSelection(); };
        layout.Add(reset);
        UpdateSelection();
        return layout;
    }
}