using System.ComponentModel;
using System.Globalization;
using OBK.Core.Localization;

namespace OBK.Core;

public sealed class MarkSimulation : INotifyPropertyChanged
{
    private readonly decimal weightedTotal;
    private readonly decimal totalWeight;
    private int? grade;
    private string weightText;

    private MarkSimulation(MarksEntry entry, decimal weightedTotal, decimal totalWeight, int initialWeight, bool estimated,
        int skipped)
    {
        SubjectName = entry.Subject.Subject.Name;
        OwnerLabel = entry.OwnerLabel;
        Period = entry.Period;
        this.weightedTotal = weightedTotal;
        this.totalWeight = totalWeight;
        InitialWeight = initialWeight;
        weightText = initialWeight.ToString(CultureInfo.InvariantCulture);
        HasEstimates = estimated;
        SkippedCount = skipped;
    }

    public static MarkSimulation? For(MarksEntry entry) => Evaluate(entry).Simulation;

    public static string UnavailableReason(MarksEntry entry) => Evaluate(entry).Reason;

    // Text marks such as X or N are skipped only when the school's own average confirms they do not count.
    private static (MarkSimulation? Simulation, string Reason) Evaluate(MarksEntry entry)
    {
        var subject = entry.Subject;
        if (subject.PointsOnly || SubjectPercentages.IsSubject(subject))
            return (null, SharedStrings.SimulationUnavailableScale);
        var contributing = subject.Marks.Where(mark => mark.Weight != 0).ToArray();
        var graded = contributing.Where(mark => GradeScale.Grade(mark, entry.Estimation) is not null).ToArray();
        var skipped = contributing.Except(graded).ToArray();
        if (skipped.Any(mark => mark.IsPoints || mark.MarkText.Contains('%') || !IsTextMark(mark.MarkText)))
            return (null, SharedStrings.SimulationUnavailableScale);
        if (graded.Length == 0) return (null, SharedStrings.SimulationUnavailableNoGrades);
        if (graded.Any(mark => mark.Weight is null or < 0)) return (null, SharedStrings.SimulationUnavailableData);
        var weightedTotal = graded.Sum(mark => GradeScale.Grade(mark, entry.Estimation)!.Value * mark.Weight!.Value);
        var totalWeight = graded.Sum(mark => (decimal)mark.Weight!.Value);
        if (skipped.Length > 0 && !(GradeScale.ParseAverage(subject.AverageText) is { } school &&
            GradeHistory.MatchesSchoolAverage(weightedTotal / totalWeight, school, subject.AverageText!)))
            return (null, SharedStrings.SimulationUnavailableData);
        var weight = graded.GroupBy(mark => mark.Weight!.Value)
            .OrderByDescending(group => group.Count()).ThenBy(group => group.Key).First().Key;
        return (new(entry, weightedTotal, totalWeight, weight,
            graded.Any(mark => GradeScale.Grade(mark, GradeEstimation.Disabled) is null), skipped.Length), "");
    }

    // Letters only: digits (other scales or unestimated minus grades) are never treated as non-counting.
    private static bool IsTextMark(string text) => text.Trim() is { Length: > 0 } value && value.All(char.IsLetter);

    public string SubjectName { get; }
    public string OwnerLabel { get; }
    public string Period { get; }
    public int InitialWeight { get; }
    public bool HasEstimates { get; }
    public int SkippedCount { get; }
    public bool HasSkipped => SkippedCount > 0;
    public string SkippedNotice => HasSkipped ? Localized.Format(SharedStrings.SimulationSkipped, SkippedCount) : "";
    public string EstimationNotice => HasEstimates ? SharedStrings.MarksEstimatedNotice : "";
    public GradeAverage Current => Average(weightedTotal / totalWeight);
    public string CurrentSemester => Current.Band.ToString(LanguageSettings.Culture);
    public int? Grade
    {
        get => grade;
        set
        {
            if (value is not null and (< 1 or > 5)) throw new ObkException(SharedStrings.ErrorMarksInvalid);
            if (grade == value) return;
            grade = value;
            Changed();
        }
    }
    public string WeightText
    {
        get => weightText;
        set
        {
            if (weightText == value) return;
            weightText = value ?? "";
            Changed();
        }
    }
    private int? Weight => int.TryParse(weightText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var weight) &&
        weight > 0 ? weight : null;
    public string Error => Weight is null ? SharedStrings.SimulationWeightError : "";
    public bool HasError => Error.Length > 0;
    public GradeAverage? Result => Grade is { } mark && Weight is { } weight
        ? Average((weightedTotal + (decimal)mark * weight) / (totalWeight + weight)) : null;
    public string AverageComparison => Current.Text + " → " + (Result?.Text ?? "—");
    public string SemesterComparison => CurrentSemester + " → " +
        (Result?.Band.ToString(LanguageSettings.Culture) ?? "—");
    public bool NeedsGrade => Grade is null;

    public void Reset()
    {
        grade = null;
        weightText = InitialWeight.ToString(CultureInfo.InvariantCulture);
        Changed();
    }

    private static GradeAverage Average(decimal value) =>
        new(Math.Round(value, 2, MidpointRounding.AwayFromZero), Calculated: true);
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
}
