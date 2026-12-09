using OBK.Core.Localization;
using System.Text.Json;

namespace OBK.Core;

public enum AbsenceRefreshStatus { Downloaded, Unsupported, Denied, Invalid, Failed }
public enum AbsenceSubjectStatus { Available, NotPermitted, Unavailable }

public sealed record DailyAbsence(DateOnly Date, IReadOnlyDictionary<string, int> Counters);
public sealed record SubjectAbsence(string Name, IReadOnlyDictionary<string, int> Counters);
public sealed record AbsenceSnapshot(DateTimeOffset DownloadedAt, IReadOnlyList<DailyAbsence> Days,
    IReadOnlyList<SubjectAbsence> Subjects, AbsenceSubjectStatus SubjectStatus);
public sealed record AbsenceArchive(AbsenceRefreshStatus Status, AbsenceSnapshot? Snapshot)
{
    internal static readonly IReadOnlyList<string> DailyColumns =
        Array.AsReadOnly(new[] { "Unsolved", "Ok", "Missed", "Late", "Soon", "School", "DistanceTeaching" });
    internal static readonly IReadOnlyList<string> SubjectColumns =
        Array.AsReadOnly(new[] { "LessonsCount", "Base", "Late", "Soon", "School", "DistanceTeaching" });

    internal static AbsenceSnapshot Parse(JsonElement root, bool? canShowSubjects, DateTimeOffset downloadedAt)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Absences", out var days) ||
            days.ValueKind != JsonValueKind.Array)
            throw Invalid();
        if (root.TryGetProperty("PercentageThreshold", out var threshold) &&
            (threshold.ValueKind != JsonValueKind.Number || !threshold.TryGetDouble(out var value) ||
                value is < 0 or > 1))
            throw Invalid();

        var daily = new List<DailyAbsence>();
        foreach (var row in days.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("Date", out var date) ||
                date.ValueKind != JsonValueKind.String || !date.TryGetDateTimeOffset(out var parsed))
                throw Invalid();
            daily.Add(new(DateOnly.FromDateTime(parsed.Date),
                Counters(row, DailyColumns)));
        }

        var subjects = new List<SubjectAbsence>();
        var subjectStatus = canShowSubjects == false ? AbsenceSubjectStatus.NotPermitted : AbsenceSubjectStatus.Unavailable;
        if (root.TryGetProperty("AbsencesPerSubject", out var perSubject) && perSubject.ValueKind != JsonValueKind.Null)
        {
            if (perSubject.ValueKind != JsonValueKind.Array) throw Invalid();
            foreach (var row in perSubject.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("SubjectName", out var name) ||
                    name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString()))
                    throw Invalid();
                subjects.Add(new(name.GetString()!,
                    Counters(row, SubjectColumns)));
            }
            if (canShowSubjects != false && (canShowSubjects == true || subjects.Count > 0))
                subjectStatus = AbsenceSubjectStatus.Available;
        }
        return new(downloadedAt, daily.OrderByDescending(day => day.Date).ToArray(),
            subjectStatus == AbsenceSubjectStatus.Available ? subjects : [], subjectStatus);
    }

    private static Dictionary<string, int> Counters(JsonElement row, IReadOnlyList<string> names)
    {
        var counters = new Dictionary<string, int>();
        foreach (var name in names)
        {
            if (!row.TryGetProperty(name, out var field) || field.ValueKind != JsonValueKind.Number ||
                !field.TryGetInt32(out var count) || count < 0)
                throw Invalid();
            counters.Add(name, count);
        }
        return counters;
    }

    private static JsonException Invalid() => new(SharedStrings.AbsencesInvalid);
}

public enum AbsenceRateLevel { None, Zero, Normal, Warning, Danger }

