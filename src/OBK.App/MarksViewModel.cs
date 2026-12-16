using OBK.Core;
using OBK.Core.Localization;
using System.Windows.Input;
using System.ComponentModel;
using System.Windows.Data;
using OBK.App.Localization;

namespace OBK.App;

public sealed record ChildMarksOverview(Login Owner, IReadOnlyList<OverallGrade> Grades)
{
    public string Label => Owner.ChildName ?? Owner.SchoolName ?? Owner.Username;
    public string AccessibleName => Label + ", " + SharedStrings.MarksShowOverview;
}

public sealed class MarksViewModel : ObservableObject
{
    private readonly LocalStore store;
    private readonly Action<string> reportError;
    private readonly Func<GradeEstimationSettings> estimation;
    private readonly ThemeManager? preferences;
    private MarksSort sort;
    private MarksGrouping grouping;
    private MarksCatalog catalog = new([]);
    private IReadOnlyList<Login> scope = [];
    private IReadOnlyList<MarksEntry> entries = [];
    private MarksEntry? selectedEntry;
    private MarksEntry? selectedSubject;
    private MarksEntry? selectedAssessment;
    private string search = "";
    private string status = "";
    private bool recent;
    private bool busy;
    private SubjectChartMode chart;
    private bool detailOutsideList;
    private bool roundSubjectAverages;

    public MarksViewModel(LocalStore store, Action<string> reportError, Func<Task> refresh, Func<bool> available,
        Func<GradeEstimationSettings>? estimation = null, ThemeManager? preferences = null)
    {
        this.store = store;
        this.reportError = reportError;
        this.estimation = estimation ?? (() => new());
        this.preferences = preferences;
        sort = preferences?.MarksSort ?? MarksSort.Date;
        grouping = preferences?.MarksGrouping ?? MarksGrouping.None;
        roundSubjectAverages = preferences?.RoundSubjectAverages ?? false;
        ClearSearchCommand = new RelayCommand(_ => Search = "");
        RefreshCommand = new AsyncCommand(_ => refresh(), reportError, _ => available());
        OpenEntryCommand = new AsyncCommand(p => p is MarksEntry entry ? OpenAsync(entry) : Task.CompletedTask,
            reportError, _ => !Busy);
        OpenAssessmentCommand = OpenEntryCommand;
        OpenMarkCommand = new AsyncCommand(p => p is string id && SelectedSubject?.Assessments
            .FirstOrDefault(entry => entry.Assessment!.Id == id) is { } assessment ? OpenAsync(assessment) : Task.CompletedTask,
            reportError, _ => !Busy);
        OpenOverviewCommand = new RelayCommand(p => ShowOverview((p as ChildMarksOverview)?.Owner), _ => !Busy);
        OpenOverviewMarkCommand = new AsyncCommand(p => p is string id &&
            OverviewCharts.Select(chart => chart.FindAssessment(id)).OfType<MarksEntry>().FirstOrDefault() is { } entry
                ? OpenAsync(entry) : Task.CompletedTask, reportError, _ => !Busy);
        ToggleJokerCommand = new RelayCommand(p => Joker?.Toggle(p as string), p => Joker?.CanErase(p as string) == true);
    }

