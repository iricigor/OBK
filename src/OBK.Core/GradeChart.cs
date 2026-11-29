using OBK.Core.Localization;
using System.Globalization;

namespace OBK.Core;

public sealed record GradeAverage(decimal Value)
{
    public int Band => GradeScale.Band(Value);
    public string Text => GradeScale.Format(Value);
}

public sealed record GradeItem(Mark Mark, int? Grade);

public sealed record SubjectGrades(GradeAverage Average, IReadOnlyList<GradeItem> Items)
{
    public int MaxWeight => Math.Max(1, Items.Max(item => item.Mark.Weight ?? 0));
    public string GaugeName => Localized.Format(SharedStrings.MarksGaugeName, Average.Text, Average.Band);
    public string TimelineName => Localized.Format(SharedStrings.MarksTimelineName, Items.Count);
}

public sealed record OverallGrade(string OwnerLabel, GradeAverage Average, bool ShowOwner)
{
    public string Text => ShowOwner
        ? Localized.Format(SharedStrings.MarksOverallOwner, OwnerLabel, Average.Text)
        : Localized.Format(SharedStrings.MarksOverall, Average.Text);
}

// Only a confirmed 1 (best) to 5 (worst) integer scale is visualised. Modified grades such as "1-",
// points and textual marks stay text-only: no value, colour or height is inferred for them.
public static class GradeScale
{
    public static readonly decimal[] Boundaries = [1.5m, 2.5m, 3.5m, 4.5m];

    public static int? Grade(Mark mark) => !mark.IsPoints && int.TryParse(mark.MarkText.Trim(), NumberStyles.None,
        CultureInfo.InvariantCulture, out var grade) && grade is >= 1 and <= 5 ? grade : null;

    public static decimal? ParseAverage(string? text)
    {
        var value = text?.Trim().Replace(',', '.');
        return decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var average) &&
            average is >= 1 and <= 5 ? average : null;
    }

    // Half-down: an average exactly on a boundary (e.g. 2,50) stays in the better band.
    public static int Band(decimal value) => 1 + Boundaries.Count(boundary => value > boundary);

    public static string Format(decimal value) => value.ToString("0.00", LanguageSettings.Culture);

    public static SubjectGrades? For(SubjectMarks subject)
    {
        if (subject.PointsOnly || ParseAverage(subject.AverageText) is not { } average) return null;
        var items = subject.Marks.OrderBy(mark => mark.Date).ThenBy(mark => mark.Edited)
            .ThenBy(mark => mark.Id, StringComparer.Ordinal)
            .Select(mark => new GradeItem(mark, Grade(mark))).ToArray();
        // An integer outside 1–5 suggests a different grading scale for this subject.
        var otherScale = subject.Marks.Any(mark => !mark.IsPoints && Grade(mark) is null &&
            int.TryParse(mark.MarkText.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _));
        return otherScale || items.All(item => item.Grade is null) ? null : new(new(average), items);
    }

    public static IReadOnlyList<OverallGrade> Overall(MarksCatalog catalog)
    {
        var accounts = catalog.Accounts.Where(account => account.Archive is not null).ToArray();
        return accounts.Select(account =>
        {
            var averages = account.Archive!.Data.Subjects.Select(For).OfType<SubjectGrades>()
                .Select(grades => grades.Average.Value).ToArray();
            if (averages.Length == 0) return null;
            var label = account.Owner.ChildName ?? account.Owner.SchoolName ?? account.Owner.Username;
            return new OverallGrade(label, new(Math.Round(averages.Average(), 2, MidpointRounding.AwayFromZero)), accounts.Length > 1);
        }).OfType<OverallGrade>().ToArray();
    }
}

public enum ChartShapeKind { Rect, Line, Text }
public enum ChartInk { Grade, GradeMuted, OnGrade, GradeText, Unknown, Text, Secondary, Grid, Bubble, BubbleText, Selection }
public enum ChartAlign { Start, Center, End }

public sealed record ChartShape(ChartShapeKind Kind, double X, double Y, double Width, double Height, ChartInk Ink)
{
    public int Grade { get; init; }
    public string Text { get; init; } = "";
    public ChartAlign Align { get; init; } = ChartAlign.Center;
    public double FontSize { get; init; } = 12;
    public bool Bold { get; init; }
    public bool Hatched { get; init; }
    public double Radius { get; init; }
}

