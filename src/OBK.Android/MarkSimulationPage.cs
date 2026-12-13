using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

internal sealed class MarkSimulationPage : ContentPage
{
    private readonly MarksEntry entry;
    internal MarkSimulationPage Rebuild() => new(entry);

    internal MarkSimulationPage(MarksEntry entry)
    {
        this.entry = entry;
        var simulation = MarkSimulation.For(entry) ?? throw new ObkException(SharedStrings.ErrorMarksInvalid);
        BindingContext = simulation;
        Title = SharedStrings.SimulationTitle;
        LanguageToolbar.Add(this);
        var layout = new VerticalStackLayout { Padding = 20, Spacing = 12 };
        var back = new Button { Text = SharedStrings.SimulationBack };
        back.Clicked += async (_, _) => await Navigation.PopAsync();
        layout.Add(back);
        layout.Add(new Label { Text = entry.Subject.Subject.Name, FontSize = 24, FontAttributes = FontAttributes.Bold });
        layout.Add(new Label { Text = entry.OwnerLabel, FontAttributes = FontAttributes.Bold });
        layout.Add(ReaderTheme.Metadata(new Label { Text = entry.Period, FontSize = 12 }));
        var baseline = new VerticalStackLayout { Spacing = 6 };
        baseline.Add(new Label { Text = SharedStrings.SimulationBaseline });
        baseline.Add(new Label { Text = simulation.Current.Text, FontSize = 28, FontAttributes = FontAttributes.Bold });
        baseline.Add(new Label { Text = SharedStrings.MarksSemesterEndEstimate });
        baseline.Add(new Label { Text = simulation.CurrentSemester, FontSize = 24, FontAttributes = FontAttributes.Bold });
        layout.Add(ReaderTheme.Panel(baseline, 16));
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
            var button = new Button { Text = grade.ToString(LanguageSettings.Culture), FontSize = 20,
                Padding = 0, MinimumHeightRequest = 48, BorderWidth = 1, CornerRadius = 6 };
            button.SetAppThemeColor(Button.BorderColorProperty, ReaderTheme.Accent, ReaderTheme.DarkAccent);
            button.Clicked += (_, _) => { simulation.Grade = value; UpdateSelection(); };
            buttons.Add(button);
            choices.Add(button, grade - 1);
        }
        layout.Add(choices);
        layout.Add(new Label { Text = SharedStrings.SimulationWeight });
        var weight = new Entry { Keyboard = Keyboard.Numeric };
        weight.SetBinding(Entry.TextProperty, new Binding(nameof(MarkSimulation.WeightText), mode: BindingMode.TwoWay));
        SemanticProperties.SetDescription(weight, SharedStrings.SimulationWeight);
        SemanticProperties.SetHint(weight, SharedStrings.SimulationWeightHelp);
        layout.Add(weight);
        layout.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.SimulationWeightHelp, FontSize = 12 }));
        var error = new Label();
        error.SetBinding(Label.TextProperty, nameof(MarkSimulation.Error));
        error.SetBinding(IsVisibleProperty, nameof(MarkSimulation.HasError));
        layout.Add(error);
        var result = new VerticalStackLayout { Spacing = 8 };
        result.Add(new Label { Text = SharedStrings.SimulationResult, FontSize = 18, FontAttributes = FontAttributes.Bold });
        result.Add(new Label { Text = SharedStrings.MarksAverage });
        var average = new Label { FontSize = 26, FontAttributes = FontAttributes.Bold };
        average.SetBinding(Label.TextProperty, nameof(MarkSimulation.AverageComparison));
        result.Add(average);
        result.Add(new Label { Text = SharedStrings.MarksSemesterEndEstimate });
        var semester = new Label { FontSize = 26, FontAttributes = FontAttributes.Bold };
        semester.SetBinding(Label.TextProperty, nameof(MarkSimulation.SemesterComparison));
        result.Add(semester);
        var prompt = new Label { Text = SharedStrings.SimulationChooseGrade };
        prompt.SetBinding(IsVisibleProperty, nameof(MarkSimulation.NeedsGrade));
        result.Add(prompt);
        layout.Add(ReaderTheme.Panel(result, 16));
        layout.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.SimulationNotice, FontSize = 12 }));
        if (simulation.HasSkipped)
            layout.Add(ReaderTheme.Metadata(new Label { Text = simulation.SkippedNotice, FontSize = 12 }));
        if (simulation.HasEstimates)
            layout.Add(ReaderTheme.Metadata(new Label { Text = simulation.EstimationNotice, FontSize = 12 }));
        var reset = new Button { Text = SharedStrings.SimulationReset };
        reset.Clicked += (_, _) => { simulation.Reset(); UpdateSelection(); };
        layout.Add(reset);
        Content = new ScrollView { Content = layout };
        ReaderTheme.Apply(this);
        UpdateSelection();
    }
}
