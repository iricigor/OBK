using OBK.Core;
using OBK.AndroidApp.Localization;
using Font = Microsoft.Maui.Graphics.Font;

namespace OBK.AndroidApp;

internal sealed class GradeChartView : GraphicsView, IDrawable
{
    private static readonly string[] LightGrade = ["#107C10", "#8AAE14", "#C99A00", "#E07020", "#C42B1C"];
    private static readonly string[] DarkGrade = ["#4CC36B", "#CBE36A", "#F2C744", "#F7934C", "#FF6B5B"];
    private static readonly string[] LightOnGrade = ["#FFFFFF", "#1A1A1A", "#1A1A1A", "#1A1A1A", "#FFFFFF"];
    private static readonly string[] LightGradeText = ["#107C10", "#4F6B00", "#7A5C00", "#A84A0A", "#B32515"];
    private static readonly string[] DarkGradeText = ["#7EE08F", "#D7EC8A", "#F5D36B", "#F9AC74", "#FF9486"];
    private readonly SubjectGrades? grades;
    private readonly SubjectPercentages? percentages;
    private readonly GradeAverage? average;
    private readonly bool timeline;
    private readonly bool compact;
    private PercentAverage? percent;
    private GradeHistory? history;
    private GradeChartLayout? layout;

    internal string? SelectedId { get; set; }
    internal event Action<string>? MarkTapped;