public sealed record AbsenceRow(string Title, IReadOnlyDictionary<string, long> Counters, bool IsTotal = false,
    IReadOnlyList<AbsenceRow>? Days = null)
{
    public const double WarningRate = 0.125;
    public const double DangerRate = 0.25;

    public bool IsGroup => Days is { Count: > 0 };

    public double? Rate => Counters.TryGetValue("LessonsCount", out var lessons) && lessons > 0 &&
        Counters.TryGetValue("TotalAbsences", out var total) ? (double)total / lessons : null;

    public AbsenceRateLevel RateLevel => Rate switch
    {
        null => AbsenceRateLevel.None,
        0 => AbsenceRateLevel.Zero,
        > DangerRate => AbsenceRateLevel.Danger,
        > WarningRate => AbsenceRateLevel.Warning,
        _ => AbsenceRateLevel.Normal
    };

    public string RateText => Rate is { } rate ? rate.ToString("P1", LanguageSettings.Culture) : AbsenceTable.Empty;

    public string Text(string key) => AbsenceTable.Format(Counters[key]);

    public double SortValue(string key) => key == "AbsenceRate" ? Rate ?? -1 : Counters[key];
}

public sealed record AbsenceTable(string RowHeading, IReadOnlyList<string> Columns, IReadOnlyList<AbsenceRow> Rows,
    string Notice = "", string DetailHeading = "")
{
    public const string Empty = "\u2013";

    public bool HasRows => Rows.Count > 0;
    public IReadOnlyList<string> SummaryColumns => Columns.Where(IsSummaryColumn).ToArray();
    public IReadOnlyList<string> DetailColumns => Columns.Where(key => !IsSummaryColumn(key)).ToArray();
    public bool HasSummary => HasRows && Columns.Any(IsSummaryColumn);

    public static string Format(long value) => value == 0 ? Empty : value.ToString("N0", LanguageSettings.Culture);

    public bool IsSortable(string key) => Columns.Contains(key) && Rows.Any(row => !row.IsTotal && row.SortValue(key) > 0);

    // Totals stay last and days stay inside their month; ties keep the school's order.
    public AbsenceTable Sorted(string? key, bool descending)
    {
        if (key is null || !IsSortable(key)) return this;
        IReadOnlyList<AbsenceRow> Order(IEnumerable<AbsenceRow> rows) => (descending
            ? rows.OrderByDescending(row => row.SortValue(key)) : rows.OrderBy(row => row.SortValue(key)))
            .Select(row => row.IsGroup ? row with { Days = Order(row.Days!) } : row).ToArray();
        return this with { Rows = [.. Order(Rows.Where(row => !row.IsTotal)), .. Rows.Where(row => row.IsTotal)] };
    }

    public static bool IsSummaryColumn(string key) => key is "LessonsCount" or "TotalAbsences" or "AbsenceRate";

    public static string ColumnLabel(string key) => key switch
    {
        "Unsolved" => SharedStrings.AbsencesPending,
        "Ok" => SharedStrings.AbsencesApproved,
        "Missed" => SharedStrings.AbsencesMissed,
        "Late" => SharedStrings.AbsencesLate,
        "Soon" => SharedStrings.AbsencesEarly,
        "School" => SharedStrings.AbsencesSchool,
        "DistanceTeaching" => SharedStrings.AbsencesRemote,
        "LessonsCount" => SharedStrings.AbsencesLessons,
        "Base" => SharedStrings.AbsencesBase,
        "TotalAbsences" => SharedStrings.AbsencesTotal,
        "AbsenceRate" => SharedStrings.AbsencesRate,
        _ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown absence column.")
    };
}

public sealed record ChildAbsences(string Name, AbsenceArchive? Archive, bool ArchiveUnreadable = false)
{
    public string Status => ArchiveUnreadable ? SharedStrings.AbsencesCacheUnreadable : Archive?.Status switch
    {
        AbsenceRefreshStatus.Downloaded => "",
        AbsenceRefreshStatus.Unsupported => SharedStrings.AbsencesUnsupported,
        AbsenceRefreshStatus.Denied => SharedStrings.AbsencesDenied,
        AbsenceRefreshStatus.Invalid => SharedStrings.AbsencesInvalid,
        AbsenceRefreshStatus.Failed => SharedStrings.AbsencesFailed,
        _ => SharedStrings.AbsencesNotDownloaded
    };
    public string Summary
    {
        get
        {
            if (Archive?.Snapshot is not { } snapshot) return "";
            var days = snapshot.Days.Select(day => day.Date).Distinct().Count();
            return snapshot.SubjectStatus == AbsenceSubjectStatus.Available
                ? Localized.Format(SharedStrings.AbsencesSummary, days, snapshot.Subjects.Count)
                : Localized.Format(SharedStrings.AbsencesSummaryDays, days);
        }
    }

