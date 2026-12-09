using OBK.Core;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace OBK.App;

public enum GradeChartMode { Gauge, CompactGauge, Timeline, PercentGauge, History }

public sealed class GradeChartView : FrameworkElement
{
    public static readonly DependencyProperty GradesProperty = Register(nameof(Grades), typeof(SubjectGrades));
    public static readonly DependencyProperty PercentagesProperty = Register(nameof(Percentages), typeof(SubjectPercentages));
    public static readonly DependencyProperty AverageProperty = Register(nameof(Average), typeof(GradeAverage));
    public static readonly DependencyProperty PercentProperty = Register(nameof(Percent), typeof(PercentAverage));
    public static readonly DependencyProperty HistoryProperty = Register(nameof(History), typeof(GradeHistory));
    public static readonly DependencyProperty ModeProperty = Register(nameof(Mode), typeof(GradeChartMode), GradeChartMode.Gauge);
    public static readonly DependencyProperty SelectedIdProperty = Register(nameof(SelectedId), typeof(string));
    public static readonly DependencyProperty HoveredIdProperty = DependencyProperty.Register(nameof(HoveredId), typeof(string), typeof(GradeChartView),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty IsDarkProperty = Register(nameof(IsDark), typeof(bool), false);
    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(GradeChartView));
    private GradeChartLayout? layout;

