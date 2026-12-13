using OBK.Core.Localization;

namespace OBK.Core;

public sealed record MarksAccount(Login Owner, MarksArchive? Archive, string? Error);

public sealed record MarksEntry(Login Owner, SubjectMarks Subject, MarksArchive Archive, Mark? Assessment = null)
{
    public bool ShowOwner { get; init; }
    public bool IsAlternate { get; init; }
    public string GroupKey { get; init; } = "";
    public string GroupLabel { get; init; } = "";
    public GradeEstimation Estimation { get; init; } = new();
    public string OwnerLabel => Owner.ChildName ?? Owner.SchoolName ?? Owner.Username;
    public string OwnerInitials => AvatarPresentation.Initials(OwnerLabel);
    public string OwnerColorKey => "Avatar" + AvatarPresentation.PaletteIndex(Owner.Url + "|" + Owner.Username);
    public string Key => Owner.Url + "\n" + Owner.Username + "\n" + Subject.Subject.Id;
    public string Title => Assessment is { Caption.Length: > 0 } mark ? mark.Caption :
        Assessment is null ? Subject.Subject.Name : SharedStrings.MarksAssessment;
    public string Subtitle => Assessment is null ? OwnerLabel : OwnerLabel + " · " + Subject.Subject.Name;
    public string Value => Assessment is { } mark
        ? mark.DisplayText
        : GradeScale.HasSchoolAverage(Subject.AverageText) ? Subject.AverageText!.Trim() :
            Grades?.Average is { Calculated: true } calculated ? calculated.DisplayText :
            Percent is { Calculated: true } percent ? percent.DisplayText :
            string.IsNullOrWhiteSpace(Subject.AverageText) ? "—" : Subject.AverageText.Trim();
    public bool IsCalculated => Assessment is null && (Grades?.Average.Calculated == true || Percent?.Calculated == true);
    public bool IsEstimated => Assessment is { } mark && GradeScale.Grade(mark, Estimation) is not null &&
        GradeScale.Grade(mark, GradeEstimation.Disabled) is null;
    public string ValueHint => IsEstimated
        ? Localized.Format(SharedStrings.MarksEstimatedValue, GradeScale.Format(GradeScale.Grade(Assessment!, Estimation)!.Value))
        : !IsCalculated ? Value :
        Percent is not null ? SharedStrings.MarksCalculatedPercent : SharedStrings.MarksCalculated;
    public bool CanShowRoundedValue => IsSubject && Grades is not null;
    public string RoundedValue => CanShowRoundedValue
        ? Grades!.Average.Band.ToString(LanguageSettings.Culture) : "";
    public string RoundedValueHint => CanShowRoundedValue
        ? Localized.Format(SharedStrings.MarksRoundedSubjectValue, RoundedValue, Value) : ValueHint;
    public string RoundedAccessibleName => CanShowRoundedValue ? AccessibleName + ", " + RoundedValueHint : AccessibleName;
    public int NewCount => Assessment is { } mark ? Archive.IsNew(mark) ? 1 : 0 : Subject.Marks.Count(Archive.IsNew);
    public bool IsNew => NewCount > 0;
    public string CountText => Localized.Plural(Subject.Marks.Count,
        SharedStrings.MarksCountOne, SharedStrings.MarksCountFew, SharedStrings.MarksCountMany);
    public string Detail => Assessment is { } mark ? mark.Date.ToString(SharedStrings.DateShortFormat, LanguageSettings.Culture) +
        " · " + WeightText(mark) : CountText;
    public bool IsSubject => Assessment is null;
    public bool NoAssessments => Subject.Marks.Count == 0;
    public SubjectGrades? Grades => GradeScale.For(Subject, Estimation);
    public bool HasGrades => Grades is not null;
    public bool CanSimulate => MarkSimulation.For(this) is not null;
    public string SimulationHint => CanSimulate ? SharedStrings.SimulationHint : MarkSimulation.UnavailableReason(this);
    public SubjectPercentages? Percentages => SubjectPercentages.For(Subject);
    public string BarsUnavailableExplanation => SubjectPercentages.IsSubject(Subject) && Percentages is null
        ? SharedStrings.MarksPercentMixedScale : SharedStrings.MarksBarsUnavailable;
    public GradeHistory History => GradeHistory.For(Subject, Estimation);
    public PercentAverage? Percent => GradeScale.Percent(Subject);
    public bool HasPercent => Percent is not null;
    public string RowSubtitle => IsSubject
        ? ShowOwner ? OwnerLabel + " · " + CountText : CountText
        : ShowOwner ? Subtitle : Subject.Subject.Name;
    public string RowDetail => IsSubject ? "" : Detail;
    public string AverageLabel => Subject.PointsOnly || Subject.Marks.Count > 0 && Subject.Marks.All(mark => mark.IsPoints)
        ? SharedStrings.MarksPoints : SharedStrings.MarksAverage;
    public string Provisional => string.IsNullOrWhiteSpace(Subject.TemporaryMark) ? "" :
        Localized.Format(SharedStrings.MarksProvisional, Subject.TemporaryMark);
    public string AccessibleName => string.Join(", ", new[] { Title, Subtitle, Value, IsCalculated || IsEstimated ? ValueHint : "",
        Detail, IsNew ? SharedStrings.MarksNew : "" }.Where(part => part.Length > 0));
    public string Period => Archive.Semester is { } semester
        ? Localized.Format(SharedStrings.MarksPeriod,
            Mark.ParseDate(semester.From).ToString("d", LanguageSettings.Culture),
            Mark.ParseDate(semester.To).ToString("d", LanguageSettings.Culture))
        : SharedStrings.MarksCurrentPeriod;
    public string SnapshotText => Localized.Format(SharedStrings.MarksSynced,
        Mark.ParseDate(Archive.SyncedAt).ToLocalTime().ToString(SharedStrings.DateLongFormat, LanguageSettings.Culture));
    public string AssessmentDetail => Assessment is { } mark ? string.Join(Environment.NewLine, new[]
    {
        Localized.Format(SharedStrings.MarksDate, mark.Date.ToString(SharedStrings.DateLongFormat, LanguageSettings.Culture)),
        Localized.Format(SharedStrings.MarksEdited, mark.Edited.ToString(SharedStrings.DateLongFormat, LanguageSettings.Culture)),
        WeightText(mark), IsEstimated ? ValueHint : null, mark.TypeNote ?? mark.Type,
        string.IsNullOrWhiteSpace(mark.TeacherId) ? null : Localized.Format(SharedStrings.MarksTeacher, mark.TeacherId),
        string.IsNullOrWhiteSpace(mark.Theme) ? null : Localized.Format(SharedStrings.MarksTopic, mark.Theme)
    }.Where(text => !string.IsNullOrWhiteSpace(text))) : "";
    public IReadOnlyList<MarksEntry> Assessments => Subject.Marks
        .OrderByDescending(mark => mark.Date).ThenByDescending(mark => mark.Edited)
        .ThenBy(mark => mark.Id, StringComparer.Ordinal)
        .Select(mark => this with { Assessment = mark }).ToArray();
    public static string WeightText(Mark mark) => mark.IsPoints ? SharedStrings.MarksPoints :
        mark.Weight is { } weight ? Localized.Format(SharedStrings.MarksWeight, weight) : SharedStrings.MarksWeightMissing;
}