    public AbsenceTable Table(bool bySubject, bool byMonth = false)
    {
        var table = bySubject
            ? new AbsenceTable(SharedStrings.MarksSubject,
                ["LessonsCount", "TotalAbsences", "AbsenceRate", .. AbsenceArchive.SubjectColumns.Skip(1)], [],
                DetailHeading: SharedStrings.AbsencesDetailsHeading)
            : new AbsenceTable(byMonth ? SharedStrings.AbsencesMonth : SharedStrings.AbsencesDate, AbsenceArchive.DailyColumns, [],
                DetailHeading: byMonth ? SharedStrings.AbsencesMonthlyOverview : SharedStrings.AbsencesDailyOverview);
        if (Archive?.Snapshot is not { } snapshot) return table;
        if (!bySubject)
        {
            var days = snapshot.Days.Select(day => new AbsenceRow(day.Date.ToString("ddd ", LanguageSettings.Culture) + day.Date.ToString("d", LanguageSettings.Culture),
                SumCounters(AbsenceArchive.DailyColumns, [day.Counters]))).ToArray();
            return table with
            {
                Rows = byMonth
                    ? snapshot.Days.Select((day, index) => (day, row: days[index]))
                        .GroupBy(item => new DateOnly(item.day.Date.Year, item.day.Date.Month, 1))
                        .Select(month => new AbsenceRow(month.Key.ToString("Y", LanguageSettings.Culture),
                            SumCounters(AbsenceArchive.DailyColumns, month.Select(item => item.day.Counters)),
                            Days: month.Select(item => item.row).ToArray())).ToArray()
                    : days
            };
        }
        return snapshot.SubjectStatus switch
        {
            AbsenceSubjectStatus.NotPermitted => table with { Notice = SharedStrings.AbsencesSubjectPermission },
            AbsenceSubjectStatus.Unavailable => table with { Notice = SharedStrings.AbsencesSubjectUnavailable },
            _ when snapshot.Subjects.Count == 0 => table,
            _ => table with
            {
                Rows =
                [
                    .. snapshot.Subjects.Select(subject => new AbsenceRow(subject.Name, SubjectCounters([subject.Counters]))),
                    new(SharedStrings.AbsencesAllSubjects, SubjectCounters(snapshot.Subjects.Select(subject => subject.Counters)), IsTotal: true)
                ]
            }
        };

        static Dictionary<string, long> SubjectCounters(IEnumerable<IReadOnlyDictionary<string, int>> rows)
        {
            var counts = SumCounters(AbsenceArchive.SubjectColumns, rows);
            counts.Add("TotalAbsences", AbsenceArchive.SubjectColumns.Skip(1).Sum(key => counts[key]));
            return counts;
        }
    }

    private static Dictionary<string, long> SumCounters(IReadOnlyList<string> keys,
        IEnumerable<IReadOnlyDictionary<string, int>> rows)
    {
        var result = keys.ToDictionary(key => key, _ => 0L);
        foreach (var row in rows)
            foreach (var key in keys)
                result[key] += row[key];
        return result;
    }

    public static IReadOnlyList<ChildAbsences> Load(LocalStore store, IReadOnlyList<Login> accounts)
    {
        static string Label(Login account) => account.ChildName ?? account.SchoolName ?? account.Username;
        var duplicates = accounts.GroupBy(Label).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        return accounts.Select(account =>
        {
            var label = Label(account);
            if (duplicates.Contains(label))
                label = $"{label} ({account.Username} · {account.Url})";
            try { return new ChildAbsences(label, store.LoadAbsences(account.Url, account.Username)); }
            catch (ObkException) { return new ChildAbsences(label, null, ArchiveUnreadable: true); }
        }).ToArray();
    }

}