    private GradeChartView(SubjectGrades? grades, GradeAverage? average, bool timeline, bool compact,
        SubjectPercentages? percentages = null)
    {
        this.grades = grades;
        this.percentages = percentages;
        this.average = average ?? grades?.Average;
        this.timeline = timeline;
        this.compact = compact;
        Drawable = this;
        HeightRequest = timeline ? GradeChart.TimelineHeight :
            compact ? GradeChart.CompactGaugeHeight : GradeChart.GaugeHeight;
        SemanticProperties.SetDescription(this, timeline ? percentages?.AccessibleName ?? grades!.TimelineName :
            grades?.GaugeName ?? this.average?.Text ?? "");
        if (timeline)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, args) =>
            {
                if (args.GetPosition(this) is { } point && layout?.Hit(point.X) is { } id) MarkTapped?.Invoke(id);
            };
            GestureRecognizers.Add(tap);
        }
        Loaded += (_, _) => { if (Application.Current is { } app) app.RequestedThemeChanged += OnThemeChanged; };
        Unloaded += (_, _) => { if (Application.Current is { } app) app.RequestedThemeChanged -= OnThemeChanged; };
    }

    private void OnThemeChanged(object? sender, AppThemeChangedEventArgs args) => Invalidate();

    internal static GradeChartView Gauge(SubjectGrades grades) => new(grades, null, false, false);
    internal static VerticalStackLayout CompactGauge(OverallGrade overall)
    {
        var chart = new GradeChartView(null, overall.Average, false, true) { percent = overall.Percent };
        var scale = new Grid { ColumnDefinitions = [new(GridLength.Star), new(GridLength.Star)], ColumnSpacing = 8 };
        scale.Add(ReaderTheme.Metadata(new Label
        {
            Text = overall.Percent is null ? AppStrings.MarksGradeBest : AppStrings.MarksPercentBest,
            LineBreakMode = LineBreakMode.WordWrap
        }, "ListSenderSize"));
        scale.Add(ReaderTheme.Metadata(new Label
        {
            Text = overall.Percent is null ? AppStrings.MarksGradeWorst : AppStrings.MarksPercentWorst,
            HorizontalTextAlignment = TextAlignment.End, LineBreakMode = LineBreakMode.WordWrap
        }, "ListSenderSize"), 1);
        return new VerticalStackLayout { Spacing = 0, Children = { chart, scale } };
    }
    internal static GradeChartView Timeline(SubjectGrades grades) => new(grades, null, true, false);
    internal static GradeChartView Timeline(SubjectPercentages percentages) => new(null, null, true, false, percentages);
    internal static GradeChartView History(GradeHistory history)
    {
        var view = new GradeChartView(null, null, false, false) { history = history, HeightRequest = GradeChart.HistoryHeight };
        SemanticProperties.SetDescription(view, history.AccessibleName);
        return view;
    }
    internal static GradeChartView PercentGauge(PercentAverage percent)
    {
        var view = new GradeChartView(null, null, false, false) { percent = percent };
        SemanticProperties.SetDescription(view, percent.GaugeName);
        return view;
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        var width = dirtyRect.Width;
        layout = history is { } past ? GradeChart.History(past, width) :
            percent is { } share ? GradeChart.PercentGauge(share, width, compact) :
            timeline ? percentages is { } values ? GradeChart.PercentTimeline(values, width, SelectedId) :
                GradeChart.Timeline(grades!, width, SelectedId) :
            average is { } value ? GradeChart.Gauge(value, width, compact) : null;
        if (layout is null) return;
        var dark = Application.Current?.RequestedTheme == AppTheme.Dark;
        foreach (var shape in layout.Shapes)
        {
            var color = Ink(shape, dark);
            var rect = new RectF((float)shape.X, (float)shape.Y, (float)Math.Max(0, shape.Width), (float)Math.Max(0, shape.Height));
            switch (shape.Kind)
            {
                case ChartShapeKind.Rect when shape.Ink is ChartInk.Selection or ChartInk.Hover:
                    canvas.StrokeColor = color;
                    canvas.StrokeSize = 2;
                    canvas.DrawRoundedRectangle(rect, (float)shape.Radius);
                    break;
                case ChartShapeKind.Rect when shape.Hatched:
                    canvas.SaveState();
                    canvas.ClipRectangle(rect);
                    canvas.StrokeColor = color;
                    canvas.StrokeSize = 1.5f;
                    for (var x = rect.Left - rect.Height; x < rect.Right; x += 5)
                        canvas.DrawLine(x, rect.Bottom, x + rect.Height, rect.Top);
                    canvas.RestoreState();
                    canvas.StrokeColor = color;
                    canvas.StrokeSize = 1;
                    canvas.StrokeDashPattern = [3, 2];
                    canvas.DrawRectangle(rect);
                    canvas.StrokeDashPattern = null;
                    break;
                case ChartShapeKind.Rect when shape.Ink == ChartInk.Gradient:
                    var paint = new LinearGradientPaint { StartPoint = new(0, 0.5), EndPoint = new(1, 0.5) };
                    paint.GradientStops = Enumerable.Range(0, 5).Select(index => new PaintGradientStop(index / 4f,
                        Color.FromArgb((dark ? DarkGrade : LightGrade)[index]))).ToArray();
                    canvas.SetFillPaint(paint, rect);
                    canvas.FillRoundedRectangle(rect, (float)shape.Radius);
                    break;
                case ChartShapeKind.Rect:
                    canvas.FillColor = color;
                    canvas.FillRoundedRectangle(rect, (float)shape.Radius);
                    break;
                case ChartShapeKind.Line:
                    if (shape.Ink == ChartInk.Gradient)
                    {
                        DrawGradientLine(canvas, shape, dark);
                        break;
                    }
                    canvas.StrokeColor = color;
                    canvas.StrokeSize = shape.Bold ? 3 : 1;
                    canvas.StrokeDashPattern = shape.Dashed ? [4, 3] : null;
                    canvas.DrawLine((float)shape.X, (float)shape.Y, (float)(shape.X + shape.Width), (float)(shape.Y + shape.Height));
                    canvas.StrokeDashPattern = null;
                    break;
                case ChartShapeKind.Text:
                    canvas.FontColor = color;
                    canvas.FontSize = (float)shape.FontSize;
                    canvas.Font = shape.Bold ? Font.DefaultBold : Font.Default;
                    canvas.DrawString(shape.Text, rect, shape.Align switch
                    {
                        ChartAlign.Start => HorizontalAlignment.Left, ChartAlign.End => HorizontalAlignment.Right, _ => HorizontalAlignment.Center
                    }, VerticalAlignment.Center);
                    break;
            }
        }
    }

    private static void DrawGradientLine(ICanvas canvas, ChartShape shape, bool dark)
    {
        var length = Math.Sqrt(shape.Width * shape.Width + shape.Height * shape.Height);
        var half = (shape.Bold ? 3 : 1) / 2.0;
        var dx = (float)(-shape.Height / length * half);
        var dy = (float)(shape.Width / length * half);
        var x = (float)shape.X;
        var y = (float)shape.Y;
        var endX = (float)(shape.X + shape.Width);
        var endY = (float)(shape.Y + shape.Height);
        var path = new PathF();
        path.MoveTo(x + dx, y + dy);
        path.LineTo(endX + dx, endY + dy);
        path.LineTo(endX - dx, endY - dy);
        path.LineTo(x - dx, y - dy);
        path.Close();
        // ICanvas has no gradient stroke; fill the stroke outline with the grade-axis paint.
        var paint = new LinearGradientPaint { StartPoint = new(0, 0), EndPoint = new(0, 1) };
        paint.GradientStops = Enumerable.Range(0, 5).Select(index => new PaintGradientStop(index / 4f,
            Color.FromArgb((dark ? DarkGrade : LightGrade)[index]))).ToArray();
        canvas.SetFillPaint(paint, new RectF(0, (float)shape.GradientTop, 1, (float)shape.GradientHeight));
        canvas.FillPath(path);
    }

    internal static Color GradeColor(int grade, bool dark) =>
        Color.FromArgb((dark ? DarkGrade : LightGrade)[Math.Clamp(grade - 1, 0, 4)]);

    private static Color Ink(ChartShape shape, bool dark)
    {
        var index = Math.Clamp(shape.Grade - 1, 0, 4);
        var surface = dark ? ReaderTheme.DarkRelatedSurface : ReaderTheme.RelatedSurface;
        var secondary = dark ? ReaderTheme.DarkMessageHeaderSecondary : ReaderTheme.MessageHeaderSecondary;
        var text = dark ? ReaderTheme.DarkForeground : ReaderTheme.Foreground;
        var grade = GradeColor(shape.Grade, dark);
        return shape.Ink switch
        {
            ChartInk.Grade => grade,
            ChartInk.GradeValue => ValueColor(shape.GradeValue, dark),
            ChartInk.GradeMuted => new Color(grade.Red * 0.3f + surface.Red * 0.7f, grade.Green * 0.3f + surface.Green * 0.7f,
                grade.Blue * 0.3f + surface.Blue * 0.7f),
            ChartInk.OnGrade => dark ? Color.FromArgb("#1A1A1A") : Color.FromArgb(LightOnGrade[index]),
            ChartInk.GradeText => shape.Grade is >= 1 and <= 5 ? Color.FromArgb((dark ? DarkGradeText : LightGradeText)[index]) : secondary,
            ChartInk.Unknown => Color.FromArgb(dark ? "#9AA2AD" : "#7A8089"),
            ChartInk.Secondary or ChartInk.Target => secondary,
            ChartInk.Grid => (dark ? ReaderTheme.DarkRelatedStroke : ReaderTheme.RelatedStroke).WithAlpha(0.35f),
            ChartInk.Hover or ChartInk.Accent => dark ? ReaderTheme.DarkAccent : ReaderTheme.Accent,
            _ => text
        };
    }

    private static Color ValueColor(decimal value, bool dark)
    {
        var (grade, fraction) = GradeChart.ColorBlend(value);
        var colors = dark ? DarkGrade : LightGrade;
        var a = Color.FromArgb(colors[grade - 1]);
        var b = Color.FromArgb(colors[grade]);
        var blend = (float)fraction;
        return new Color(a.Red + (b.Red - a.Red) * blend, a.Green + (b.Green - a.Green) * blend,
            a.Blue + (b.Blue - a.Blue) * blend);
    }
}
