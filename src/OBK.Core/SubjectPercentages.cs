using System.Globalization;
using OBK.Core.Localization;

namespace OBK.Core;

public sealed record PercentageAssessment(Mark Mark, decimal? Percent, decimal? Earned, decimal? Maximum);

public sealed record SubjectPercentages(IReadOnlyList<PercentageAssessment> Items)
{
    public string AccessibleName => Localized.Format(SharedStrings.MarksPercentTimelineName, Items.Count) + " " +
        string.Join("; ", Items.Select(item => item.Mark.Date.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture) +
            ": " + item.Mark.DisplayText + (item.Percent is { } percent ? " (" + GradeScale.Format(percent) + " %)" : "")));

    public static bool IsSubject(SubjectMarks subject) =>
        subject.AverageText?.Contains('%') == true ||
        !GradeScale.HasSchoolAverage(subject.AverageText) && (GradeScale.IsPointsSubject(subject) ||
            subject.Marks.Any(mark => mark.IsPoints || mark.MarkText.Contains('%')) && !subject.Marks.Any(IsNumericGrade));

    private static bool IsNumericGrade(Mark mark) => !mark.IsPoints && !mark.MarkText.Contains('%') &&
        decimal.TryParse(mark.MarkText.Trim().TrimEnd('-', '\u2212', '+').Replace(',', '.'),
            NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out _);

    public static SubjectPercentages? For(SubjectMarks subject)
    {
        if (!IsSubject(subject) || subject.Marks.Any(IsNumericGrade)) return null;
        return new(subject.Marks.OrderBy(mark => mark.Date).ThenBy(mark => mark.Edited)
            .ThenBy(mark => mark.Id, StringComparer.Ordinal).Select(mark =>
            {
                var (earned, maximum) = GradeScale.Points(mark);
                if (!(earned is >= 0 && maximum is > 0 && earned <= maximum))
                    (earned, maximum) = (null, null);
                var percent = Parse(mark.MarkText) ??
                    (earned is { } got && maximum is { } max ? got / max * 100 : (decimal?)null);
                return new PercentageAssessment(mark, percent, earned, maximum);
            }).ToArray());
    }

    internal static decimal? Parse(string? text)
    {
        var value = text?.Trim();
        return value?.EndsWith('%') == true &&
            decimal.TryParse(value[..^1].Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var percent) && percent is >= 0 and <= 100 ? percent : null;
    }

    internal static GradeHistory History(SubjectMarks subject)
    {
        GradeHistory Missing(GradeHistoryUnavailable reason) => new([], reason) { IsPercent = true };
        if (For(subject) is not { } percentages) return Missing(GradeHistoryUnavailable.MixedScale);
        if (percentages.Items.Count == 0 || percentages.Items.Any(item => item.Earned is null || item.Maximum is null))
            return Missing(GradeHistoryUnavailable.MissingPoints);

        decimal earned = 0, maximum = 0;
        var points = new List<GradeHistoryPoint>();
        foreach (var day in percentages.Items.GroupBy(item => item.Mark.Date.Date).OrderBy(group => group.Key))
        {
            foreach (var item in day)
            {
                earned += item.Earned!.Value;
                maximum += item.Maximum!.Value;
            }
            points.Add(new(day.Key, earned / maximum * 100));
        }
        var history = new GradeHistory(points, GradeHistoryUnavailable.None) { IsPercent = true };
        if (!GradeScale.HasSchoolAverage(subject.AverageText)) return history with { Unchecked = true };
        if (Parse(subject.AverageText) is not { } schoolAverage ||
            !GradeHistory.MatchesSchoolAverage(points[^1].Average, schoolAverage, subject.AverageText!.Replace("%", "").Trim()))
            return Missing(GradeHistoryUnavailable.Mismatch);
        return history;
    }
}
