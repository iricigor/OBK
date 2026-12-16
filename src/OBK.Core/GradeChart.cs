using OBK.Core.Localization;
using System.Globalization;

namespace OBK.Core;

public sealed record GradeAverage(decimal Value, bool Calculated = false)
{
    public int Band => GradeScale.Band(Value);
    public string Text => GradeScale.Format(Value);
    public string DisplayText => Calculated ? Text + "*" : Text;
}

// Excluded items (a joker-erased mark) are drawn hatched gray and no longer count.
public sealed record GradeItem(Mark Mark, decimal? Grade, bool Estimated = false, bool Excluded = false)
{
    public int Band => Grade is { } value ? GradeScale.Band(value) : 0;
}

public sealed record PercentAverage(decimal Value, bool Calculated = false)
{
    public string Text => GradeScale.Format(Value) + " %";
    public string DisplayText => Calculated ? Text + "*" : Text;
    public string GaugeName => Localized.Format(SharedStrings.MarksPercentGaugeName, DisplayText) +
        (Calculated ? " " + SharedStrings.MarksCalculatedPercent : "");
}

public sealed record SubjectGrades(GradeAverage Average, IReadOnlyList<GradeItem> Items)
{
    public int MaxWeight => Math.Max(1, Items.Max(item => item.Mark.Weight ?? 0));
    public string GaugeName => Localized.Format(SharedStrings.MarksGaugeName, Average.DisplayText, Average.Band) +
        (Average.Calculated ? " " + SharedStrings.MarksCalculated : "");
    public string TimelineName => Localized.Format(SharedStrings.MarksTimelineName, Items.Count);
    public bool HasEstimates => Items.Any(item => item.Estimated);
    public string EstimationNotice => HasEstimates ? SharedStrings.MarksEstimatedNotice : "";
}

public sealed record OverallGrade(string OwnerLabel, GradeAverage? Average, bool ShowOwner, PercentAverage? Percent = null,
    bool SemesterEndEstimate = false)
{
    private string Value => Average?.DisplayText ?? Percent!.DisplayText;
    private string Mode => SemesterEndEstimate ? SharedStrings.MarksSemesterEndEstimate : SharedStrings.MarksCurrentAverage;
    public string Text => Average is not null
        ? ShowOwner
            ? Localized.Format(SharedStrings.MarksOverallModeOwner, OwnerLabel, Mode, Value)
            : Localized.Format(SharedStrings.MarksOverallMode, Mode, Value)
        : ShowOwner
        ? Localized.Format(SharedStrings.MarksOverallOwner, OwnerLabel, Value)
        : Localized.Format(SharedStrings.MarksOverall, Value);
}

// Points, other scales and unsupported textual marks have no inferred grade value.
public static class GradeScale
{
    public static readonly decimal[] Boundaries = [1.5m, 2.5m, 3.5m, 4.5m];

    public static decimal? Grade(Mark mark, GradeEstimation? estimation = null) =>
        mark.IsPoints ? null : NumericGrade(mark.MarkText, estimation);

