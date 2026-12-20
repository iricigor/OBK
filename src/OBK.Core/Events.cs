using OBK.Core.Localization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace OBK.Core;

public enum EventRefreshStatus { Downloaded, Unsupported, Denied, Invalid, Failed }

/// <summary>One date of a school event, in the school's local clock time.</summary>
public sealed record SchoolEventTime(bool WholeDay, DateTimeOffset Start, DateTimeOffset End)
{
    [JsonIgnore] public DateOnly StartDate => DateOnly.FromDateTime(Start.DateTime);
    [JsonIgnore] public DateOnly LastDate => DateOnly.FromDateTime((End > Start ? End : Start).DateTime);
    [JsonIgnore] public DateTimeOffset CalendarStart => WholeDay
        ? new(StartDate.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : Start;
    [JsonIgnore] public DateTimeOffset CalendarEnd => WholeDay
        ? new(LastDate.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) : End;
}

/// <summary>
/// A school event as published by the school. Student lists are deliberately not kept: they can name other pupils.
/// <see cref="Concerns"/> marks events returned for the child's own account by <c>/api/3/events/my</c>.
/// </summary>
public sealed record SchoolEvent(string Id, string Title, string Description, IReadOnlyList<SchoolEventTime> Times,
    string Type, IReadOnlyList<string> Classes, IReadOnlyList<string> Teachers, IReadOnlyList<string> Rooms,
    string Note, DateTimeOffset? Changed, bool Concerns)
{
    public IReadOnlyList<string> TeacherInitials { get; init; } = [];
}

public sealed record EventSnapshot(DateTimeOffset DownloadedAt, IReadOnlyList<SchoolEvent> Events);

public sealed record EventArchive(EventRefreshStatus Status, EventSnapshot? Snapshot)
{
    /// <summary>Combines all events visible to the account with the child's own events, once per event ID.</summary>
    internal static EventSnapshot Parse(JsonElement all, JsonElement concerning, DateTimeOffset downloadedAt)
    {
        var mine = Read(concerning);
        var ids = mine.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var events = new List<SchoolEvent>();
        foreach (var item in Read(all).Concat(mine))
            if (seen.Add(item.Id)) events.Add(item with { Concerns = ids.Contains(item.Id) });
        return new(downloadedAt, events);
    }

