using OBK.Core.Localization;

namespace OBK.Core;

public sealed class ChildGradeCharts
{
    public Login Owner { get; }
    public string Label => Owner.ChildName ?? Owner.SchoolName ?? Owner.Username;
    public string Title => Localized.Format(SharedStrings.MarksChildOverview, Label);
    public IReadOnlyList<MarksEntry> Subjects { get; }
    public IReadOnlyList<MarksEntry> Assessments { get; }
    public SubjectGrades? Bars { get; }
    public GradeHistory History { get; }
    public string Period { get; }
    public string Coverage { get; }
    public string Details { get; }
    public string CalculatedValue => History.Available
        ? new GradeAverage(Math.Round(History.Points[^1].Average, 2, MidpointRounding.AwayFromZero), true).DisplayText : "";
    public string HistoryValueLabel => History.Available
        ? Localized.Format(SharedStrings.MarksChildHistoryValue, CalculatedValue) : "";

    public ChildGradeCharts(MarksAccount account, GradeEstimation estimation)
    {
        Owner = account.Owner;
        var archive = account.Archive;
        Subjects = archive is null ? [] : archive.Data.Subjects.Select(subject =>
            new MarksEntry(Owner, subject, archive) { Estimation = estimation })
            .OrderBy(entry => entry.Title, StringComparer.Create(LanguageSettings.Culture, true)).ToArray();
        Period = Subjects.FirstOrDefault()?.Period ?? SharedStrings.MarksCurrentPeriod;
        var histories = new List<GradeHistory>();
        var items = new List<GradeItem>();
        var assessments = new List<MarksEntry>();
        var details = new List<string>();
        var hasEstimates = false;
        foreach (var subject in Subjects)
        {
            var history = subject.History;
            var compatible = !SubjectPercentages.IsSubject(subject.Subject) && !GradeScale.IsPointsSubject(subject.Subject) &&
                subject.Subject.AverageText?.Contains('%') != true &&
                (!GradeScale.HasSchoolAverage(subject.Subject.AverageText) ||
                    GradeScale.ParseAverage(subject.Subject.AverageText) is not null) &&
                !subject.Subject.Marks.Any(mark => !mark.IsPoints && GradeScale.NumericGrade(mark.MarkText, estimation) is null &&
                    int.TryParse(mark.MarkText.Trim(), out _));
            if (compatible && history.Available)
            {
                histories.Add(history);
                hasEstimates |= subject.Assessments.Any(entry => entry.IsEstimated && entry.Assessment!.Weight > 0);
            }
            var grades = compatible ? subject.Grades : null;
            // Partial subjects may have no calculable current average but still have a valid history.
            if (compatible && (grades is not null || history.Available))
                foreach (var entry in subject.Assessments)
                {
                    var mark = entry.Assessment!;
                    assessments.Add(entry);
                    items.Add(new(mark with { Id = BarId(entry) }, GradeScale.Grade(mark, estimation), entry.IsEstimated));
                }
            var reason = !compatible ? SharedStrings.MarksChildIncompatible :
                !history.Available ? history.Explanation :
                history.OmittedCount > 0 ? history.Brief :
                history.Unchecked ? SharedStrings.MarksHistoryUnchecked : SharedStrings.MarksChildIncluded;
            details.Add(subject.Title + ": " + reason);
        }
        Assessments = assessments;
        var points = new List<GradeHistoryPoint>();
        var current = new Dictionary<int, decimal>();
        foreach (var day in histories.SelectMany((history, index) =>
            history.Points.Select(point => (Index: index, Point: point)))
            .GroupBy(item => item.Point.Date).OrderBy(group => group.Key))
        {
            foreach (var item in day) current[item.Index] = item.Point.Average;
            points.Add(new(day.Key, current.Values.Average()));
        }
        Coverage = Localized.Format(SharedStrings.MarksChildCoverage, histories.Count, Subjects.Count,
            histories.Sum(history => history.OmittedCount));
        Details = string.Join(Environment.NewLine, details);
        History = new(points, points.Count == 0 ? GradeHistoryUnavailable.NoGrades : GradeHistoryUnavailable.None)
        {
            OmittedCount = histories.Sum(history => history.OmittedCount),
            HasEstimates = hasEstimates,
            ScopeExplanation = string.Join(Environment.NewLine, new[]
            {
                SharedStrings.MarksChildCalculation, Coverage, Period, Details,
                account.Error ?? (archive is null ? SharedStrings.MarksNoData : "")
            }.Where(text => text.Length > 0))
        };
        if (items.Count > 0)
        {
            var average = History.Available ? History.Points[^1].Average :
                Subjects.Select(entry => entry.Grades?.Average.Value).OfType<decimal>().Average();
            Bars = new(new(average, true), items.OrderBy(item => item.Mark.Date).ThenBy(item => item.Mark.Edited)
                .ThenBy(item => item.Mark.Id, StringComparer.Ordinal).ToArray());
        }
    }

    public static string BarId(MarksEntry entry) => GradeEstimationSettings.ChildKey(entry.Owner) + entry.Assessment!.Key;
    public MarksEntry? FindAssessment(string id) => Assessments.FirstOrDefault(entry => BarId(entry) == id);
}