    public static decimal? NumericGrade(string? markText, GradeEstimation? estimation = null)
    {
        var text = markText?.Trim() ?? "";
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var grade) && grade is >= 1 and <= 5)
            return grade;
        var policy = estimation ?? new();
        policy.Validate();
        return policy.Enabled && text.Length == 2 && text[0] is >= '1' and <= '4' && text[1] is '-' or '\u2212'
            ? text[0] - '0' + policy.Offset : null;
    }

    public static decimal? ParseAverage(string? text)
    {
        var value = text?.Trim().Replace(',', '.');
        return decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var average) &&
            average is >= 1 and <= 5 ? average : null;
    }

    // Half-down: an average exactly on a boundary (e.g. 2,50) stays in the better band.
    public static int Band(decimal value) => 1 + Boundaries.Count(boundary => value > boundary);

    public static string Format(decimal value) => value.ToString("0.00", LanguageSettings.Culture);

    public static SubjectGrades? For(SubjectMarks subject, GradeEstimation? estimation = null)
    {
        if (subject.PointsOnly) return null;
        var items = subject.Marks.OrderBy(mark => mark.Date).ThenBy(mark => mark.Edited)
            .ThenBy(mark => mark.Id, StringComparer.Ordinal)
            .Select(mark => new GradeItem(mark, Grade(mark, estimation),
                Grade(mark, estimation) is not null && Grade(mark, GradeEstimation.Disabled) is null)).ToArray();
        // An integer outside 1–5 suggests a different grading scale for this subject.
        var otherScale = subject.Marks.Any(mark => !mark.IsPoints && Grade(mark, estimation) is null &&
            int.TryParse(mark.MarkText.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _));
        if (otherScale || items.All(item => item.Grade is null)) return null;
        if (!HasSchoolAverage(subject.AverageText))
            return Calculate(subject, estimation) is { } calculated ? new(new(calculated, Calculated: true), items) : null;
        return ParseAverage(subject.AverageText) is { } average ? new(new(average), items) : null;
    }

    // Blank or placeholder text such as "-" means the school supplied no average.
    public static bool HasSchoolAverage(string? text) => text?.Any(char.IsAsciiDigit) == true;

    public static bool IsPointsSubject(SubjectMarks subject) =>
        subject.PointsOnly || subject.Marks.Count > 0 && subject.Marks.All(mark => mark.IsPoints);

    // Percentage subjects: the school's "91,50 %" value (even when points are mixed with other marks),
    // or Σ points / Σ max points when every assessment has known earned and maximum points.
    public static PercentAverage? Percent(SubjectMarks subject)
    {
        var schoolPercent = subject.AverageText?.Contains('%') == true;
        if (!schoolPercent && !IsPointsSubject(subject)) return null;
        if (HasSchoolAverage(subject.AverageText))
        {
            if (!schoolPercent) return null;
            var text = subject.AverageText!.Replace("%", "").Trim().Replace(',', '.');
            return decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var school) &&
                school is >= 0 and <= 100 ? new(school) : null;
        }
        if (subject.Marks.Count == 0) return null;
        decimal earned = 0, maximum = 0;
        foreach (var mark in subject.Marks)
        {
            if (Points(mark) is not ({ } got, { } max) || max <= 0 || got < 0 || got > max) return null;
            earned += got;
            maximum += max;
        }
        return new(Math.Round(earned / maximum * 100, 2, MidpointRounding.AwayFromZero), Calculated: true);
    }

    internal static (decimal? Earned, decimal? Max) Points(Mark mark)
    {
        static decimal? Number(string? text) => decimal.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var value) ? value : null;
        var parts = mark.PointsText?.Split('/') ?? [];
        var earned = parts.Length == 2 ? Number(parts[0]) : Number(mark.PointsText) ?? Number(mark.MarkText);
        var max = mark.MaxPoints > 0 ? mark.MaxPoints : parts.Length == 2 ? Number(parts[1]) : null;
        return (earned, max);
    }

    // A zero-weight assessment contributes nothing even if its text has no numeric interpretation.
    public static decimal? Calculate(SubjectMarks subject, GradeEstimation? estimation = null)
    {
        if (subject.PointsOnly) return null;
        var marks = subject.Marks.Where(mark => mark.Weight != 0).ToArray();
        if (marks.Length == 0 || marks.Any(mark => Grade(mark, estimation) is null || mark.Weight is null or < 0)) return null;
        var total = marks.Sum(mark => (decimal)mark.Weight!.Value);
        return Math.Round(marks.Sum(mark => Grade(mark, estimation)!.Value * mark.Weight!.Value) / total,
            2, MidpointRounding.AwayFromZero);
    }

    public static IReadOnlyList<OverallGrade> Overall(MarksCatalog catalog, bool roundSubjectAverages = false)
    {
        var accounts = catalog.Accounts.Where(account => account.Archive is not null).ToArray();
        return accounts.SelectMany(account =>
        {
            var subjects = account.Archive!.Data.Subjects;
            var label = account.Owner.ChildName ?? account.Owner.SchoolName ?? account.Owner.Username;
            var averages = subjects.Select(subject => For(subject, catalog.Estimation.Resolve(account.Owner)))
                .OfType<SubjectGrades>().Select(grades => grades.Average).ToArray();
            var percents = subjects.Select(Percent).OfType<PercentAverage>().Select(percent => percent.Value).ToArray();
            static decimal Mean(decimal[] values) => Math.Round(values.Average(), 2, MidpointRounding.AwayFromZero);
            var result = new List<OverallGrade>();
            if (averages.Length > 0) result.Add(new(label, new(Mean(averages.Select(average =>
                roundSubjectAverages ? Band(average.Value) : average.Value).ToArray()),
                averages.Any(average => average.Calculated)), accounts.Length > 1, SemesterEndEstimate: roundSubjectAverages));
            if (percents.Length > 0) result.Add(new(label, null, accounts.Length > 1, new(Mean(percents))));
            return result;
        }).ToArray();
    }
}