    public ICommand RefreshCommand { get; }
    public ICommand OpenEntryCommand { get; }
    public ICommand OpenAssessmentCommand { get; }
    public ICommand OpenMarkCommand { get; }
    public ICommand OpenOverviewCommand { get; }
    public ICommand OpenOverviewMarkCommand { get; }
    public ICommand ClearSearchCommand { get; }
    private MarkSimulation? simulation;
    public MarkSimulation? Simulation
    {
        get => simulation;
        private set
        {
            if (!Set(ref simulation, value)) return;
            Notify(nameof(HasSimulation));
            Notify(nameof(SimulationUnavailable));
        }
    }
    public bool HasSimulation => Simulation is not null;
    private MarkJoker? joker;
    public MarkJoker? Joker
    {
        get => joker;
        private set
        {
            if (!Set(ref joker, value)) return;
            Notify(nameof(HasJoker));
            Notify(nameof(SimulationUnavailable));
        }
    }
    public bool HasJoker => Joker is not null;
    public ICommand ToggleJokerCommand { get; }
    public bool SimulationUnavailable => ShowSimulation && HasSubject && Simulation is null && Joker is null;
    // Every new subject, mode entry or page visit starts a fresh, unsaved experiment.
    public void DiscardSimulation()
    {
        Simulation = chart == SubjectChartMode.Simulate && SelectedSubject is { } subject ? MarkSimulation.For(subject) : null;
        Joker = chart == SubjectChartMode.Joker && SelectedSubject is { } erased ? MarkJoker.For(erased) : null;
    }
    public bool SearchActive => Search.Length > 0;
    public IReadOnlyList<DisplayOption<MarksSort>> SortOptions { get; } =
    [
        new(MarksSort.Date, AppStrings.MainSortOptionDate),
        new(MarksSort.Subject, SharedStrings.MarksSubject),
        new(MarksSort.Title, SharedStrings.MarksAssessmentTitle)
    ];
    public bool RoundSubjectAverages
    {
        get => roundSubjectAverages;
        set
        {
            if (!ApplyAverageMode(value)) return;
            SaveAverageMode(value);
        }
    }
    public void UpdateAverageMode()
    {
        if (preferences is not null) ApplyAverageMode(preferences.RoundSubjectAverages);
    }
    private bool ApplyAverageMode(bool selected)
    {
        if (!Set(ref roundSubjectAverages, selected, nameof(RoundSubjectAverages))) return false;
        Overall = GradeScale.Overall(catalog, selected);
        UpdateChildOveralls();
        Notify(nameof(Overall));
        Notify(nameof(HasOverall));
        return true;
    }
    private async void SaveAverageMode(bool selected)
    {
        if (preferences is null) return;
        try { await preferences.SetRoundSubjectAveragesAsync(selected); }
        catch (ObkException error) { Status = error.Message; reportError(error.Message); }
    }
    public IReadOnlyList<DisplayOption<MarksGrouping>> GroupOptions => new DisplayOption<MarksGrouping>[]
    {
        new(MarksGrouping.None, AppStrings.MainGroupOptionNone),
        new(MarksGrouping.Date, AppStrings.MainGroupOptionDate),
        new(MarksGrouping.Child, AppStrings.MainGroupOptionChild),
        new(MarksGrouping.Subject, SharedStrings.MarksSubject)
    }.Where(option => option.Value != MarksGrouping.Child || scope.Count > 1).ToArray();
    public MarksSort Sort
    {
        get => sort;
        set { if (Set(ref sort, value)) { Apply(); SaveArrangement(); } }
    }
    public MarksGrouping Grouping
    {
        get => grouping == MarksGrouping.Child && scope.Count <= 1 ? MarksGrouping.None : grouping;
        set { if (Set(ref grouping, value)) { Apply(); SaveArrangement(); } }
    }
    private async void SaveArrangement()
    {
        if (preferences is null) return;
        try { await preferences.SetMarksArrangementAsync(sort, grouping); }
        catch (ObkException error) { Status = error.Message; reportError(error.Message); }
    }
    public ICollectionView EntriesView { get; private set; } = new ListCollectionView(Array.Empty<MarksEntry>());
    public bool ShowBars
    {
        get => chart == SubjectChartMode.Bars;
        set => SetChart(value ? SubjectChartMode.Bars : ShowBars ? SubjectChartMode.Hidden : chart);
    }
    public bool ShowGraph
    {
        get => chart == SubjectChartMode.Graph;
        set => SetChart(value ? SubjectChartMode.Graph : ShowGraph ? SubjectChartMode.Hidden : chart);
    }
    // One Simulate button cycles: off → new (add a mark) → erase (joker) → off.
    public bool ShowSimulation
    {
        get => chart is SubjectChartMode.Simulate or SubjectChartMode.Joker;
        set => SetChart(value ? chart == SubjectChartMode.Joker ? chart : SubjectChartMode.Simulate : chart switch
        {
            SubjectChartMode.Simulate => SubjectChartMode.Joker,
            SubjectChartMode.Joker => SubjectChartMode.Hidden,
            _ => chart
        });
    }
    public bool ShowAddSimulation => chart == SubjectChartMode.Simulate;
    public bool ShowJoker => chart == SubjectChartMode.Joker;
    public string SimulationModeText => chart switch
    {
        SubjectChartMode.Simulate => SharedStrings.SimulationModeNew,
        SubjectChartMode.Joker => SharedStrings.SimulationModeErase,
        _ => ""
    };
    public bool HasBars => ShowBars && (SelectedSubject?.HasGrades == true || SelectedSubject?.Percentages?.Items.Count > 0);
    public bool BarsUnavailable => ShowBars && HasSubject && !HasBars;
    public string BarsUnavailableExplanation => SelectedSubject?.BarsUnavailableExplanation ?? "";
    private void SetChart(SubjectChartMode value)
    {
        if (chart == value) return;
        chart = value;
        Notify(nameof(ShowBars));
        Notify(nameof(ShowGraph));
        Notify(nameof(ShowSimulation));
        Notify(nameof(ShowAddSimulation));
        Notify(nameof(ShowJoker));
        Notify(nameof(SimulationModeText));
        Notify(nameof(HasBars));
        Notify(nameof(BarsUnavailable));
        DiscardSimulation();
        Notify(nameof(SimulationUnavailable));
    }
    public GradeHistory? History { get; private set; }
    public IReadOnlyList<OverallGrade> Overall { get; private set; } = [];
    public IReadOnlyList<ChildMarksOverview> ChildOverviews { get; private set; } = [];
    public bool HasChildOverviews => ChildOverviews.Count > 0;
    public Login? OverviewAccount { get; private set; }
    private Login? OverviewTitleOwner => OverviewAccount ?? (catalog.Accounts.Count == 1 ? catalog.Accounts[0].Owner : null);
    public string OverviewTitle => OverviewTitleOwner is { } owner
        ? Localized.Format(SharedStrings.MarksChildOverview, owner.ChildName ?? owner.SchoolName ?? owner.Username)
        : SharedStrings.MarksOverview;
    public IReadOnlyList<OverallGrade> OverviewOverall => OverviewAccount is { } owner
        ? ChildOverviews.Single(child => Same(child.Owner, owner)).Grades : Overall;
    public IReadOnlyList<MarksEntry> OverviewSubjects { get; private set; } = [];
    private IReadOnlyList<ChildGradeCharts> childCharts = [];
    public IReadOnlyList<ChildGradeCharts> OverviewCharts => childCharts
        .Where(chart => OverviewAccount is null || Same(chart.Owner, OverviewAccount)).ToArray();
    public bool ShowChildOverviewTitles => OverviewCharts.Count > 1;
    private string? overviewHoveredId;
    public string? OverviewHoveredId
    {
        get => overviewHoveredId;
        set { if (Set(ref overviewHoveredId, value)) Notify(nameof(OverviewAssessment)); }
    }
    public string OverviewAssessment => OverviewCharts.Select(chart => chart.FindAssessment(OverviewHoveredId ?? ""))
        .OfType<MarksEntry>().FirstOrDefault() is { } entry ? entry.AccessibleName : "";
    private string? hoveredMarkId;
    public string? HoveredMarkId { get => hoveredMarkId; set => Set(ref hoveredMarkId, value); }
    public bool HasOverall => !IsRecent && Overall.Count > 0;
    public bool Busy { get => busy; private set { if (Set(ref busy, value)) CommandManager.InvalidateRequerySuggested(); } }
    public bool IsRecent { get => recent; set { if (Set(ref recent, value)) { Notify(nameof(IsSubjects)); Notify(nameof(HasOverall)); Apply(); } } }
    public bool IsSubjects { get => !recent; set => IsRecent = !value; }
    public string Search { get => search; set { if (Set(ref search, value ?? "")) { detailOutsideList = false; Notify(nameof(SearchActive)); Apply(); } } }
    public string Status { get => status; set => Set(ref status, value); }
    public string Notice => catalog.Notice;
    public bool HasNotice => Notice.Length > 0;
    public int NewCount => catalog.NewCount;
    public int TotalCount => catalog.Accounts.Sum(account => account.Archive?.Data.Subjects.Sum(subject => subject.Marks.Count) ?? 0);
    public string CountText => Localized.Plural(TotalCount, SharedStrings.MarksCountOne, SharedStrings.MarksCountFew, SharedStrings.MarksCountMany);
    public IReadOnlyList<MarksEntry> Entries { get => entries; private set => Set(ref entries, value); }
    public MarksEntry? SelectedEntry
    {
        get => selectedEntry;
        set { if (Set(ref selectedEntry, value) && value is not null) { detailOutsideList = false; Show(value); } }
    }
    public MarksEntry? SelectedSubject
    {
        get => selectedSubject;
        private set
        {
            var changed = selectedSubject?.Key != value?.Key;
            var marksChanged = changed || selectedSubject is { } old && value is { } next && (old.Estimation != next.Estimation ||
                !old.Subject.Marks.Select(mark => mark.Version).SequenceEqual(next.Subject.Marks.Select(mark => mark.Version)));
            if (changed) HoveredMarkId = null;
            Set(ref selectedSubject, value);
            // Reloads (e.g. after opening an assessment) keep the experiment; another subject or new data starts fresh.
            if (marksChanged) DiscardSimulation();
            History = value?.History;
            Notify(nameof(History));
            Notify(nameof(HasBars));
            Notify(nameof(BarsUnavailable));
            Notify(nameof(BarsUnavailableExplanation));
            Notify(nameof(SimulationUnavailable));
            CommandManager.InvalidateRequerySuggested();
        }
    }
    public MarksEntry? SelectedAssessment { get => selectedAssessment; private set => Set(ref selectedAssessment, value); }
    public bool HasSubject => SelectedSubject is not null;
    public bool HasAssessment => SelectedAssessment is not null;
    public bool Empty => Entries.Count == 0;
    public string EmptyText => Search.Length > 0 ? SharedStrings.MarksNoMatches :
        scope.Count == 0 ? SharedStrings.MarksNoAccounts :
        catalog.Accounts.All(account => account.Archive is null) ? SharedStrings.MarksNoData : SharedStrings.MarksEmpty;

