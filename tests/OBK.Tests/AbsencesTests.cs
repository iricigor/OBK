using Microsoft.Data.Sqlite;
using OBK.Core;
using OBK.Core.Localization;
using System.Net;
using Xunit;

namespace OBK.Tests;

public sealed class AbsencesTests : IDisposable
{
    private const string School = "https://school.example";
    private const string Supported = """
        {"EnabledModules":[{"Module":"Marks","Rights":["ShowMarks"]},{"Module":"Absence","Rights":["ShowAbsencePercentage"]}]}
        """;
    private const string Data = """
        {"PercentageThreshold":0.18,
         "Absences":[{"Date":"2026-11-27T00:00:00+14:00","Unsolved":0,"Ok":2,"Missed":0,"Late":1,
         "Soon":0,"School":0,"DistanceTeaching":0}],
         "AbsencesPerSubject":[{"SubjectName":"Fictional mathematics","LessonsCount":18,"Base":2,"Late":1,
         "Soon":0,"School":0,"DistanceTeaching":0}]}
        """;
    private readonly string database = Path.Combine(Path.GetTempPath(), $"obk-absences-{Guid.NewGuid():N}.sqlite3");

    [Fact]
    public void AndroidSubjectFiltersKeepTotalsAndAllowRestoringZeroAbsenceSubjects()
    {
        var absent = new AbsenceRow("Mathematics", new Dictionary<string, long>
        {
            ["LessonsCount"] = 20, ["TotalAbsences"] = 2
        });
        var zero = new AbsenceRow("Science", new Dictionary<string, long>
        {
            ["LessonsCount"] = 12, ["TotalAbsences"] = 0
        });
        var noLessons = new AbsenceRow("Music", new Dictionary<string, long>
        {
            ["LessonsCount"] = 0, ["TotalAbsences"] = 0
        });
        var total = new AbsenceRow("All subjects", new Dictionary<string, long>
        {
            ["LessonsCount"] = 32, ["TotalAbsences"] = 2
        }, IsTotal: true);
        var table = new AbsenceTable("Subject", ["LessonsCount", "TotalAbsences"], [absent, zero, noLessons, total]);

        Assert.Equal([absent, total], OBK.AndroidApp.AbsenceFilters.Apply(table, "", true).Rows);
        Assert.Equal([zero, total], OBK.AndroidApp.AbsenceFilters.Apply(table, " SCI ", false).Rows);
        Assert.Equal([total], OBK.AndroidApp.AbsenceFilters.Apply(table, "Science", true).Rows);
        Assert.Equal([total], OBK.AndroidApp.AbsenceFilters.Apply(table, "unmatched", false).Rows);
        Assert.Equal(table.Rows, OBK.AndroidApp.AbsenceFilters.Apply(table, "", false).Rows);
        Assert.Same(total, OBK.AndroidApp.AbsenceFilters.Apply(table, "", true).Rows.Last());
    }

    [Fact]
    public void AndroidDateSearchFiltersWithinMonthsAndRecalculatesVisibleMonthCounters()
    {
        var first = new AbsenceRow("Mon 11/2/2026", new Dictionary<string, long> { ["Ok"] = 3, ["Late"] = 0 });
        var second = new AbsenceRow("Tue 11/3/2026", new Dictionary<string, long> { ["Ok"] = 1, ["Late"] = 1 });
        var month = new AbsenceRow("November 2026", new Dictionary<string, long> { ["Ok"] = 4, ["Late"] = 1 },
            Days: [first, second]);
        var table = new AbsenceTable("Month", ["Ok", "Late"], [month]);

        var filtered = Assert.Single(OBK.AndroidApp.AbsenceFilters.Apply(table, "11/3", false).Rows);
        Assert.Same(second, Assert.Single(filtered.Days!));
        Assert.Equal(1, filtered.Counters["Ok"]);
        Assert.Equal(1, filtered.Counters["Late"]);
        Assert.Equal(month, Assert.Single(OBK.AndroidApp.AbsenceFilters.Apply(table, "novEMBER", false).Rows));
        Assert.Empty(OBK.AndroidApp.AbsenceFilters.Apply(table, "12/1", false).Rows);
        var daily = table with { Rows = [first, second] };
        Assert.Equal([second], OBK.AndroidApp.AbsenceFilters.Apply(daily, "11/3", false).Rows);
        Assert.Equal(2, month.Days!.Count);
        Assert.Equal(4, month.Counters["Ok"]);
    }