public sealed class MarksCatalog(IReadOnlyList<MarksAccount> accounts, GradeEstimationSettings? estimation = null)
{
    public IReadOnlyList<MarksAccount> Accounts { get; } = accounts;
    public GradeEstimationSettings Estimation { get; } = estimation ?? new();
    public int NewCount => Accounts.Sum(account => account.Archive?.Data.Subjects
        .Sum(subject => subject.Marks.Count(account.Archive.IsNew)) ?? 0);
    public string Notice => string.Join(Environment.NewLine, Accounts.Select(account =>
        account.Error is { } error ? Localized.Format(SharedStrings.ErrorInContext, Label(account.Owner), error) :
        account.Archive is null ? Localized.Format(SharedStrings.ErrorInContext, Label(account.Owner), SharedStrings.MarksNoData) : "")
        .Where(text => text.Length > 0));

    public static MarksCatalog Read(LocalStore store, IEnumerable<Login> scope, GradeEstimationSettings? estimation = null) => new(scope.Select(owner =>
    {
        var safeOwner = owner with { Password = null };
        try { return new MarksAccount(safeOwner, store.LoadMarks(owner.Url, owner.Username), null); }
        catch (ObkException error) { return new MarksAccount(safeOwner, null, error.Message); }
    }).ToArray(), estimation);

    private static string Label(Login owner) => owner.ChildName ?? owner.SchoolName ?? owner.Username;
    private IEnumerable<MarksEntry> AllSubjects() => Accounts.Where(account => account.Archive is not null)
        .SelectMany(account => account.Archive!.Data.Subjects.Select(subject => new MarksEntry(account.Owner, subject, account.Archive)
            { Estimation = Estimation.Resolve(account.Owner) }));

    private IReadOnlyList<MarksEntry> Rows(IEnumerable<MarksEntry> entries) => entries
        .Select((entry, index) => entry with { ShowOwner = Accounts.Count > 1, IsAlternate = index % 2 == 1 }).ToArray();

    public IReadOnlyList<MarksEntry> Subjects(string search = "") => Rows(AllSubjects()
        .Where(entry => Matches(entry, search))
        .OrderBy(entry => entry.Subject.Subject.Name, StringComparer.Create(LanguageSettings.Culture, true))
        .ThenBy(entry => entry.OwnerLabel, StringComparer.Create(LanguageSettings.Culture, true))
        .ThenBy(entry => entry.Key, StringComparer.Ordinal));

    public IReadOnlyList<MarksEntry> Recent(string search = "") => AllMarks(search);

    public IReadOnlyList<MarksEntry> AllMarks(string search = "", MarksSort sort = MarksSort.Date,
        MarksGrouping grouping = MarksGrouping.None, DateTime? today = null) => MarksArrangement.Arrange(
        Rows(AllSubjects().SelectMany(entry => entry.Assessments).Where(entry => Matches(entry, search))),
        sort, grouping == MarksGrouping.Child && Accounts.Count <= 1 ? MarksGrouping.None : grouping,
        today ?? DateTime.Today);

    private static bool Matches(MarksEntry entry, string search)
    {
        var marks = entry.Assessment is { } selected ? [selected] : entry.Subject.Marks.ToArray();
        var text = string.Join(" ", new[] { entry.Subject.Subject.Name, entry.Subject.Subject.Abbrev,
            entry.OwnerLabel, entry.Owner.Username, entry.Owner.SchoolName }
            .Concat(marks.SelectMany(mark => new[] { mark.Caption, mark.Theme, mark.MarkText, mark.PointsText })));
        return MessageInsights.Matches(MessageInsights.Fold(text), search);
    }
}
