using OBK.Core.Localization;

namespace OBK.Core;

public sealed record GradeHistoryPoint(DateTime Date, decimal Average);

public enum GradeHistoryUnavailable { None, NoGrades, UnknownInputs, NoSchoolAverage, Mismatch }

public sealed record GradeHistory(IReadOnlyList<GradeHistoryPoint> Points, GradeHistoryUnavailable Unavailable)
{
    public bool Available => Unavailable == GradeHistoryUnavailable.None;
    public string Explanation => Unavailable switch
    {
        GradeHistoryUnavailable.NoGrades => SharedStrings.MarksHistoryNoGrades,
        GradeHistoryUnavailable.UnknownInputs => SharedStrings.MarksHistoryUnknownInputs,
        GradeHistoryUnavailable.NoSchoolAverage => SharedStrings.MarksHistoryNoSchoolAverage,
        GradeHistoryUnavailable.Mismatch => SharedStrings.MarksHistoryMismatch,
        _ => SharedStrings.MarksHistoryReconstructed
    };
    public string AccessibleName => Available
        ? SharedStrings.MarksHistoryReconstructed + " " + string.Join("; ", Points.Select(point =>
            point.Date.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture) + ": " + GradeScale.Format(point.Average)))
        : Explanation;

    public static GradeHistory For(SubjectMarks subject)
    {
        static GradeHistory Missing(GradeHistoryUnavailable reason) => new([], reason);
        if (subject.PointsOnly || subject.Marks.Count == 0)
            return Missing(GradeHistoryUnavailable.NoGrades);
        if (subject.Marks.Any(mark => mark.Weight is null or < 0 ||
                mark.Weight > 0 && GradeScale.Grade(mark) is null))
            return Missing(GradeHistoryUnavailable.UnknownInputs);
        var contributing = subject.Marks.Where(mark => mark.Weight > 0).ToArray();
        if (contributing.Length == 0) return Missing(GradeHistoryUnavailable.NoGrades);
        if (GradeScale.ParseAverage(subject.AverageText) is not { } schoolAverage)
            return Missing(GradeHistoryUnavailable.NoSchoolAverage);

        decimal weighted = 0, weight = 0;
        var points = new List<GradeHistoryPoint>();
        // Use the assessment's own calendar date, not UTC, edit date or download time.
        foreach (var day in contributing.GroupBy(mark => mark.Date.Date).OrderBy(group => group.Key))
        {
            foreach (var mark in day)
            {
                weighted += (decimal)GradeScale.Grade(mark)!.Value * mark.Weight!.Value;
                weight += mark.Weight.Value;
            }
            points.Add(new(day.Key, weighted / weight));
        }

        var text = subject.AverageText!.Trim().Replace(',', '.');
        var separator = text.IndexOf('.');
        var decimals = separator < 0 ? 0 : text.Length - separator - 1;
        var tolerance = 0.5m;
        for (var index = 0; index < decimals; index++) tolerance /= 10;
        return Math.Abs(points[^1].Average - schoolAverage) <= tolerance
            ? new(points, GradeHistoryUnavailable.None)
            : Missing(GradeHistoryUnavailable.Mismatch);
    }
}