public enum ChartShapeKind { Rect, Line, Text }
public enum ChartInk { Grade, GradeMuted, OnGrade, GradeText, Unknown, Text, Secondary, Grid, Selection, Hover, Gradient, Accent, Target, GradeValue }
public enum ChartAlign { Start, Center, End }
public enum SubjectChartMode { Hidden, Bars, Graph, Simulate, Joker }

public sealed record ChartShape(ChartShapeKind Kind, double X, double Y, double Width, double Height, ChartInk Ink)
{
    public int Grade { get; init; }
    public string Text { get; init; } = "";
    public ChartAlign Align { get; init; } = ChartAlign.Center;
    public double FontSize { get; init; } = 12;
    public bool Bold { get; init; }
    public bool Hatched { get; init; }
    public bool Dashed { get; init; }
    public double Radius { get; init; }
    public decimal GradeValue { get; init; }
    public double GradientTop { get; init; }
    public double GradientHeight { get; init; }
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
    public const double GaugeHeight = 42;
    public const double CompactGaugeHeight = 16;
    public const double TimelineHeight = 102;
    public const double HistoryHeight = TimelineHeight;

    public static double Position(decimal value, double width) => (double)(value - 1) / 4 * width;

    public static (int Grade, double Fraction) ColorBlend(decimal value)
    {
        var grade = Math.Min((int)decimal.Floor(value), 4);
        return (grade, (double)(value - grade));
    }

    // Continuous scale: 100 % (best, grade-1 green) on the left to 0 % (grade-5 red) on the right.
    public static GradeChartLayout PercentGauge(PercentAverage average, double width, bool compact = false)
    {
        var shapes = new List<ChartShape>();
        if (width <= 0) return new(shapes, [], compact ? CompactGaugeHeight : GaugeHeight);
        double top = compact ? 3 : 4, height = compact ? 10 : 18;
        shapes.Add(new(ChartShapeKind.Rect, 0, top, width, height, ChartInk.Gradient) { Radius = 3 });
        var x = Math.Clamp((double)(100 - average.Value) / 100 * width, 1.5, width - 1.5);
        shapes.Add(new(ChartShapeKind.Line, x, top - 4, 0, height + 8, ChartInk.Text) { Bold = true });
        if (compact) return new(shapes, [], CompactGaugeHeight);
        foreach (var percent in new[] { 100, 50, 0 })
        {
            var align = percent == 100 ? ChartAlign.Start : percent == 0 ? ChartAlign.End : ChartAlign.Center;
            shapes.Add(Label((100 - percent) / 100.0 * width, top + height + 4,
                percent.ToString(LanguageSettings.Culture) + " %", align, ChartInk.Secondary, 11));
        }
        return new(shapes, [], GaugeHeight);
    }