public sealed record ChartBar(string MarkId, double X, double Width);

public sealed record GradeChartLayout(IReadOnlyList<ChartShape> Shapes, IReadOnlyList<ChartBar> Bars, double Height)
{
    public string? Hit(double x) => Bars.Where(bar => x >= bar.X - 3 && x <= bar.X + bar.Width + 3)
        .OrderBy(bar => Math.Abs(bar.X + bar.Width / 2 - x)).FirstOrDefault()?.MarkId;
}

public static class GradeChart
{
    private const double Gap = 3;
    public const double GaugeHeight = 72;
    public const double CompactGaugeHeight = 16;

    public static double Position(decimal value, double width) => (double)(value - 1) / 4 * width;

    public static GradeChartLayout Gauge(GradeAverage average, double width, bool compact = false)
    {
        var shapes = new List<ChartShape>();
        if (width <= 0) return new(shapes, [], compact ? CompactGaugeHeight : GaugeHeight);
        var top = compact ? 3 : 26;
        var height = compact ? 10 : 22;
        var edges = new[] { 1m }.Concat(GradeScale.Boundaries).Append(5m).ToArray();
        for (var grade = 1; grade <= 5; grade++)
        {
            var left = Position(edges[grade - 1], width) + (grade == 1 ? 0 : Gap / 2);
            var right = Position(edges[grade], width) - (grade == 5 ? 0 : Gap / 2);
            var active = grade == average.Band;
            shapes.Add(new(ChartShapeKind.Rect, left, top, right - left, height, active ? ChartInk.Grade : ChartInk.GradeMuted)
                { Grade = grade, Radius = 3 });
            if (!compact)
                shapes.Add(new(ChartShapeKind.Text, left, top, right - left, height, active ? ChartInk.OnGrade : ChartInk.GradeText)
                    { Grade = grade, Text = grade.ToString(CultureInfo.InvariantCulture), Bold = true });
        }
        var x = Math.Clamp(Position(average.Value, width), 1.5, width - 1.5);
        shapes.Add(new(ChartShapeKind.Line, x, top - 5, 0, height + 10, ChartInk.Text) { Bold = true });
        if (compact) return new(shapes, [], CompactGaugeHeight);
        var bubbleWidth = average.Text.Length * 7 + 14;
        var bubbleX = Math.Clamp(x - bubbleWidth / 2, 0, width - bubbleWidth);
        shapes.Add(new(ChartShapeKind.Rect, bubbleX, 0, bubbleWidth, 18, ChartInk.Bubble) { Radius = 4 });
        shapes.Add(new(ChartShapeKind.Text, bubbleX, 0, bubbleWidth, 18, ChartInk.BubbleText)
            { Text = average.Text, FontSize = 11, Bold = true });
        foreach (var edge in edges)
        {
            var align = edge == 1 ? ChartAlign.Start : edge == 5 ? ChartAlign.End : ChartAlign.Center;
            shapes.Add(Label(Position(edge, width), top + height + 6, GradeScale.Format(edge), align, ChartInk.Secondary));
        }
        return new(shapes, [], GaugeHeight);
    }