    private static List<SchoolEvent> Read(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Events", out var list) ||
            list.ValueKind != JsonValueKind.Array)
            throw Invalid();
        var events = new List<SchoolEvent>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) throw Invalid();
            var id = Text(item, "Id");
            if (string.IsNullOrWhiteSpace(id)) throw Invalid();
            if (!ids.Add(id)) continue;
            events.Add(new SchoolEvent(id, Text(item, "Title").Trim(), Lines(Text(item, "Description")), Times(item),
                Label(item, "EventType"), Labels(item, "Classes", "ClassSets"), Labels(item, "Teachers", "TeacherSets"),
                Labels(item, "Rooms", "RoomSets"), Lines(Text(item, "Note")), Changed(item), false)
            {
                TeacherInitials = TeacherInitials(item)
            });
        }
        return events;
    }

    private static string Text(JsonElement item, string name) =>
        !item.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null ? "" :
        value.ValueKind == JsonValueKind.String ? value.GetString()! : throw Invalid();

    private static string Lines(string text) => text.Replace("\r\n", "\n").Replace('\r', '\n').Trim();

    private static IReadOnlyList<SchoolEventTime> Times(JsonElement item)
    {
        if (!item.TryGetProperty("Times", out var list) || list.ValueKind == JsonValueKind.Null) return [];
        if (list.ValueKind != JsonValueKind.Array) throw Invalid();
        var times = new List<SchoolEventTime>();
        foreach (var time in list.EnumerateArray())
        {
            if (time.ValueKind != JsonValueKind.Object) throw Invalid();
            var wholeDay = time.TryGetProperty("WholeDay", out var flag) && flag.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False or JsonValueKind.Null => false,
                _ => throw Invalid()
            };
            times.Add(new(wholeDay, Stamp(time, "StartTime"), Stamp(time, "EndTime")));
        }
        return times.OrderBy(time => time.Start).ToArray();
    }

    private static DateTimeOffset Stamp(JsonElement time, string name) =>
        time.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String &&
        value.TryGetDateTimeOffset(out var stamp) ? stamp : throw Invalid();

    private static string Label(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return "";
        return value.ValueKind == JsonValueKind.Object ? Reference(value) : throw Invalid();
    }

    private static IReadOnlyList<string> Labels(JsonElement item, string name, string sets)
    {
        var labels = new List<string>();
        if (item.TryGetProperty(name, out var list) && list.ValueKind != JsonValueKind.Null)
        {
            if (list.ValueKind != JsonValueKind.Array) throw Invalid();
            foreach (var reference in list.EnumerateArray())
                labels.Add(reference.ValueKind == JsonValueKind.Object ? Reference(reference) : throw Invalid());
        }
        // Sets were empty in every observed response, so an unexpected shape is skipped rather than rejecting all events.
        if (item.TryGetProperty(sets, out var groups) && groups.ValueKind == JsonValueKind.Array)
            foreach (var reference in groups.EnumerateArray())
                if (reference.ValueKind == JsonValueKind.Object)
                    labels.Add(new[] { "Name", "Abbrev" }.Select(key => ReferenceText(reference, key))
                        .FirstOrDefault(Meaningful) ?? "");
        return labels.Where(Meaningful).Distinct(StringComparer.Ordinal).ToArray();
    }

    // Past-year references can come back as placeholders such as " ()", which are not shown.
    private static string Reference(JsonElement reference) =>
        new[] { Text(reference, "Name").Trim(), Text(reference, "Abbrev").Trim() }.FirstOrDefault(Meaningful) ?? "";

    private static string ReferenceText(JsonElement reference, string key) =>
        reference.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!.Trim() : "";

    private static IReadOnlyList<string> TeacherInitials(JsonElement item)
    {
        var results = new List<string>();
        var seen = new HashSet<(string Id, string Name, string Initials)>();
        void AddTeacher(JsonElement teacher)
        {
            var id = ReferenceText(teacher, "Id");
            var name = ReferenceText(teacher, "Name");
            var abbreviation = ReferenceText(teacher, "Abbrev");
            var initials = Meaningful(abbreviation) ? abbreviation : Initials(name);
            var identity = id.Length > 0 ? (id, "", "") : ("", name, initials);
            if (Meaningful(initials) && seen.Add(identity))
                results.Add(initials);
        }
        if (item.TryGetProperty("Teachers", out var list) && list.ValueKind != JsonValueKind.Null)
        {
            if (list.ValueKind != JsonValueKind.Array) throw Invalid();
            foreach (var teacher in list.EnumerateArray())
                if (teacher.ValueKind == JsonValueKind.Object) AddTeacher(teacher);
                else throw Invalid();
        }
        if (item.TryGetProperty("TeacherSets", out var groups) && groups.ValueKind == JsonValueKind.Array)
            foreach (var teacher in groups.EnumerateArray())
                if (teacher.ValueKind == JsonValueKind.Object) AddTeacher(teacher);
        return results;
    }

    private static string Initials(string name) => string.Concat(name.Split(
        [' ', ',', '.', '-', '\'', '’'], StringSplitOptions.RemoveEmptyEntries)
        .Where(part => part.Any(char.IsLetterOrDigit))
        .Select(part => part.First(char.IsLetterOrDigit)).Take(2));

    private static bool Meaningful(string text) => text.Any(char.IsLetterOrDigit);

    private static DateTimeOffset? Changed(JsonElement item) =>
        item.TryGetProperty("DateChanged", out var value) && value.ValueKind == JsonValueKind.String &&
        value.TryGetDateTimeOffset(out var changed) ? changed : null;

    private static JsonException Invalid() => new(SharedStrings.EventsInvalid);
}

