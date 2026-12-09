using OBK.Core.Localization;
using System.Text.Json;

namespace OBK.Core;

public enum AbsenceRefreshStatus { Downloaded, Unsupported, Denied, Invalid, Failed }
public enum AbsenceSubjectStatus { Available, NotPermitted, Unavailable }
public enum AbsenceView { Overview, ByDay, BySubject }

public sealed record DailyAbsence(DateOnly Date, IReadOnlyDictionary<string, int> Counters);
public sealed record SubjectAbsence(string Name, IReadOnlyDictionary<string, int> Counters);
public sealed record AbsenceSnapshot(DateTimeOffset DownloadedAt, IReadOnlyList<DailyAbsence> Days,
    IReadOnlyList<SubjectAbsence> Subjects, AbsenceSubjectStatus SubjectStatus);
public sealed record AbsenceArchive(AbsenceRefreshStatus Status, AbsenceSnapshot? Snapshot)
{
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
                Counters(row, "Unsolved", "Ok", "Missed", "Late", "Soon", "School", "DistanceTeaching")));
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
                    Counters(row, "LessonsCount", "Base", "Late", "Soon", "School", "DistanceTeaching")));
            }
            if (canShowSubjects != false && (canShowSubjects == true || subjects.Count > 0))
                subjectStatus = AbsenceSubjectStatus.Available;
        }
        return new(downloadedAt, daily.OrderByDescending(day => day.Date).ToArray(),
            subjectStatus == AbsenceSubjectStatus.Available ? subjects : [], subjectStatus);
    }

    private static Dictionary<string, int> Counters(JsonElement row, params string[] names)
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

public sealed record AbsenceRow(string Title, string Details);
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
    public string Cache => Archive?.Snapshot is { } snapshot
        ? Localized.Format(Archive.Status == AbsenceRefreshStatus.Downloaded
            ? SharedStrings.AbsencesSavedCopy : SharedStrings.AbsencesStaleCopy, snapshot.DownloadedAt.ToLocalTime())
        : "";

    public IReadOnlyList<AbsenceRow> Rows(AbsenceView view)
    {
        if (Archive?.Snapshot is not { } snapshot) return [];
        var days = snapshot.Days.Count == 0 ? SharedStrings.AbsencesNoDays
            : Localized.Format(SharedStrings.AbsencesReportedRows, snapshot.Days.Count);
        var subjects = snapshot.SubjectStatus switch
        {
            AbsenceSubjectStatus.NotPermitted => SharedStrings.AbsencesSubjectPermission,
            AbsenceSubjectStatus.Unavailable => SharedStrings.AbsencesSubjectUnavailable,
            _ => snapshot.Subjects.Count == 0 ? SharedStrings.AbsencesNoSubjects
                : Localized.Format(SharedStrings.AbsencesReportedRows, snapshot.Subjects.Count)
        };
        return view switch
        {
            AbsenceView.ByDay when snapshot.Days.Count > 0 => snapshot.Days.Select(day =>
                new AbsenceRow(day.Date.ToString("D", LanguageSettings.Culture), Format(day.Counters))).ToArray(),
            AbsenceView.BySubject when snapshot.Subjects.Count > 0 => snapshot.Subjects.Select(subject =>
                new AbsenceRow(subject.Name, Format(subject.Counters))).ToArray(),
            AbsenceView.ByDay => [new(SharedStrings.AbsencesByDay, days)],
            AbsenceView.BySubject => [new(SharedStrings.AbsencesBySubject, subjects)],
            _ => [new(SharedStrings.AbsencesByDay, days), new(SharedStrings.AbsencesBySubject, subjects)]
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

    private static string Format(IReadOnlyDictionary<string, int> counters) => string.Join("  ·  ",
        counters.Select(pair => Localized.Format(SharedStrings.AbsencesCounter, pair.Key, pair.Value)));
}