    public async Task LoadAsync(IReadOnlyList<Login> accounts)
    {
        Busy = true;
        try
        {
            scope = accounts.Select(owner => owner with { Password = null }).ToArray();
            Notify(nameof(GroupOptions));
            Notify(nameof(Grouping));
            var settings = estimation();
            catalog = await Task.Run(() => MarksCatalog.Read(store, scope, settings));
            Overall = GradeScale.Overall(catalog, RoundSubjectAverages);
            UpdateOverviews();
            Apply();
            Notify(nameof(Notice));
            Notify(nameof(HasNotice));
            Notify(nameof(NewCount));
            Notify(nameof(TotalCount));
            Notify(nameof(CountText));
            Notify(nameof(Overall));
            Notify(nameof(OverviewSubjects));
            Notify(nameof(HasOverall));
        }

        finally { Busy = false; }
    }

    public void UpdateEstimation()
    {
        catalog = new(catalog.Accounts, estimation());
        Overall = GradeScale.Overall(catalog, RoundSubjectAverages);
        UpdateOverviews();
        Apply();
        Notify(nameof(Overall));
        Notify(nameof(OverviewSubjects));
        Notify(nameof(HasOverall));
    }

    private static bool Same(Login left, Login right) => left.Url == right.Url && left.Username == right.Username;