    public static GradeChartLayout Gauge(GradeAverage average, double width, bool compact = false)
    {
        var shapes = new List<ChartShape>();
        if (width <= 0) return new(shapes, [], compact ? CompactGaugeHeight : GaugeHeight);
        var top = compact ? 3 : 4;
        var height = compact ? 10 : 18;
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
                    { Grade = grade, Text = grade.ToString(CultureInfo.InvariantCulture), Bold = true, FontSize = 11 });
        }
        var x = Math.Clamp(Position(average.Value, width), 1.5, width - 1.5);
        shapes.Add(new(ChartShapeKind.Line, x, top - 4, 0, height + 8, ChartInk.Text) { Bold = true });
        if (compact) return new(shapes, [], CompactGaugeHeight);
        foreach (var edge in edges)
        {
            var align = edge == 1 ? ChartAlign.Start : edge == 5 ? ChartAlign.End : ChartAlign.Center;
            shapes.Add(Label(Position(edge, width), top + height + 4, GradeScale.Format(edge), align, ChartInk.Secondary, 11));
        }
        return new(shapes, [], GaugeHeight);
    }

    public static GradeChartLayout Timeline(SubjectGrades grades, double width, string? selectedId = null, string? hoveredId = null)
    {
        var shapes = new List<ChartShape>();
        var items = grades.Items;
        const double labelTop = 14, plot = 56, below = 17, height = TimelineHeight;
        if (width <= 0 || items.Count == 0) return new(shapes, [], height);
        var gap = items.Count > 20 ? 2.0 : 6.0;
        var barWidth = Math.Clamp((width - gap * (items.Count - 1)) / items.Count, 3, 24);
        var first = items[0].Mark.Date;
        var monthStart = new DateTime(first.Year, first.Month, 1);
        var centers = Place(items.Select(item => item.Mark.Date).ToArray(), width, barWidth, gap, monthStart);
        var labels = barWidth >= 14;
        var baseline = labelTop + plot;
        shapes.Add(new(ChartShapeKind.Line, 0, baseline, width, 0, ChartInk.Grid));
        var bars = new List<ChartBar>();
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var mark = item.Mark;
            var left = centers[index] - barWidth / 2;
            var barHeight = mark.Weight switch { null => 14, 0 => 2, { } weight => Math.Max(2, weight * plot / grades.MaxWeight) };
            var known = item.Grade is not null && mark.Weight is not null && mark.Id != MarkSimulation.BarId && !item.Excluded;
            shapes.Add(new(ChartShapeKind.Rect, left, baseline - barHeight, barWidth, barHeight,
                known ? ChartInk.Grade : ChartInk.Unknown) { Grade = item.Band, Hatched = !known, Radius = 2 });
            if (mark.Id == hoveredId && mark.Id != selectedId)
                shapes.Add(new(ChartShapeKind.Rect, left - 3, baseline - barHeight - 3, barWidth + 6, barHeight + 3, ChartInk.Hover)
                    { Radius = 3 });
            if (mark.Id == selectedId)
                shapes.Add(new(ChartShapeKind.Rect, left - 3, baseline - barHeight - 3, barWidth + 6, barHeight + 3, ChartInk.Selection)
                    { Radius = 3 });
            bars.Add(new(mark.Id, left, barWidth));
            if (!labels) continue;
            var weightText = mark.IsPoints || mark.Weight is null ? "?" : "×" + mark.Weight.Value.ToString(LanguageSettings.Culture);
            // Weight sits inside the bar near its top when it fits, otherwise just above it.
            shapes.Add(barHeight >= 15
                ? Label(centers[index], baseline - barHeight + 1, weightText, ChartAlign.Center,
                    known ? ChartInk.OnGrade : ChartInk.Secondary, 10) with { Grade = item.Band, Bold = true }
                : Label(centers[index], baseline - barHeight - 14, weightText, ChartAlign.Center, ChartInk.Secondary, 10));
            var text = mark.IsPoints && !string.IsNullOrWhiteSpace(mark.PointsText) ? mark.DisplayText : mark.DisplayText.Trim();
            shapes.Add(Label(centers[index], baseline + 2, text + (item.Estimated ? "*" : ""), ChartAlign.Center,
                item.Grade is null || item.Excluded ? ChartInk.Secondary : ChartInk.GradeText, 11.5) with { Grade = item.Band, Bold = true });
        }
        AddTimelineAxis(shapes, items.Select(item => item.Mark.Date).ToArray(), centers, width, baseline, below);
        return new(shapes, bars, height);
    }

    public static GradeChartLayout PercentTimeline(SubjectPercentages percentages, double width,
        string? selectedId = null, string? hoveredId = null)
    {
        var shapes = new List<ChartShape>();
        var bars = new List<ChartBar>();
        const double left = 44, top = 14, plot = 56, baseline = top + plot;
        var items = percentages.Items;
        if (width <= left + 3 || items.Count == 0) return new(shapes, bars, TimelineHeight);
        var plotWidth = width - left;
        var gap = items.Count > 20 ? 2.0 : 6.0;
        var barWidth = Math.Clamp((plotWidth - gap * (items.Count - 1)) / items.Count, 3, 24);
        var dates = items.Select(item => item.Mark.Date).ToArray();
        var firstDate = new DateTime(dates[0].Year, dates[0].Month, 1);
        var centers = Place(dates, plotWidth, barWidth, gap, firstDate).Select(x => x + left).ToArray();
        foreach (var percent in new[] { 0, 50, 100 })
        {
            var y = baseline - percent / 100.0 * plot;
            shapes.Add(new(ChartShapeKind.Line, left, y, plotWidth, 0, ChartInk.Grid));
            shapes.Add(new(ChartShapeKind.Text, 0, y - 8, left - 6, 16, ChartInk.Secondary)
                { Text = percent.ToString(LanguageSettings.Culture) + "%", Align = ChartAlign.End, FontSize = 10 });
        }
        var labels = centers.Zip(centers.Skip(1), (a, b) => b - a).All(distance => distance >= 56);
        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            var x = centers[index] - barWidth / 2;
            var height = item.Percent is { } percent ? Math.Max(2, (double)percent / 100 * plot) : 14;
            shapes.Add(new(ChartShapeKind.Rect, x, baseline - height, barWidth, height,
                item.Percent is null ? ChartInk.Unknown : ChartInk.GradeValue)
                { GradeValue = item.Percent is { } value ? PercentColorValue(value) : 1, Hatched = item.Percent is null, Radius = 2 });
            if (item.Mark.Id == hoveredId && item.Mark.Id != selectedId)
                shapes.Add(new(ChartShapeKind.Rect, x - 3, baseline - height - 3, barWidth + 6, height + 3, ChartInk.Hover) { Radius = 3 });
            if (item.Mark.Id == selectedId)
                shapes.Add(new(ChartShapeKind.Rect, x - 3, baseline - height - 3, barWidth + 6, height + 3, ChartInk.Selection) { Radius = 3 });
            bars.Add(new(item.Mark.Id, x, barWidth));
            if (labels)
                shapes.Add(Label(centers[index], baseline - height - 14,
                    item.Percent is { } labelPercent ? labelPercent.ToString("0.##", LanguageSettings.Culture) + "%" : item.Mark.DisplayText,
                    ChartAlign.Center, ChartInk.Text, 10));
        }
        AddTimelineAxis(shapes, dates, centers, width, baseline, 17, left);
        return new(shapes, bars, TimelineHeight);
    }

    // Reuse the continuous palette, not the numeric grade calculation.
    private static decimal PercentColorValue(decimal percent) => 1 + (100 - percent) / 25;

    private static void AddTimelineAxis(List<ChartShape> shapes, DateTimeOffset[] dates, double[] centers,
        double width, double baseline, double below, double left = 0)
    {
        var monthStart = new DateTime(dates[0].Year, dates[0].Month, 1);
        var last = dates[^1];
        var axisTop = baseline + below;
        var start = Label(left, axisTop, monthStart.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture), ChartAlign.Start, ChartInk.Secondary);
        var end = Label(width, axisTop, last.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture), ChartAlign.End, ChartInk.Secondary);
        shapes.Add(start);
        if (last.Date != monthStart) shapes.Add(end);
        for (var month = monthStart; month <= last.Date; month = month.AddMonths(1))
        {
            var x = month == monthStart ? left : Interpolate(centers, dates.Select(date => date.Date).ToArray(), month);
            shapes.Add(new(ChartShapeKind.Line, x, 0, 0, baseline, ChartInk.Grid));
            if (x > 70 && x < width - 70)
                shapes.Add(Label(x, axisTop, month.ToString("MMMM", LanguageSettings.Culture), ChartAlign.Center, ChartInk.Secondary) with { Bold = true });
            if (month.Year == last.Year && month.Month == last.Month) break;
        }
    }

    public static GradeChartLayout History(GradeHistory history, double width)
    {
        var shapes = new List<ChartShape>();
        // The right margin stays clear for the host's information button.
        const double left = 52, right = 52, top = 14, plot = 70;
        if (!history.Available || history.Points.Count == 0 || width <= left + right)
            return new(shapes, [], HistoryHeight);
        var points = history.Points;
        var plotWidth = width - left - right;
        var firstDate = new DateTime(points[0].Date.Year, points[0].Date.Month, 1);
        var lastDate = points[^1].Date;
        var span = (lastDate - firstDate).TotalDays;
        double X(GradeHistoryPoint point) => left + (span == 0 ? 0 :
            (point.Date - firstDate).TotalDays / span * plotWidth);
        var maximum = history.Maximum;
        double Y(decimal average) => history.IsPercent ? top + (double)((100 - average) / 100) * plot :
            top + (double)((average - 1) / (maximum - 1)) * plot;
        var ticks = new List<decimal>();
        for (decimal grade = history.IsPercent ? 0 : 1, step = history.IsPercent ? 50 : maximum <= 3 ? 0.5m : 1;
            grade <= maximum; grade += step)
            ticks.Add(grade);
        if (ticks[^1] != maximum) ticks.Add(maximum);
        foreach (var grade in ticks)
        {
            var y = Y(grade);
            shapes.Add(new(ChartShapeKind.Line, left, y, plotWidth, 0, ChartInk.Grid));
            if (grade != maximum && maximum - grade < 0.25m) continue;
            shapes.Add(new(ChartShapeKind.Text, 0, y - 8, left - 8, 16, ChartInk.Secondary)
                { Text = history.IsPercent ? grade.ToString(LanguageSettings.Culture) + " %" : GradeScale.Format(grade),
                    Align = ChartAlign.End, FontSize = 11 });
        }
        var month = firstDate;
        while (month <= lastDate)
        {
            if (month >= firstDate)
            {
                var x = left + (span == 0 ? 0 : (month - firstDate).TotalDays / span * plotWidth);
                shapes.Add(new(ChartShapeKind.Line, x, top, 0, plot, ChartInk.Grid));
            }
            if (month.Year == lastDate.Year && month.Month == lastDate.Month) break;
            month = month.AddMonths(1);
        }
        if (!history.IsPercent && history.Target is { } target)
            shapes.Add(new(ChartShapeKind.Line, left, Y(target), plotWidth, 0, ChartInk.Target) { Dashed = true });
        for (var index = 0; index < points.Count; index++)
        {
            var point = points[index];
            var x = X(point);
            var y = Y(point.Average);
            if (index > 0)
            {
                var previous = points[index - 1];
                shapes.Add(new(ChartShapeKind.Line, X(previous), Y(previous.Average),
                    x - X(previous), y - Y(previous.Average), ChartInk.Gradient)
                    { Bold = true, GradientTop = history.IsPercent ? top : Y(1),
                        GradientHeight = history.IsPercent ? plot : Y(5) - Y(1) });
            }
            shapes.Add(new(ChartShapeKind.Rect, x - 3, y - 3, 6, 6, ChartInk.GradeValue)
                { Radius = 3, GradeValue = history.IsPercent ? PercentColorValue(point.Average) : point.Average });
        }
        var last = points[^1];
        var lastY = Y(last.Average);
        shapes.Add(new(ChartShapeKind.Text, Math.Max(0, X(last) - 68), lastY >= 20 ? lastY - 20 : lastY + 4, 64, 16, ChartInk.Text)
            { Text = history.Format(last.Average), Bold = true, FontSize = 11, Align = ChartAlign.End });
        var dateTop = top + plot + 2;
        var dateWidth = Math.Min(100, plotWidth / 2);
        shapes.Add(new(ChartShapeKind.Text, left, dateTop, dateWidth, 16, ChartInk.Secondary)
        {
            Text = firstDate.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture),
            Align = ChartAlign.Start, FontSize = 11
        });
        if (lastDate != firstDate)
            shapes.Add(new(ChartShapeKind.Text, width - right - dateWidth, dateTop, dateWidth, 16, ChartInk.Secondary)
            {
                Text = last.Date.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture),
                Align = ChartAlign.End, FontSize = 11
            });
        return new(shapes, [], HistoryHeight);
    }

    // Keeps each bar at its date where possible, nudging neighbours apart so bars never overlap.
    public static double[] Place(IReadOnlyList<DateTimeOffset> dates, double width, double barWidth, double gap, DateTime? start = null)
    {
        var count = dates.Count;
        var result = new double[count];
        if (count == 0) return result;
        var min = barWidth / 2;
        var max = width - barWidth / 2;
        var first = start ?? dates[0].Date;
        var span = (dates[^1].Date - first).TotalDays;
        var step = barWidth + gap;
        for (var index = 0; index < count; index++)
        {
            var ideal = span <= 0 ? min + (max - min) * (count == 1 ? 0.5 : (double)index / (count - 1))
                : min + (dates[index].Date - first).TotalDays / span * (max - min);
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