    public static GradeChartLayout Timeline(SubjectGrades grades, double width, string? selectedId = null)
    {
        var shapes = new List<ChartShape>();
        var items = grades.Items;
        const double labelTop = 22, plot = 72, below = 20, axis = 18;
        var height = labelTop + plot + below + axis;
        if (width <= 0 || items.Count == 0) return new(shapes, [], height);
        var gap = items.Count > 20 ? 2.0 : 6.0;
        var barWidth = Math.Clamp((width - gap * (items.Count - 1)) / items.Count, 3, 22);
        var centers = Place(items.Select(item => item.Mark.Date).ToArray(), width, barWidth, gap);
        var labels = barWidth >= 14;
        var baseline = labelTop + plot;
        shapes.Add(new(ChartShapeKind.Line, 0, baseline, width, 0, ChartInk.Grid));
        var first = items[0].Mark.Date;
        var last = items[^1].Mark.Date;
        var bars = new List<ChartBar>();
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var mark = item.Mark;
            var left = centers[index] - barWidth / 2;
            var barHeight = mark.Weight switch { null => 14, 0 => 2, { } weight => Math.Max(2, weight * plot / grades.MaxWeight) };
            var known = item.Grade is not null && mark.Weight is not null;
            shapes.Add(new(ChartShapeKind.Rect, left, baseline - barHeight, barWidth, barHeight,
                known ? ChartInk.Grade : ChartInk.Unknown) { Grade = item.Grade ?? 0, Hatched = !known, Radius = 2 });
            if (mark.Id == selectedId)
                shapes.Add(new(ChartShapeKind.Rect, left - 3, baseline - barHeight - 3, barWidth + 6, barHeight + 3, ChartInk.Selection)
                    { Hatched = false, Radius = 3, Bold = true });
            bars.Add(new(mark.Id, left, barWidth));
            if (!labels) continue;
            var weightText = mark.IsPoints || mark.Weight is null ? "?" : "×" + mark.Weight.Value.ToString(LanguageSettings.Culture);
            shapes.Add(Label(centers[index], baseline - barHeight - 21, weightText, ChartAlign.Center, ChartInk.Secondary, 11));
            var text = mark.IsPoints && !string.IsNullOrWhiteSpace(mark.PointsText) ? mark.PointsText : mark.MarkText.Trim();
            shapes.Add(Label(centers[index], baseline + 3, text, ChartAlign.Center,
                item.Grade is null ? ChartInk.Secondary : ChartInk.GradeText, 12) with { Grade = item.Grade ?? 0, Bold = true });
        }
        var axisTop = baseline + below;
        var start = Label(0, axisTop, first.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture), ChartAlign.Start, ChartInk.Secondary);
        var end = Label(width, axisTop, last.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture), ChartAlign.End, ChartInk.Secondary);
        shapes.Add(start);
        if (last.Date != first.Date) shapes.Add(end);
        for (var month = new DateTime(first.Year, first.Month, 1).AddMonths(1); month <= last.Date; month = month.AddMonths(1))
        {
            var x = Interpolate(centers, items.Select(item => item.Mark.Date.Date).ToArray(), month);
            shapes.Add(new(ChartShapeKind.Line, x, 0, 0, baseline, ChartInk.Grid));
            if (x > 70 && x < width - 70)
                shapes.Add(Label(x, axisTop, month.ToString("MMMM", LanguageSettings.Culture), ChartAlign.Center, ChartInk.Secondary) with { Bold = true });
        }
        return new(shapes, bars, height);
    }

    // Keeps each bar at its date where possible, nudging neighbours apart so bars never overlap.
    public static double[] Place(IReadOnlyList<DateTimeOffset> dates, double width, double barWidth, double gap)
    {
        var count = dates.Count;
        var result = new double[count];
        if (count == 0) return result;
        var min = barWidth / 2;
        var max = width - barWidth / 2;
        var span = (dates[^1] - dates[0]).TotalDays;
        var step = barWidth + gap;
        for (var index = 0; index < count; index++)
        {
            var ideal = span <= 0 ? min + (max - min) * (count == 1 ? 0.5 : (double)index / (count - 1))
                : min + (dates[index] - dates[0]).TotalDays / span * (max - min);
            result[index] = index == 0 ? Math.Max(min, ideal) : Math.Max(ideal, result[index - 1] + step);
        }
        for (var index = count - 1; index >= 0; index--)
            result[index] = index == count - 1 ? Math.Min(result[index], max) : Math.Min(result[index], result[index + 1] - step);
        if (result[0] < min)
            for (var index = 0; index < count; index++) result[index] = min + index * (max - min) / Math.Max(1, count - 1);
        return result;
    }

    private static double Interpolate(double[] centers, DateTime[] dates, DateTime month)
    {
        var after = Array.FindIndex(dates, date => date >= month);
        if (after <= 0) return centers[Math.Max(0, after)];
        var before = after - 1;
        var fraction = (month - dates[before]).TotalDays / Math.Max(1, (dates[after] - dates[before]).TotalDays);
        return centers[before] + (centers[after] - centers[before]) * fraction;
    }

    private static ChartShape Label(double x, double y, string text, ChartAlign align, ChartInk ink, double size = 12)
    {
        const double box = 120;
        var left = align switch { ChartAlign.Start => x, ChartAlign.End => x - box, _ => x - box / 2 };
        return new(ChartShapeKind.Text, left, y, box, size + 4, ink) { Text = text, Align = align, FontSize = size };
    }
}