    private void UpdateOverviews()
    {
        childCharts = catalog.Accounts.Select(account => new ChildGradeCharts(account, catalog.Estimation.Resolve(account.Owner))).ToArray();
        UpdateChildOveralls();
    }

    private void UpdateChildOveralls()
    {
        ChildOverviews = catalog.Accounts.Select(account => new ChildMarksOverview(account.Owner,
            GradeScale.Overall(new MarksCatalog([account], catalog.Estimation), RoundSubjectAverages))).ToArray();
        if (OverviewAccount is { } owner)
            OverviewAccount = ChildOverviews.FirstOrDefault(child => Same(child.Owner, owner))?.Owner;
        UpdateOverviewContent();
        Notify(nameof(ChildOverviews));
        Notify(nameof(HasChildOverviews));
    }

    private void UpdateOverviewContent()
    {
        OverviewSubjects = catalog.Subjects().Where(entry => OverviewAccount is null || Same(entry.Owner, OverviewAccount)).ToArray();
        Notify(nameof(OverviewAccount));
        Notify(nameof(OverviewTitle));
        Notify(nameof(OverviewOverall));
        Notify(nameof(OverviewSubjects));
        Notify(nameof(OverviewCharts));
        Notify(nameof(ShowChildOverviewTitles));
    }