    public SubjectGrades? Grades { get => (SubjectGrades?)GetValue(GradesProperty); set => SetValue(GradesProperty, value); }
    public SubjectPercentages? Percentages { get => (SubjectPercentages?)GetValue(PercentagesProperty); set => SetValue(PercentagesProperty, value); }
    public GradeAverage? Average { get => (GradeAverage?)GetValue(AverageProperty); set => SetValue(AverageProperty, value); }
    public PercentAverage? Percent { get => (PercentAverage?)GetValue(PercentProperty); set => SetValue(PercentProperty, value); }
    public GradeHistory? History { get => (GradeHistory?)GetValue(HistoryProperty); set => SetValue(HistoryProperty, value); }
    public GradeChartMode Mode { get => (GradeChartMode)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public string? SelectedId { get => (string?)GetValue(SelectedIdProperty); set => SetValue(SelectedIdProperty, value); }
    public string? HoveredId { get => (string?)GetValue(HoveredIdProperty); set => SetValue(HoveredIdProperty, value); }
    public bool IsDark { get => (bool)GetValue(IsDarkProperty); set => SetValue(IsDarkProperty, value); }
    public ICommand? Command { get => (ICommand?)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }

    private static DependencyProperty Register(string name, Type type, object? value = null) =>
        DependencyProperty.Register(name, type, typeof(GradeChartView), new FrameworkPropertyMetadata(value,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure,
            (d, _) => ((GradeChartView)d).UpdateName()));

    private GradeAverage? GaugeAverage => Average ?? Grades?.Average;

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    private void UpdateName() => AutomationProperties.SetName(this, Mode switch
    {
        GradeChartMode.Timeline => Percentages?.AccessibleName ?? Grades?.TimelineName ?? "",
        GradeChartMode.History => History?.AccessibleName ?? "",
        GradeChartMode.PercentGauge => Percent?.GaugeName ?? "",
        _ => Grades?.GaugeName ?? GaugeAverage?.Text ?? ""
    });

    private GradeChartLayout? Build(double width) => Mode switch
    {
        GradeChartMode.Timeline when Percentages is { } percentages => GradeChart.PercentTimeline(percentages, width, SelectedId, HoveredId),
        GradeChartMode.Timeline => Grades is { } grades ? GradeChart.Timeline(grades, width, SelectedId, HoveredId) : null,
        GradeChartMode.History => History is { Available: true } history ? GradeChart.History(history, width) : null,
        GradeChartMode.PercentGauge => Percent is { } percent ? GradeChart.PercentGauge(percent, width) : null,
        GradeChartMode.CompactGauge when Percent is { } share => GradeChart.PercentGauge(share, width, compact: true),
        _ => GaugeAverage is { } average ? GradeChart.Gauge(average, width, Mode == GradeChartMode.CompactGauge) : null
    };

    protected override Size MeasureOverride(Size available)
    {
        var height = Mode switch
        {
            GradeChartMode.Timeline => Grades is null && Percentages is null ? 0 : GradeChart.TimelineHeight,
            GradeChartMode.History => History?.Available == true ? GradeChart.HistoryHeight : 0,
            GradeChartMode.CompactGauge => GaugeAverage is null && Percent is null ? 0 : GradeChart.CompactGaugeHeight,
            GradeChartMode.PercentGauge => Percent is null ? 0 : GradeChart.GaugeHeight,
            _ => GaugeAverage is null ? 0 : GradeChart.GaugeHeight
        };
        return new(double.IsInfinity(available.Width) ? 0 : available.Width, height);
    }

    protected override void OnRender(DrawingContext context)
    {
        layout = Build(ActualWidth);
        // Transparent fill makes the whole chart hit-testable, not just painted pixels.
        context.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (layout is null) return;
        var typeface = new Typeface(TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var bold = new Typeface(typeface.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        foreach (var shape in layout.Shapes)
        {
            var brush = Ink(shape);
            switch (shape.Kind)
            {
                case ChartShapeKind.Rect when shape.Ink is ChartInk.Selection or ChartInk.Hover:
                    context.DrawRoundedRectangle(null, new Pen(brush, 2), Rect(shape), shape.Radius, shape.Radius);
                    break;
                case ChartShapeKind.Rect when shape.Hatched:
                    var area = Rect(shape);
                    context.PushClip(new RectangleGeometry(area));
                    var hatch = new Pen(brush, 1.5);
                    for (var x = area.Left - area.Height; x < area.Right; x += 5)
                        context.DrawLine(hatch, new(x, area.Bottom), new(x + area.Height, area.Top));
                    context.Pop();
                    context.DrawRectangle(null, new Pen(brush, 1) { DashStyle = DashStyles.Dash }, area);
                    break;
                case ChartShapeKind.Rect:
                    context.DrawRoundedRectangle(brush, null, Rect(shape), shape.Radius, shape.Radius);
                    break;
                case ChartShapeKind.Line:
                    context.DrawLine(new Pen(brush, shape.Bold ? 3 : 1) { DashStyle = shape.Dashed ? DashStyles.Dash : DashStyles.Solid }, new(shape.X, shape.Y),
                        new(shape.X + shape.Width, shape.Y + shape.Height));
                    break;
                case ChartShapeKind.Text:
                    var text = new FormattedText(shape.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                        shape.Bold ? bold : typeface, shape.FontSize, brush, dpi)
                    {
                        TextAlignment = shape.Align switch
                        {
                            ChartAlign.Start => TextAlignment.Left, ChartAlign.End => TextAlignment.Right, _ => TextAlignment.Center
                        },
                        MaxTextWidth = shape.Width, MaxLineCount = 1, Trimming = TextTrimming.None
                    };
                    context.DrawText(text, new(shape.X, shape.Y + (shape.Height - text.Height) / 2));
                    break;
            }
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (Mode != GradeChartMode.Timeline || layout?.Hit(e.GetPosition(this).X) is not { } id) return;
        if (Command?.CanExecute(id) == true) Command.Execute(id);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var id = Mode == GradeChartMode.Timeline ? layout?.Hit(e.GetPosition(this).X) : null;
        Cursor = id is not null ? Cursors.Hand : null;
        if (Mode == GradeChartMode.Timeline && HoveredId != id) HoveredId = id;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (Mode == GradeChartMode.Timeline) HoveredId = null;
    }

    private static Rect Rect(ChartShape shape) => new(shape.X, shape.Y, Math.Max(0, shape.Width), Math.Max(0, shape.Height));

    private Brush Ink(ChartShape shape) => shape.Ink switch
    {
        ChartInk.Grade => Resource("Grade" + shape.Grade),
        ChartInk.GradeMuted => Muted(Resource("Grade" + shape.Grade), Resource("RelatedSurface")),
        ChartInk.OnGrade => Resource("OnGrade" + shape.Grade),
        ChartInk.GradeText => shape.Grade is >= 1 and <= 5 ? Resource("GradeText" + shape.Grade) : Resource("MessageHeaderSecondary"),
        ChartInk.Unknown => Resource("GradeUnknown"),
        ChartInk.Secondary => Resource("MessageHeaderSecondary"),
        ChartInk.Grid => Resource("RelatedStroke", 0.35),
        ChartInk.Target => Resource("TextSecondary"),
        ChartInk.Text or ChartInk.Selection => Resource("TextPrimary"),
        ChartInk.Hover or ChartInk.Accent => Resource("Accent"),
        ChartInk.Gradient => Gradient(shape),
        ChartInk.GradeValue => ValueBrush(shape.GradeValue),
        _ => Resource("TextPrimary")
    };

    private Brush Gradient(ChartShape shape)
    {
        var brush = shape.GradientHeight > 0
            ? new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new(0, shape.GradientTop),
                EndPoint = new(0, shape.GradientTop + shape.GradientHeight)
            }
            : new LinearGradientBrush { StartPoint = new(0, 0.5), EndPoint = new(1, 0.5) };
        for (var grade = 1; grade <= 5; grade++)
            brush.GradientStops.Add(new(((SolidColorBrush)Resource("Grade" + grade)).Color, (grade - 1) / 4.0));
        brush.Freeze();
        return brush;
    }

    private Brush ValueBrush(decimal value)
    {
        var (grade, fraction) = GradeChart.ColorBlend(value);
        var a = ((SolidColorBrush)Resource("Grade" + grade)).Color;
        var b = ((SolidColorBrush)Resource("Grade" + (grade + 1))).Color;
        byte Mix(byte x, byte y) => (byte)Math.Round(x + (y - x) * fraction);
        var brush = new SolidColorBrush(Color.FromRgb(Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B)));
        brush.Freeze();
        return brush;
    }

    private Brush Resource(string key, double opacity = 1)
    {
        var brush = TryFindResource(key) as SolidColorBrush ?? Brushes.Gray;
        if (opacity >= 1) return brush;
        var faded = new SolidColorBrush(brush.Color) { Opacity = opacity };
        faded.Freeze();
        return faded;
    }

    private static Brush Muted(Brush grade, Brush surface)
    {
        var a = ((SolidColorBrush)grade).Color;
        var b = ((SolidColorBrush)surface).Color;
        static byte Mix(byte x, byte y) => (byte)(x * 0.3 + y * 0.7);
        var brush = new SolidColorBrush(Color.FromRgb(Mix(a.R, b.R), Mix(a.G, b.G), Mix(a.B, b.B)));
        brush.Freeze();
        return brush;
    }
}