public sealed record ChildEvents(Login Account, string Name, EventArchive? Archive, bool ArchiveUnreadable = false)
{
    /// <summary>Why this child's events are missing or stale; empty after a successful download.</summary>
    public string Status
    {
        get
        {
            if (ArchiveUnreadable) return SharedStrings.EventsCacheUnreadable;
            var problem = Archive?.Status switch
            {
                EventRefreshStatus.Downloaded => "",
                EventRefreshStatus.Unsupported => SharedStrings.EventsUnsupported,
                EventRefreshStatus.Denied => SharedStrings.EventsDenied,
                EventRefreshStatus.Invalid => SharedStrings.EventsInvalid,
                EventRefreshStatus.Failed => SharedStrings.EventsFailed,
                _ => SharedStrings.EventsNotDownloaded
            };
            return problem.Length > 0 && Archive?.Snapshot is { } snapshot
                ? problem + " " + Localized.Format(SharedStrings.EventsShowingSnapshot, EventFormat.Timestamp(snapshot.DownloadedAt))
                : problem;
        }
    }

    public static IReadOnlyList<ChildEvents> Load(LocalStore store, IReadOnlyList<Login> accounts)
    {
        var labels = AccountLabels.For(accounts);
        return accounts.Select((account, index) =>
        {
            try { return new ChildEvents(account, labels[index], store.LoadEvents(account.Url, account.Username)); }
            catch (ObkException) { return new ChildEvents(account, labels[index], null, ArchiveUnreadable: true); }
        }).ToArray();
    }
}

/// <summary>A child whose account lists an event; <see cref="Concerns"/> when the event is the child's own.</summary>
public sealed record EventOwner(Login Account, string Name, bool Concerns)
{
    public string AccessibleName =>
        Localized.Format(Concerns ? SharedStrings.EventsOwnerConcerns : SharedStrings.EventsOwnerListed, Name);
}

public sealed record EventField(string Label, string Value);

public sealed record EventDate(string Text, bool Selected);

/// <summary>One date of an event in the agenda. Events with several dates appear once per date.</summary>
public sealed record EventAgendaRow(string Key, SchoolEvent Event, SchoolEventTime? Time, int Occurrence,
    IReadOnlyList<EventOwner> Owners, string Group, bool IsPast)
{
    private string DescriptionTitle => Event.Description.Split('\n')
        .FirstOrDefault(line => !string.IsNullOrWhiteSpace(line))?.Trim() ?? "";
    private bool UsesDescriptionTitle => Event.Title.Length == 0 || MessageInsights.Fold(Event.Title) == "akce tridy";
    private int DescriptionTitleLine => Array.FindIndex(Event.Description.Split('\n'),
        line => !string.IsNullOrWhiteSpace(line));
    public string Title => UsesDescriptionTitle
        ? DescriptionTitle.Length > 0 ? DescriptionTitle : SharedStrings.EventsUntitled
        : Event.Title.Length > 0 ? Event.Title : SharedStrings.EventsUntitled;
    public string Description
    {
        get
        {
            if (!UsesDescriptionTitle || DescriptionTitleLine < 0) return Event.Description;
            return string.Join('\n', Event.Description.Split('\n').Skip(DescriptionTitleLine + 1)).Trim();
        }
    }
    public string DateText => Time is null ? SharedStrings.EventsUndated : EventFormat.Date(Time.Start);
    public string TimeText => Time is null ? "" : EventFormat.Span(Time);
    public string OccurrenceText => Event.Times.Count > 1
        ? Localized.Format(SharedStrings.EventsOccurrence, Occurrence + 1, Event.Times.Count) : "";
    public string Summary => string.Join(" \u00B7 ", new[] { TimeText, OccurrenceText }.Where(text => text.Length > 0));
    public bool HasOwners => Owners.Count > 0;
    public bool HasType => Event.Type.Length > 0;
    public bool HasDescription => Description.Length > 0;
    public IReadOnlyList<string> TeacherInitials => Event.TeacherInitials.Count > 0
        ? Event.TeacherInitials
        : Event.Teachers.Select(Initials).Where(value => value.Length > 0).ToArray();
    public string TeacherInitialsText => string.Join(", ", TeacherInitials);
    public bool Undated => Time is null;
    public IReadOnlyList<EventDate> Dates =>
        Event.Times.Select((time, index) => new EventDate(EventFormat.Line(time), index == Occurrence)).ToArray();
    public IReadOnlyList<EventField> Fields => new EventField[]
    {
        new(SharedStrings.EventsClasses, string.Join(", ", Event.Classes)),
        new(SharedStrings.EventsTeachers, string.Join(", ", Event.Teachers)),
        new(SharedStrings.EventsRooms, string.Join(", ", Event.Rooms)),
        new(SharedStrings.EventsNote, Event.Note),
        new(SharedStrings.EventsChanged, Event.Changed is { } changed ? EventFormat.Timestamp(changed) : "")
    }.Where(entry => entry.Value.Length > 0).ToArray();
    public string AccessibleName => string.Join(", ", new[] { DateText, TimeText, Title, OccurrenceText }
        .Concat(new[] { Event.Type }).Concat(TeacherInitials).Concat(Owners.Select(owner => owner.AccessibleName))
        .Where(text => text.Length > 0));

    internal string SearchText => MessageInsights.Fold(string.Join('\n', new[]
        {
            Title, Description, Event.Type, Event.Note, DateText, Time is null ? "" : MessageInsights.DateSearchText(Time.Start)
        }.Concat(Event.Classes).Concat(Event.Teachers).Concat(TeacherInitials).Concat(Event.Rooms)
        .Concat(Owners.Select(owner => owner.Name))));

    private static string Initials(string name) => string.Concat(name.Split(
        [' ', ',', '.', '-', '\'', '’'], StringSplitOptions.RemoveEmptyEntries)
        .Where(part => part.Any(char.IsLetterOrDigit))
        .Select(part => part.First(char.IsLetterOrDigit)).Take(2));
}

