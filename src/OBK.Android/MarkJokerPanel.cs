using OBK.Core;
using OBK.Core.Localization;

namespace OBK.AndroidApp;

// Result card shown below the Simulate joker chart; bars are tapped in the chart to erase a mark.
internal static class MarkJokerPanel
{
    internal static View Create(MarkJoker joker)
    {
        var layout = new VerticalStackLayout { Spacing = 10, BindingContext = joker };
        var result = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 16, RowSpacing = 4,
            RowDefinitions = [new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Auto)] };
        var heading = new Label { Text = SharedStrings.JokerResult, FontSize = 18, FontAttributes = FontAttributes.Bold };
        result.Add(heading, 0, 0);
        Grid.SetColumnSpan(heading, 2);
        result.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.MarksAverage, FontSize = 13 }), 0, 1);
        result.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.MarksSemesterEndEstimate, FontSize = 13 }), 1, 1);
        var comparisons = new List<Action>();
        // One label with spans keeps the current value, arrow and result on a shared baseline.
        View Comparison(Func<string> current, Func<string> next, bool colored)
        {
            var label = new Label();
            void Update()
            {
                var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
                var muted = dark ? ReaderTheme.DarkMessageHeaderSecondary : ReaderTheme.MessageHeaderSecondary;
                var value = new Span { Text = next(), FontSize = 32, FontAttributes = FontAttributes.Bold };
                if (colored && joker.ResultBand is { } band) value.TextColor = GradeChartView.GradeColor(band, dark);
                label.FormattedText = new FormattedString
                {
                    Spans = { new Span { Text = current() + " → ", FontSize = 20, TextColor = muted }, value }
                };
            }
            comparisons.Add(Update);
            Update();
            return label;
        }
        result.Add(Comparison(() => joker.Current.Text, () => joker.ResultAverageText, false), 0, 2);
        result.Add(Comparison(() => joker.CurrentSemester, () => joker.ResultSemesterText, true), 1, 2);
        var details = new VerticalStackLayout { Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        var erased = ReaderTheme.Metadata(new Label { FontSize = 13 });
        erased.SetBinding(Label.TextProperty, nameof(MarkJoker.ErasedText));
        erased.SetBinding(VisualElement.IsVisibleProperty, nameof(MarkJoker.HasErased));
        details.Add(erased);
        var none = ReaderTheme.Metadata(new Label { Text = SharedStrings.JokerNoneRemaining, FontSize = 13 });
        none.SetBinding(VisualElement.IsVisibleProperty, nameof(MarkJoker.NoneRemaining));
        details.Add(none);
        var prompt = ReaderTheme.Metadata(new Label { Text = SharedStrings.JokerChooseMark, FontSize = 13 });
        prompt.SetBinding(VisualElement.IsVisibleProperty, nameof(MarkJoker.NeedsSelection));
        details.Add(prompt);
        result.Add(details, 0, 3);
        Grid.SetColumnSpan(details, 2);
        var card = new Border
        {
            Content = result, Padding = new Thickness(16, 14), StrokeThickness = 2,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 }
        };
        card.SetAppThemeColor(Border.BackgroundColorProperty, ReaderTheme.RelatedSurface, ReaderTheme.DarkRelatedSurface);
        card.SetAppTheme<Brush>(Border.StrokeProperty, new SolidColorBrush(ReaderTheme.Accent), new SolidColorBrush(ReaderTheme.DarkAccent));
        layout.Add(card);
        layout.Add(ReaderTheme.Metadata(new Label { Text = SharedStrings.JokerNotice, FontSize = 12 }));
        if (joker.HasSkipped)
            layout.Add(ReaderTheme.Metadata(new Label { Text = joker.SkippedNotice, FontSize = 12 }));
        if (joker.HasEstimates)
            layout.Add(ReaderTheme.Metadata(new Label { Text = joker.EstimationNotice, FontSize = 12 }));
        var reset = ReaderTheme.StartAlignedButton(new Button { Text = SharedStrings.SimulationReset });
        reset.SetBinding(VisualElement.IsEnabledProperty, nameof(MarkJoker.HasErased));
        reset.Clicked += (_, _) => joker.Reset();
        layout.Add(reset);
        // Detach when the card leaves the page so the cached joker does not keep old cards alive.
        void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => comparisons.ForEach(update => update());
        layout.Loaded += (_, _) => { joker.PropertyChanged -= OnChanged; joker.PropertyChanged += OnChanged; };
        layout.Unloaded += (_, _) => joker.PropertyChanged -= OnChanged;
        return layout;
    }
}