    [Fact]
    public async Task RefreshStoresProtectedDataBySchoolAndChildAndKeepsLastSnapshotOnErrors()
    {
        var store = new LocalStore(database);
        using var first = new SchoolHandler(Supported, Data);
        await Refresh(store, first, School + "/", "alex");
        var initial = store.LoadAbsences(School, "alex")!.Snapshot!;
        Assert.Equal(new DateOnly(2026, 11, 27), Assert.Single(initial.Days).Date);
        Assert.Equal(2, Assert.Single(initial.Days).Counters["Ok"]);
        Assert.Equal(2, Assert.Single(initial.Subjects).Counters["Base"]);
        Assert.Equal(["/api/3/user", "/api/3/marks", "/api/3/absence/student"], first.Paths);

        using var second = new SchoolHandler(Supported, """{"Absences":[],"AbsencesPerSubject":[]}""");
        await Refresh(store, second, School, "sam");
        using var otherSchool = new SchoolHandler(Supported, """{"Absences":[],"AbsencesPerSubject":[]}""");
        await Refresh(store, otherSchool, "https://other.example", "alex");
        using var rejected = new SchoolHandler(Supported, "", HttpStatusCode.Forbidden);
        await Refresh(store, rejected, School, "alex");
        var failed = new LocalStore(database).LoadAbsences(School, "alex")!;
        Assert.Equal(AbsenceRefreshStatus.Denied, failed.Status);
        Assert.Equal(initial.DownloadedAt, failed.Snapshot!.DownloadedAt);
        Assert.Equal("Fictional mathematics", Assert.Single(failed.Snapshot.Subjects).Name);
        Assert.Empty(store.LoadAbsences(School, "sam")!.Snapshot!.Days);
        Assert.Empty(store.LoadAbsences("https://other.example", "alex")!.Snapshot!.Days);
        Assert.Null(store.LoadAbsences(School, "unseen"));
        var sameNames = ChildAbsences.Load(store, [new(School, "alex", ChildName: "Alex"),
            new("https://other.example", "alex", ChildName: "Alex")]);
        Assert.NotEqual(sameNames[0].Name, sameNames[1].Name);
        Assert.Single(sameNames[0].Archive!.Snapshot!.Days);
        Assert.Empty(sameNames[1].Archive!.Snapshot!.Days);
        Assert.Equal(OBK.Core.Localization.Localized.Format(
            OBK.Core.Localization.SharedStrings.AbsencesSummary, 1, 1), sameNames[0].Summary);
        var daily = sameNames[0].Table(bySubject: false);
        Assert.Equal(["Unsolved", "Ok", "Missed", "Late", "Soon", "School", "DistanceTeaching"], daily.Columns);
        var dailyRow = Assert.Single(daily.Rows);
        Assert.Equal<long>([0, 2, 0, 1, 0, 0, 0], daily.Columns.Select(key => dailyRow.Counters[key]));
        Assert.Equal(AbsenceTable.Empty, dailyRow.Text("Unsolved"));
        Assert.False(dailyRow.IsGroup);
        var subjects = sameNames[0].Table(bySubject: true);
        Assert.Equal(["LessonsCount", "TotalAbsences", "AbsenceRate", "Base", "Late", "Soon", "School", "DistanceTeaching"], subjects.Columns);
        var subjectRow = Assert.Single(subjects.Rows, row => !row.IsTotal);
        Assert.Equal("Fictional mathematics", subjectRow.Title);
        Assert.Equal<long>([18, 3, 2, 1, 0, 0, 0],
            subjects.Columns.Where(key => key != "AbsenceRate").Select(key => subjectRow.Counters[key]));
        Assert.Equal(["LessonsCount", "TotalAbsences", "AbsenceRate"], subjects.SummaryColumns);
        Assert.Equal(AbsenceRateLevel.Warning, subjectRow.RateLevel);

        using var connection = new SqliteConnection($"Data Source={database};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT snapshot FROM absences WHERE url = 'https://school.example' AND username = 'alex'";
        var payload = Assert.IsType<byte[]>(command.ExecuteScalar());
        Assert.DoesNotContain("Fictional mathematics", System.Text.Encoding.UTF8.GetString(payload));
        Assert.Contains("Fictional mathematics", System.Text.Encoding.UTF8.GetString(LocalStore.Unprotect(payload)));
    }

    [Fact]
    public void MonthlyAndSubjectTotalsAddEachCounterSeparately()
    {
        var days = new[]
        {
            new DailyAbsence(new(2026, 1, 12), Daily(int.MaxValue, 1)),
            new DailyAbsence(new(2026, 1, 10), Daily(2, 0)),
            new DailyAbsence(new(2025, 12, 22), Daily(4, 1))
        };
        var subjects = new[]
        {
            new SubjectAbsence("Mathematics", Subject(16, 4, 2)),
            new SubjectAbsence("History", Subject(32, 1, 3))
        };
        var child = new ChildAbsences("Alex", new(AbsenceRefreshStatus.Downloaded,
            new(DateTimeOffset.UtcNow, days, subjects, AbsenceSubjectStatus.Available)));

        var monthly = child.Table(bySubject: false, byMonth: true);
        Assert.Equal(SharedStrings.AbsencesMonth, monthly.RowHeading);
        Assert.Collection(monthly.Rows,
            january =>
            {
                Assert.Equal(new DateOnly(2026, 1, 1).ToString("Y", LanguageSettings.Culture), january.Title);
                Assert.Equal((long)int.MaxValue + 2, january.Counters["Ok"]);
                Assert.Equal(1, january.Counters["Late"]);
                Assert.True(january.IsGroup);
                Assert.Equal(["Mon 1/12/2026",
                    "Sat 1/10/2026"], january.Days!.Select(day => day.Title));
                Assert.Equal(2, january.Days![1].Counters["Ok"]);
            },
            december => Assert.Equal(4, december.Counters["Ok"]));
        Assert.Equal(3, child.Table(bySubject: false).Rows.Count);

        var detail = child.Table(bySubject: true);
        Assert.Empty(detail.Notice);
        Assert.Equal(["Base", "Late", "Soon", "School", "DistanceTeaching"], detail.DetailColumns);
        Assert.Collection(detail.Rows,
            mathematics =>
            {
                Assert.Equal(6, mathematics.Counters["TotalAbsences"]);
                Assert.Equal(0.375, mathematics.Rate);
                Assert.Equal(AbsenceRateLevel.Danger, mathematics.RateLevel);
            },
            history =>
            {
                Assert.Equal(4, history.Counters["TotalAbsences"]);
                Assert.Equal(AbsenceRateLevel.Normal, history.RateLevel);
                Assert.Equal(0.125.ToString("P1", LanguageSettings.Culture), history.RateText);
            },
            total =>
            {
                Assert.True(total.IsTotal);
                Assert.Equal(SharedStrings.AbsencesAllSubjects, total.Title);
                Assert.Equal<long>([48, 10, 5, 5, 0, 0, 0],
                    detail.Columns.Where(key => key != "AbsenceRate").Select(key => total.Counters[key]));
                Assert.Equal(AbsenceRateLevel.Warning, total.RateLevel);
            });
        var noLessons = new AbsenceRow("Empty", new Dictionary<string, long> { ["LessonsCount"] = 0, ["TotalAbsences"] = 0 });
        Assert.Equal(AbsenceRateLevel.None, noLessons.RateLevel);
        Assert.Equal(AbsenceTable.Empty, noLessons.RateText);
        var noAbsences = new AbsenceRow("Clean", new Dictionary<string, long> { ["LessonsCount"] = 10, ["TotalAbsences"] = 0 });
        Assert.Equal(AbsenceRateLevel.Zero, noAbsences.RateLevel);
        Assert.Equal(0d.ToString("P1", LanguageSettings.Culture), noAbsences.RateText);

        Assert.False(detail.IsSortable("Soon"));
        Assert.Same(detail, detail.Sorted("Soon", descending: true));
        Assert.Equal(["Mathematics", "History", SharedStrings.AbsencesAllSubjects],
            detail.Sorted("Late", descending: false).Rows.Select(row => row.Title));
        Assert.Equal(["History", "Mathematics", SharedStrings.AbsencesAllSubjects],
            detail.Sorted("Late", descending: true).Rows.Select(row => row.Title));
        Assert.Equal(["Mathematics", "History", SharedStrings.AbsencesAllSubjects],
            detail.Sorted("AbsenceRate", descending: true).Rows.Select(row => row.Title));
        var byOk = monthly.Sorted("Ok", descending: false);
        Assert.Equal(monthly.Rows[1].Title, byOk.Rows[0].Title);
        Assert.Equal("Sat 1/10/2026", byOk.Rows[1].Days![0].Title);

        static Dictionary<string, int> Daily(int ok, int late) => new()
        {
            ["Unsolved"] = 0, ["Ok"] = ok, ["Missed"] = 0, ["Late"] = late,
            ["Soon"] = 0, ["School"] = 0, ["DistanceTeaching"] = 0
        };
        static Dictionary<string, int> Subject(int lessons, int count, int late) => new()
        {
            ["LessonsCount"] = lessons, ["Base"] = count, ["Late"] = late,
            ["Soon"] = 0, ["School"] = 0, ["DistanceTeaching"] = 0
        };
    }

    [Theory]
    [InlineData("[]", true, AbsenceSubjectStatus.Available)]
    [InlineData("[]", false, AbsenceSubjectStatus.NotPermitted)]
    [InlineData("[]", null, AbsenceSubjectStatus.Unavailable)]
    [InlineData(null, true, AbsenceSubjectStatus.Unavailable)]
    public async Task EmptySubjectListDependsOnVerifiedPermission(string? subjectData, bool? permission, AbsenceSubjectStatus expected)
    {
        var store = new LocalStore(database);
        var rights = permission switch
        {
            true => """ "Rights":["ShowAbsencePercentage"] """,
            false => """ "Rights":[] """,
            _ => """ "Rights":null """
        };
        var caps = $$"""
            {"EnabledModules":[{"Module":"Marks","Rights":["ShowMarks"]},{"Module":"Absence",{{rights}}}]}
            """;
        var payload = subjectData is null ? """{"Absences":[]}""" : $$"""{"Absences":[],"AbsencesPerSubject":{{subjectData}}}""";
        if (permission == false)
            payload = Data[..Data.IndexOf("\"AbsencesPerSubject\"", StringComparison.Ordinal)] + "\"AbsencesPerSubject\":[]}";
        using var school = new SchoolHandler(caps, payload);
        await Refresh(store, school, School, "child", permission is null);
        var data = store.LoadAbsences(School, "child")!.Snapshot!;
        Assert.Equal(permission == false ? 1 : 0, data.Days.Count);
        Assert.Empty(data.Subjects);
        Assert.Equal(expected, data.SubjectStatus);
        if (permission == false)
        {
            var child = Assert.Single(ChildAbsences.Load(store, [new(School, "child")]));
            Assert.Equal(OBK.Core.Localization.Localized.Format(
                OBK.Core.Localization.SharedStrings.AbsencesSummaryDays, 1), child.Summary);
            Assert.Single(child.Table(bySubject: false).Rows);
            var subjects = child.Table(bySubject: true);
            Assert.Empty(subjects.Rows);
            Assert.Equal(OBK.Core.Localization.SharedStrings.AbsencesSubjectPermission,
                subjects.Notice);
        }
    }

    [Theory]
    [InlineData("{\"Absences\":null}", HttpStatusCode.OK, AbsenceRefreshStatus.Invalid)]
    [InlineData("{\"Absences\":[{\"Date\":\"2026-02-30T00:00:00Z\"}]}", HttpStatusCode.OK, AbsenceRefreshStatus.Invalid)]
    [InlineData("{\"Absences\":[],\"AbsencesPerSubject\":{}}", HttpStatusCode.OK, AbsenceRefreshStatus.Invalid)]
    [InlineData("{", HttpStatusCode.OK, AbsenceRefreshStatus.Invalid)]
    [InlineData("", HttpStatusCode.NotFound, AbsenceRefreshStatus.Unsupported)]
    [InlineData("", HttpStatusCode.InternalServerError, AbsenceRefreshStatus.Failed)]
    public async Task UnusableResponseIsNotAnEmptyDownload(string body, HttpStatusCode status, AbsenceRefreshStatus expected)
    {
        var store = new LocalStore(database);
        using var school = new SchoolHandler(Supported, body, status);
        await Refresh(store, school, School, "child");
        var archive = store.LoadAbsences(School, "child")!;
        Assert.Equal(expected, archive.Status);
        Assert.Null(archive.Snapshot);
    }

    [Fact]
    public async Task MissingModuleDoesNotRequestAbsencesAndInvalidCountersDoNotEraseDailyData()
    {
        var store = new LocalStore(database);
        using var noModule = new SchoolHandler("""{"EnabledModules":[{"Module":"Marks","Rights":["ShowMarks"]}]}""", "");
        await Refresh(store, noModule, School, "unsupported");
        Assert.DoesNotContain("/api/3/absence/student", noModule.Paths);
        Assert.Equal(AbsenceRefreshStatus.Unsupported, store.LoadAbsences(School, "unsupported")!.Status);
        using var good = new SchoolHandler(Supported, Data);
        await Refresh(store, good, School, "child");
        using var invalid = new SchoolHandler(Supported, Data.Replace("\"Ok\":2", "\"Ok\":-1", StringComparison.Ordinal));
        await Refresh(store, invalid, School, "child");
        var retained = store.LoadAbsences(School, "child")!;
        Assert.Equal(AbsenceRefreshStatus.Invalid, retained.Status);
        Assert.Equal(2, Assert.Single(retained.Snapshot!.Days).Counters["Ok"]);
    }

    private static async Task Refresh(LocalStore store, SchoolHandler handler, string url, string username, bool marksFail = false)
    {
        using var client = new KomensClient(url, handler);
        var messagesDownloaded = false;
        var refresh = client.RefreshAccountAsync("fixture-token", store, username, () =>
        {
            messagesDownloaded = true;
            return Task.CompletedTask;
        });
        if (marksFail) await Assert.ThrowsAsync<ObkException>(() => refresh);
        else await refresh;
        Assert.True(messagesDownloaded);
    }

    public void Dispose() => File.Delete(database);

    private sealed class SchoolHandler(string capabilities, string absences, HttpStatusCode absenceStatus = HttpStatusCode.OK)
        : HttpMessageHandler
    {
        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("fixture-token", request.Headers.Authorization?.Parameter);
            var path = request.RequestUri!.AbsolutePath;
            Paths.Add(path);
            var (code, body) = path switch
            {
                "/api/3/user" => (HttpStatusCode.OK, capabilities),
                "/api/3/marks" => (HttpStatusCode.OK, """{"Subjects":[]}"""),
                "/api/3/absence/student" => (absenceStatus, absences),
                _ => throw new InvalidOperationException(path)
            };
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
        }
    }
}