public sealed record EventAgenda(IReadOnlyList<EventAgendaRow> Rows, IReadOnlyList<string> Notices, string EmptyText,
    DateTimeOffset? DownloadedAt)
{
    public bool HasRows => Rows.Count > 0;

    /// <summary>
    /// Merges the children's snapshots into one agenda: an event listed for several children of the same school is shown
    /// once with each child. Upcoming dates come first in date order, then undated events, then past dates newest first.
    /// </summary>
    public static EventAgenda Build(IReadOnlyList<ChildEvents> children, bool allSchoolEvents, bool includePast,
        string search, DateOnly today)
    {
        var several = children.Count > 1;
        var notices = children.Where(child => child.Status.Length > 0)
            .Select(child => several ? Localized.Format(SharedStrings.ErrorInContext, child.Name, child.Status) : child.Status)
            .ToArray();
        var snapshots = children.Select(child => child.Archive?.Snapshot).OfType<EventSnapshot>().ToArray();
        var downloaded = snapshots.Length == 0 ? (DateTimeOffset?)null : snapshots.Min(snapshot => snapshot.DownloadedAt);
        var events = new Dictionary<(string Url, string Id), (SchoolEvent Event, DateTimeOffset DownloadedAt, List<EventOwner> Owners)>();
        foreach (var child in children)
        {
            if (child.Archive?.Snapshot is not { } snapshot) continue;
            var url = child.Account.Url.TrimEnd('/');
            foreach (var item in snapshot.Events.Where(item => allSchoolEvents || item.Concerns))
            {
                var owner = new EventOwner(child.Account, child.Name, item.Concerns);
                if (!events.TryGetValue((url, item.Id), out var entry))
                    events[(url, item.Id)] = (item, snapshot.DownloadedAt, [owner]);
                else
                {
                    entry.Owners.Add(owner);
                    if (snapshot.DownloadedAt > entry.DownloadedAt)
                        events[(url, item.Id)] = (item, snapshot.DownloadedAt, entry.Owners);
                }
            }
        }

        var rows = new List<EventAgendaRow>();
        foreach (var ((url, id), (item, _, owners)) in events)
        {
            IReadOnlyList<EventOwner> shown = several ? owners : allSchoolEvents ? owners.Where(owner => owner.Concerns).ToArray() : [];
            var key = url + "\n" + id;
            if (item.Times.Count == 0)
                rows.Add(new(key + "\n0", item, null, 0, shown, SharedStrings.EventsUndated, false));
            for (var index = 0; index < item.Times.Count; index++)
            {
                var time = item.Times[index];
                var past = time.LastDate < today;
                if (past && !includePast) continue;
                var month = new DateTime(time.StartDate.Year, time.StartDate.Month, 1)
                    .ToString(SharedStrings.DateGroupMonthFormat, LanguageSettings.Culture);
                rows.Add(new($"{key}\n{index}", item, time, index, shown,
                    past ? Localized.Format(SharedStrings.EventsPastGroup, month) : month, past));
            }
        }
        var terms = search.Trim();
        var matching = terms.Length == 0 ? rows : rows.Where(row => MessageInsights.Matches(row.SearchText, terms)).ToList();
        var titles = StringComparer.Create(LanguageSettings.Culture, ignoreCase: true);
        IEnumerable<EventAgendaRow> Dated(IEnumerable<EventAgendaRow> source, bool newest) =>
            (newest ? source.OrderByDescending(row => row.Time!.StartDate) : source.OrderBy(row => row.Time!.StartDate))
            .ThenBy(row => row.Time!.WholeDay ? 0 : 1).ThenBy(row => row.Time!.Start.DateTime.TimeOfDay)
            .ThenBy(row => row.Title, titles).ThenBy(row => row.Key, StringComparer.Ordinal);
        var ordered = Dated(matching.Where(row => row.Time is not null && !row.IsPast), newest: false)
            .Concat(matching.Where(row => row.Time is null).OrderBy(row => row.Title, titles).ThenBy(row => row.Key, StringComparer.Ordinal))
            .Concat(Dated(matching.Where(row => row.IsPast), newest: true)).ToArray();

        var empty = "";
        if (ordered.Length == 0)
        {
            if (children.Count == 0) empty = SharedStrings.EventsNoAccounts;
            else if (terms.Length > 0 && rows.Count > 0) empty = SharedStrings.EventsNoMatches;
            else if (snapshots.Length > 0)
            {
                var any = snapshots.Any(snapshot => snapshot.Events.Count > 0);
                empty = !any ? SharedStrings.EventsNonePublished :
                    !allSchoolEvents && !snapshots.Any(snapshot => snapshot.Events.Any(item => item.Concerns))
                        ? several ? SharedStrings.EventsNoneForChildren : SharedStrings.EventsNoneForChild
                        : SharedStrings.EventsNoUpcoming;
            }
        }
        return new(ordered, notices, empty, downloaded);
    }
}

public static class EventFormat
{
    public static string Date(DateTimeOffset value) =>
        value.DateTime.ToString("ddd ", LanguageSettings.Culture) + value.DateTime.ToString("d", LanguageSettings.Culture);

    private static string Clock(DateTimeOffset value) => value.DateTime.ToString("t", LanguageSettings.Culture);

    /// <summary>The time of day, or All day, keeping the school's clock time and naming a later end date.</summary>
    public static string Span(SchoolEventTime time)
    {
        var later = time.LastDate > time.StartDate;
        if (time.WholeDay) return later ? $"{SharedStrings.EventsAllDay} \u2013 {Date(time.End)}" : SharedStrings.EventsAllDay;
        if (later) return $"{Clock(time.Start)} \u2013 {Date(time.End)} {Clock(time.End)}";
        return time.End == time.Start ? Clock(time.Start) : $"{Clock(time.Start)}\u2013{Clock(time.End)}";
    }

    public static string Line(SchoolEventTime time) => $"{Date(time.Start)} \u00B7 {Span(time)}";

    public static string Timestamp(DateTimeOffset value) =>
        value.ToLocalTime().ToString(SharedStrings.DateLongFormat, LanguageSettings.Culture);
}
