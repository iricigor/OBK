using OBK.Core.Localization;

namespace OBK.Core;

public sealed record GradeHistoryPoint(DateTime Date, decimal Average);

public enum GradeHistoryUnavailable { None, NoGrades, Mismatch, MixedScale, MissingPoints }

public sealed record GradeHistory(IReadOnlyList<GradeHistoryPoint> Points, GradeHistoryUnavailable Unavailable)
{
    public bool Available => Unavailable == GradeHistoryUnavailable.None;
    public bool IsPercent { get; init; }
    public int OmittedCount { get; init; }
    public decimal? Target { get; init; }
    public bool HasEstimates { get; init; }
    public bool EstimatedTarget { get; init; }
    public string ScopeExplanation { get; init; } = "";
    public bool Unchecked { get; init; }
    public decimal Maximum => IsPercent ? 100 : decimal.Ceiling(Math.Clamp(Math.Max(Points.Count == 0 ? 2 : Points.Max(point => point.Average) * 1.20m,
        Target ?? 1), 2, 5) * 10) / 10;
    public string Brief => !Available ? SharedStrings.MarksHistoryUnavailableBrief : OmittedCount > 0
        ? Localized.Format(SharedStrings.MarksHistoryPartialBrief, OmittedCount) : "";
    private string Status => Unavailable switch
    {
        GradeHistoryUnavailable.NoGrades => SharedStrings.MarksHistoryNoGrades,
        GradeHistoryUnavailable.Mismatch => SharedStrings.MarksHistoryMismatch,
        GradeHistoryUnavailable.MixedScale => SharedStrings.MarksPercentMixedScale,
        GradeHistoryUnavailable.MissingPoints => SharedStrings.MarksPercentMissingPoints,
        _ => IsPercent
            ? (Unchecked ? SharedStrings.MarksPercentHistoryUnchecked + " " : "") + SharedStrings.MarksPercentHistoryReconstructed
            : (Unchecked ? SharedStrings.MarksHistoryUnchecked + " " : "") + SharedStrings.MarksHistoryReconstructed
    };
    public string Explanation => (ScopeExplanation.Length > 0 ? ScopeExplanation + Environment.NewLine : "") +
        (Available && OmittedCount > 0 ? Localized.Format(SharedStrings.MarksHistoryOmitted, OmittedCount) + " " : "") +
        Status + (HasEstimates ? " " + SharedStrings.MarksEstimatedNotice : "") + (Available && !IsPercent && ScopeExplanation.Length == 0 ? " " + (Target is { } target
            ? Localized.Format(SharedStrings.MarksHistoryTarget, GradeScale.Format(target) + (EstimatedTarget ? "*" : ""))
            : SharedStrings.MarksHistoryTargetUnavailable) : "");
    public string AccessibleName => Available
        ? Explanation + " " + string.Join("; ", Points.Select(point =>
            point.Date.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture) + ": " + Format(point.Average)))
        : Explanation;

    public string Format(decimal value) => GradeScale.Format(value) + (IsPercent ? " %" : "");

    public static GradeHistory For(SubjectMarks subject, GradeEstimation? estimation = null)
    {
        if (SubjectPercentages.IsSubject(subject)) return SubjectPercentages.History(subject);
        var omitted = subject.Marks.Count(mark => mark.Weight != 0 &&
            (subject.PointsOnly || mark.Weight is null or < 0 || GradeScale.Grade(mark, estimation) is null));
        GradeHistory Missing(GradeHistoryUnavailable reason) => new([], reason)
        {
            OmittedCount = omitted,
            HasEstimates = subject.Marks.Any(mark => mark.Weight > 0 && GradeScale.Grade(mark, estimation) is not null &&
                GradeScale.Grade(mark, GradeEstimation.Disabled) is null)
        };
        var contributing = subject.Marks.Where(mark => !subject.PointsOnly && mark.Weight > 0 &&
            GradeScale.Grade(mark, estimation) is not null).ToArray();
        if (contributing.Length == 0) return Missing(GradeHistoryUnavailable.NoGrades);

        decimal weighted = 0, weight = 0;
        var points = new List<GradeHistoryPoint>();
        // Use the assessment's own calendar date, not UTC, edit date or download time.
        foreach (var day in contributing.GroupBy(mark => mark.Date.Date).OrderBy(group => group.Key))
        {
            foreach (var mark in day)
            {
                weighted += GradeScale.Grade(mark, estimation)!.Value * mark.Weight!.Value;
                weight += mark.Weight.Value;
            }
            points.Add(new(day.Key, weighted / weight));
        }

        var schoolTarget = GradeScale.ParseAverage(subject.TemporaryMark);
        var target = schoolTarget ?? GradeScale.NumericGrade(subject.TemporaryMark, estimation);
        var history = new GradeHistory(points, GradeHistoryUnavailable.None)
        {
            OmittedCount = omitted, Target = target, EstimatedTarget = schoolTarget is null && target is not null,
            HasEstimates = schoolTarget is null && target is not null ||
                contributing.Any(mark => GradeScale.Grade(mark, GradeEstimation.Disabled) is null)
        };
        // An incomplete subset cannot be validated against the school's average of all assessments.
        if (omitted > 0) return history;
        // Without a school average the calculation is still shown, but labeled as unchecked.
        if (GradeScale.ParseAverage(subject.AverageText) is not { } schoolAverage)
            return history with { Unchecked = true };
        return MatchesSchoolAverage(points[^1].Average, schoolAverage, subject.AverageText!)
            ? history
            : Missing(GradeHistoryUnavailable.Mismatch);
    }

    internal static bool MatchesSchoolAverage(decimal calculated, decimal schoolAverage, string averageText)
    {
        var text = averageText.Trim().Replace(',', '.');
        var separator = text.IndexOf('.');
        var decimals = separator < 0 ? 0 : text.Length - separator - 1;
        var tolerance = 0.5m;
        for (var index = 0; index < decimals; index++) tolerance /= 10;
        return Math.Abs(calculated - schoolAverage) <= tolerance;
    }
}