    public void ShowOverview(Login? owner = null)
    {
        OverviewAccount = owner is null ? null : ChildOverviews.Single(child => Same(child.Owner, owner)).Owner;
        detailOutsideList = false;
        SelectedEntry = null;
        SelectedSubject = null;
        SelectedAssessment = null;
        HoveredMarkId = null;
        OverviewHoveredId = null;
        UpdateOverviewContent();
        Notify(nameof(HasSubject));
        Notify(nameof(HasAssessment));
    }

    private void Apply()
    {
        var subjectKey = SelectedSubject?.Key;
        var assessmentId = SelectedAssessment?.Assessment?.Id;
        Entries = IsRecent ? catalog.AllMarks(Search, Sort, Grouping) : catalog.Subjects(Search);
        var view = new ListCollectionView(Entries.ToArray());
        if (IsRecent && Grouping != MarksGrouping.None)
            view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(MarksEntry.GroupKey)));
        EntriesView = view;
        Notify(nameof(EntriesView));
        selectedEntry = Entries.FirstOrDefault(entry => entry.Key == subjectKey &&
            (!IsRecent || entry.Assessment?.Id == assessmentId));
        Notify(nameof(SelectedEntry));
        var subject = catalog.Subjects().FirstOrDefault(entry => entry.Key == subjectKey);
        // Overview links can explicitly open a subject outside the preserved search results.
        if (subject is not null && (detailOutsideList || Entries.Any(entry => entry.Key == subject.Key))) Show(subject);
        else { SelectedSubject = null; SelectedAssessment = null; }
        if (subject is not null && SelectedSubject is not null)
            SelectedAssessment = subject.Assessments.FirstOrDefault(entry => entry.Assessment!.Id == assessmentId);
        Notify(nameof(HasSubject));
        Notify(nameof(HasAssessment));
        Notify(nameof(Empty));
        Notify(nameof(EmptyText));
    }

    private void Show(MarksEntry entry)
    {
        SelectedSubject = entry with { Assessment = null };
        SelectedAssessment = entry.Assessment is null ? null : entry;
        Notify(nameof(HasSubject));
        Notify(nameof(HasAssessment));
    }

    public void RestoreSelection(string? key, string? assessmentId)
    {
        selectedEntry = Entries.FirstOrDefault(entry => entry.Key == key && (!IsRecent || entry.Assessment?.Id == assessmentId));
        Notify(nameof(SelectedEntry));
        var entry = selectedEntry ?? catalog.Subjects().FirstOrDefault(entry => entry.Key == key);
        if (entry is null) return;
        detailOutsideList = selectedEntry is null;
        Show(entry);
        SelectedAssessment = entry.Assessments.FirstOrDefault(assessment => assessment.Assessment!.Id == assessmentId);
        Notify(nameof(HasAssessment));
    }

    public async Task OpenAsync(MarksEntry entry)
    {
        selectedEntry = Entries.FirstOrDefault(row => row.Key == entry.Key && (!IsRecent || row.Assessment?.Id == entry.Assessment?.Id));
        detailOutsideList = selectedEntry is null;
        Notify(nameof(SelectedEntry));
        Show(entry);
        if (entry.Assessment is not { } mark) return;
        Busy = true;
        try
        {
            await Task.Run(() => store.AcknowledgeMark(entry.Owner.Url, entry.Owner.Username,
                mark.SubjectId, mark.Id, mark.Version));
        }
        catch (ObkException error) { Status = error.Message; reportError(error.Message); }
        finally { Busy = false; }
        await LoadAsync(scope);
    }
}
