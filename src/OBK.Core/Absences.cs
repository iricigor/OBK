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

public sealed record AbsenceRow(string Title, IReadOnlyDictionary<string, int> Counters);
public sealed record AbsenceTable(string RowHeading, IReadOnlyList<string> Columns, IReadOnlyList<AbsenceRow> Rows,
    string Notice = "")
{
    public bool HasRows => Rows.Count > 0;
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

    public AbsenceTable Table(bool bySubject)
    {
        var table = bySubject
            ? new AbsenceTable(SharedStrings.MarksSubject, AbsenceArchive.SubjectColumns, [])
            : new AbsenceTable(SharedStrings.AbsencesDate, AbsenceArchive.DailyColumns, []);
        if (Archive?.Snapshot is not { } snapshot) return table;
        if (!bySubject) return table with
        {
            Rows = snapshot.Days.Select(day =>
                new AbsenceRow(day.Date.ToString("d", LanguageSettings.Culture), day.Counters)).ToArray()
        };
        return snapshot.SubjectStatus switch
        {
            AbsenceSubjectStatus.NotPermitted => table with { Notice = SharedStrings.AbsencesSubjectPermission },
            AbsenceSubjectStatus.Unavailable => table with { Notice = SharedStrings.AbsencesSubjectUnavailable },
            _ => table with { Rows = snapshot.Subjects.Select(subject => new AbsenceRow(subject.Name, subject.Counters)).ToArray() }
        };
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
