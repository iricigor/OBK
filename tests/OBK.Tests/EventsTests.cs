using Microsoft.Data.Sqlite;
using OBK.Core;
using OBK.Core.Localization;
using System.Net;
using Xunit;

namespace OBK.Tests;

[Collection("Language")]
public sealed class EventsTests : IDisposable
{
    private const string School = "https://school.example";
    private const string Supported = """
        {"EnabledModules":[{"Module":"Marks","Rights":["ShowMarks"]},{"Module":"Events","Rights":["ShowEvents"]}]}
        """;
    private const string ClassTrip = """
        {"Id":"CLASS1","Title":"Fictional výlet","Description":"Meet at the gate.\r\nBring lunch.",
         "Times":[{"WholeDay":false,"StartTime":"2026-12-20T08:00:00+01:00","EndTime":"2026-12-20T12:30:00+01:00",
           "IntervalDate":"2026-12-20T00:00:00+01:00","IntervalStartTime":"2026-12-20T08:00:00+01:00","IntervalEndTime":"2026-12-20T12:30:00+01:00"}],
         "EventType":{"Id":"SA","Abbrev":"akce","Name":"Fictional school event"},
         "Classes":[{"Id":"C1","Abbrev":"1.A","Name":"1. A"},{"Id":"","Abbrev":" ()","Name":" ()"}],"ClassSets":[],
         "Teachers":[{"Id":"T1","Abbrev":"Nv","Name":"Novák Petr"},{"Id":"T2","Abbrev":"","Name":"Jane Doe"}],
         "TeacherSets":[{"Id":"T1","Abbrev":"Nv","Name":"Novák Petr"}],
         "Rooms":[{"Id":"R1","Abbrev":"1a","Name":""}],"RoomSets":[],"Students":[],"Note":null,
         "DateChanged":"2026-11-30T10:30:00+01:00"}
        """;
    private const string All = $$"""
        {"Events":[{{ClassTrip}},
         {"Id":"SCHOOL1","Title":"Fictional concert","Description":"",
          "Times":[{"WholeDay":true,"StartTime":"2026-12-22T00:00:00+01:00","EndTime":"2026-12-22T23:59:00+01:00",
            "IntervalDate":"2026-12-22T00:00:00+01:00","IntervalStartTime":null,"IntervalEndTime":null}],
          "EventType":{"Id":"SA","Abbrev":"akce","Name":"Fictional school event"},"Classes":[],"ClassSets":[],
          "Teachers":[],"TeacherSets":[],"Rooms":[],"RoomSets":[],"Students":[],"Note":null,"DateChanged":"2026-11-01T09:00:00+01:00"},
         {"Id":"OTHER1","Title":"Fictional workshop","Description":"For another class",
          "Times":[{"WholeDay":false,"StartTime":"2027-01-12T09:00:00+01:00","EndTime":"2027-01-12T10:00:00+01:00"},
            {"WholeDay":false,"StartTime":"2026-11-10T09:00:00+01:00","EndTime":"2026-11-10T10:00:00+01:00"},
            {"WholeDay":false,"StartTime":"2026-12-21T09:00:00+01:00","EndTime":"2026-12-21T10:00:00+01:00"}],
          "EventType":null,"Classes":[{"Id":"C9","Abbrev":"9.B","Name":"9. B"}],"Teachers":[],"Rooms":[],"Students":[]}]}
        """;
    private const string Mine = $$"""
        {"Events":[{{ClassTrip}},
         {"Id":"STUDENT1","Title":"Fictional choir rehearsal","Description":"",
          "Times":[{"WholeDay":false,"StartTime":"2026-12-23T14:00:00+01:00","EndTime":"2026-12-23T15:00:00+01:00"}],
          "Classes":[],"Teachers":[],"Rooms":[],"Note":"Bring a folder",
          "Students":[{"Id":"S1","Abbrev":"","Name":"Fictional Pupil One"},{"Id":"S2","Abbrev":"","Name":"Fictional Pupil Two"}]}]}
        """;
    private static readonly DateOnly Today = new(2026, 12, 18);
    private readonly string database = Path.Combine(Path.GetTempPath(), $"obk-events-{Guid.NewGuid():N}.sqlite3");

    [Fact]
    public async Task RefreshCombinesChildAndSchoolEventsWithoutStoringPupilsAndKeepsSnapshotOnFailures()
    {
        var store = new LocalStore(database);
        using var school = new SchoolHandler(Supported, path => (HttpStatusCode.OK, path.EndsWith("/my") ? Mine : All));
        await Refresh(store, school, School + "/", "alex");
        Assert.Equal(["/api/3/user", "/api/3/marks", "/api/3/events/my", "/api/3/events"], school.Paths);

        var archive = store.LoadEvents(School, "alex")!;
        Assert.Equal(EventRefreshStatus.Downloaded, archive.Status);
        var events = archive.Snapshot!.Events.ToDictionary(item => item.Id);
        Assert.Equal(["CLASS1", "SCHOOL1", "OTHER1", "STUDENT1"], archive.Snapshot.Events.Select(item => item.Id));
        Assert.Equal([true, false, false, true], archive.Snapshot.Events.Select(item => item.Concerns));
        var trip = events["CLASS1"];
        Assert.Equal("Meet at the gate.\nBring lunch.", trip.Description);
        Assert.Equal(["1. A"], trip.Classes);
        Assert.Equal(["Novák Petr", "Jane Doe"], trip.Teachers);
        Assert.Equal(["Nv", "JD"], trip.TeacherInitials);
        Assert.Equal(["1a"], trip.Rooms);
        Assert.Equal("Fictional school event", trip.Type);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 10, 30, 0, TimeSpan.FromHours(1)), trip.Changed);
        Assert.Equal(8, Assert.Single(trip.Times).Start.DateTime.Hour);
        Assert.Equal("", events["OTHER1"].Type);
        Assert.Equal<DateOnly>([new(2026, 11, 10), new(2026, 12, 21), new(2027, 1, 12)],
            events["OTHER1"].Times.Select(time => time.StartDate));
        Assert.True(Assert.Single(events["SCHOOL1"].Times).WholeDay);
        Assert.Equal("Bring a folder", events["STUDENT1"].Note);

        using (var connection = new SqliteConnection($"Data Source={database};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT snapshot FROM events WHERE url = 'https://school.example' AND username = 'alex'";
            var payload = Assert.IsType<byte[]>(command.ExecuteScalar());
            Assert.DoesNotContain("Fictional concert", System.Text.Encoding.UTF8.GetString(payload));
            var plain = System.Text.Encoding.UTF8.GetString(LocalStore.Unprotect(payload));
            Assert.Contains("Fictional concert", plain);
            Assert.DoesNotContain("Fictional Pupil", plain);
        }

        foreach (var (status, expected) in new[]
        {
            (HttpStatusCode.InternalServerError, EventRefreshStatus.Failed),
            (HttpStatusCode.Forbidden, EventRefreshStatus.Denied),
            (HttpStatusCode.NotFound, EventRefreshStatus.Unsupported)
        })
        {
            using var failing = new SchoolHandler(Supported, _ => (status, ""));
            await Refresh(store, failing, School, "alex");
            var retained = new LocalStore(database).LoadEvents(School, "alex")!;
            Assert.Equal(expected, retained.Status);
            Assert.Equal(archive.Snapshot.DownloadedAt, retained.Snapshot!.DownloadedAt);
            Assert.Equal(4, retained.Snapshot.Events.Count);
        }
        var child = Assert.Single(ChildEvents.Load(store, [new(School, "alex")]));
        Assert.Equal(SharedStrings.EventsUnsupported + " " + Localized.Format(SharedStrings.EventsShowingSnapshot,
            EventFormat.Timestamp(archive.Snapshot.DownloadedAt)), child.Status);
        Assert.Null(store.LoadEvents(School, "unseen"));
        Assert.Null(store.LoadEvents("https://other.example", "alex"));
    }

    [Theory]
    [InlineData("""[{"Name":42,"Abbrev":"AB"},{"Name":"Jane Doe","Abbrev":false},{"Name":[],"Abbrev":{}},null,42]""", "AB", "JD")]
    [InlineData("""[{"Id":"T1","Name":"Alex Smith","Abbrev":"AS"},{"Id":"T2","Name":"Alex Smith","Abbrev":"AX"},{"Id":"T1","Name":"Alex Smith","Abbrev":"AS"}]""", "AS", "AX")]
    [InlineData("""[{"Name":"Alex Smith","Abbrev":"AS"},{"Name":"Alex Smith","Abbrev":"AX"},{"Name":"Alex Smith","Abbrev":"AS"}]""", "AS", "AX")]
    public async Task TeacherSetsAreBestEffortAndPreserveDistinctOrganizers(string teachers, string first, string second)
    {
        var body = $$"""{"Events":[{"Id":"A","TeacherSets":{{teachers}}}]}""";
        var store = new LocalStore(database);
        using var school = new SchoolHandler(Supported, _ => (HttpStatusCode.OK, body));
        await Refresh(store, school, School, "alex");
        var archive = store.LoadEvents(School, "alex")!;
        Assert.Equal(EventRefreshStatus.Downloaded, archive.Status);
        Assert.Equal([first, second], Assert.Single(archive.Snapshot!.Events).TeacherInitials);
    }

    [Fact]
    public async Task DirectTeachersWithTheSameNameKeepDistinctIdsAndAbbreviations()
    {
        var body = """
            {"Events":[{"Id":"A","Teachers":[
              {"Id":"T1","Name":"Alex Smith","Abbrev":"AS"},
              {"Id":"T2","Name":"Alex Smith","Abbrev":"AX"},
              {"Name":"Alex Smith","Abbrev":"AY"},
              {"Name":"Alex Smith","Abbrev":"AZ"}],
              "TeacherSets":[{"Id":"T1","Name":"Alex Smith","Abbrev":"AS"}]}]}
            """;
        var store = new LocalStore(database);
        using var school = new SchoolHandler(Supported, _ => (HttpStatusCode.OK, body));
        await Refresh(store, school, School, "alex");
        Assert.Equal(["AS", "AX", "AY", "AZ"],
            Assert.Single(store.LoadEvents(School, "alex")!.Snapshot!.Events).TeacherInitials);
    }

    [Theory]
    [InlineData(1, 22)]
    [InlineData(-8, 24)]
    public void AllDayCalendarBoundariesUseLocalDatesAtUtcMidnight(int offsetHours, int endDay)
    {
        var offset = TimeSpan.FromHours(offsetHours);
        var time = new SchoolEventTime(true, new(2026, 12, 22, 0, 0, 0, offset),
            new(2026, 12, endDay, 23, 59, 0, offset));
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 0, 0, 0, TimeSpan.Zero), time.CalendarStart);
        Assert.Equal(new DateTimeOffset(2026, 12, endDay + 1, 0, 0, 0, TimeSpan.Zero), time.CalendarEnd);
        Assert.Equal(TimeSpan.Zero, time.CalendarStart.Offset);
        Assert.Equal(TimeSpan.Zero, time.CalendarEnd.Offset);
        var timed = time with { WholeDay = false };
        Assert.Equal(time.Start, timed.CalendarStart);
        Assert.Equal(time.End, timed.CalendarEnd);
        Assert.Equal(offset, timed.CalendarStart.Offset);
    }

    [Theory]
    [InlineData("nv")]
    [InlineData("JD")]
    public async Task AgendaSearchIncludesPublishedTeacherLabels(string search)
    {
        var store = new LocalStore(database);
        using var school = new SchoolHandler(Supported, path => (HttpStatusCode.OK, path.EndsWith("/my") ? Mine : All));
        await Refresh(store, school, School, "alex");
        var agenda = EventAgenda.Build(ChildEvents.Load(store, [new(School, "alex")]), false, false, search, Today);
        Assert.Equal("CLASS1", Assert.Single(agenda.Rows).Event.Id);
    }

    [Theory]
    [InlineData("""{"Events":null}""")]
    [InlineData("""{"Events":[{"Title":"No identifier"}]}""")]
    [InlineData("""{"Events":[{"Id":"A","Times":{}}]}""")]
    [InlineData("""{"Events":[{"Id":"A","Times":[{"WholeDay":false,"StartTime":"2026-02-30T08:00:00+01:00","EndTime":"2026-02-30T09:00:00+01:00"}]}]}""")]
    [InlineData("""{"Events":[{"Id":"A","Classes":[1]}]}""")]
    [InlineData("{")]
    public async Task UnusableResponseIsInvalidAndKeepsThePreviousSnapshot(string body)
    {
        var store = new LocalStore(database);
        using var good = new SchoolHandler(Supported, path => (HttpStatusCode.OK, path.EndsWith("/my") ? Mine : All));
        await Refresh(store, good, School, "child");
        using var invalid = new SchoolHandler(Supported, path => (HttpStatusCode.OK, path.EndsWith("/my") ? Mine : body));
        await Refresh(store, invalid, School, "child");
        var archive = store.LoadEvents(School, "child")!;
        Assert.Equal(EventRefreshStatus.Invalid, archive.Status);
        Assert.Equal(4, archive.Snapshot!.Events.Count);
    }

    [Fact]
    public async Task OnlyAnExplicitlyMissingModuleSkipsEventRequests()
    {
        var store = new LocalStore(database);
        using var noModule = new SchoolHandler("""{"EnabledModules":[{"Module":"Marks","Rights":["ShowMarks"]}]}""",
            _ => throw new InvalidOperationException("Events must not be requested."));
        await Refresh(store, noModule, School, "unsupported");
        Assert.Equal(EventRefreshStatus.Unsupported, store.LoadEvents(School, "unsupported")!.Status);
        Assert.Null(store.LoadEvents(School, "unsupported")!.Snapshot);

        using var unknown = new SchoolHandler("""{"SchoolOrganizationName":"Fictional school"}""",
            path => (HttpStatusCode.OK, """{"Events":[]}"""));
        await Refresh(store, unknown, School, "unknown", marksFail: true);
        Assert.Contains("/api/3/events", unknown.Paths);
        var empty = Assert.Single(ChildEvents.Load(store, [new(School, "unknown")]));
        Assert.Empty(empty.Status);
        Assert.Equal(SharedStrings.EventsNonePublished, EventAgenda.Build([empty], false, false, "", Today).EmptyText);
    }

    [Fact]
    public void AgendaStartsWithTheChildsUpcomingDatesAndOffersSchoolAndPastEvents()
    {
        var alex = Child("alex", "Alex", Snapshot(DateTimeOffset.UtcNow, Event("CLASS1", "Fictional výlet", true, Timed(20, 8)),
            Event("SCHOOL1", "Fictional concert", false, new SchoolEventTime(true, At(22, 0), At(22, 23, 59))),
            Event("OTHER1", "Fictional workshop", false, Timed(-20, 9), Timed(21, 9), Timed(43, 9)) with { Teachers = ["Novák Petr"] },
            Event("PAST1", "Fictional assembly", true, Timed(16, 10))));

        var mine = EventAgenda.Build([alex], allSchoolEvents: false, includePast: false, "", Today);
        Assert.Equal(["CLASS1"], mine.Rows.Select(row => row.Event.Id));
        Assert.All(mine.Rows, row => Assert.Empty(row.Owners));
        var month = new DateTime(2026, 12, 1).ToString(SharedStrings.DateGroupMonthFormat, LanguageSettings.Culture);
        Assert.Equal(month, Assert.Single(mine.Rows).Group);
        Assert.Equal(new DateTime(2026, 12, 20, 8, 0, 0).ToString("t", LanguageSettings.Culture) + "\u2013" +
            new DateTime(2026, 12, 20, 9, 30, 0).ToString("t", LanguageSettings.Culture), Assert.Single(mine.Rows).TimeText);

        var school = EventAgenda.Build([alex], allSchoolEvents: true, includePast: false, "", Today);
        Assert.Equal(["CLASS1", "OTHER1", "SCHOOL1", "OTHER1"], school.Rows.Select(row => row.Event.Id));
        Assert.Equal(["Alex"], school.Rows[0].Owners.Select(owner => owner.Name));
        Assert.Empty(school.Rows[1].Owners);
        Assert.Equal(SharedStrings.EventsAllDay, school.Rows[2].TimeText);
        var workshop = school.Rows[1];
        Assert.Equal(Localized.Format(SharedStrings.EventsOccurrence, 2, 3), workshop.OccurrenceText);
        Assert.Equal([false, true, false], workshop.Dates.Select(date => date.Selected));
        Assert.Empty(EventAgenda.Build([alex], true, false, "nonexistent", Today).Rows);
        Assert.Equal(SharedStrings.EventsNoMatches, EventAgenda.Build([alex], true, false, "nonexistent", Today).EmptyText);
        Assert.Equal(["OTHER1", "OTHER1"], EventAgenda.Build([alex], true, false, "novak", Today).Rows.Select(row => row.Event.Id));
        Assert.Equal(["CLASS1"], EventAgenda.Build([alex], false, false, "VYLET", Today).Rows.Select(row => row.Event.Id));

        var history = EventAgenda.Build([alex], allSchoolEvents: true, includePast: true, "", Today);
        Assert.Equal(["CLASS1", "OTHER1", "SCHOOL1", "OTHER1", "PAST1", "OTHER1"], history.Rows.Select(row => row.Event.Id));
        Assert.Equal([false, false, false, false, true, true], history.Rows.Select(row => row.IsPast));
        Assert.Equal(Localized.Format(SharedStrings.EventsPastGroup,
            new DateTime(2026, 11, 1).ToString(SharedStrings.DateGroupMonthFormat, LanguageSettings.Culture)), history.Rows[^1].Group);
        Assert.Equal(Localized.Format(SharedStrings.EventsPastGroup, month), history.Rows[^2].Group);
    }

    [Fact]
    public void AllChildrenMergeSameSchoolEventsOnceAndKeepOtherSchoolsSeparate()
    {
        var older = DateTimeOffset.UtcNow.AddDays(-1);
        var alex = Child("alex", "Alex", Snapshot(older, Event("CLASS1", "Fictional trip", true, Timed(20, 8)),
            Event("SCHOOL1", "Old concert title", false, Timed(22, 18))));
        var sam = Child("sam", "Sam", Snapshot(DateTimeOffset.UtcNow, Event("CLASS1", "Fictional trip", false, Timed(20, 8)),
            Event("SCHOOL1", "Fictional concert", true, Timed(22, 18))));
        var kim = Child("kim", "Kim", Snapshot(older, Event("CLASS1", "Other school's trip", true, Timed(20, 8))),
            "https://other.example");

        var mine = EventAgenda.Build([alex, sam, kim], allSchoolEvents: false, includePast: false, "", Today);
        Assert.Equal(["Fictional trip", "Other school's trip", "Fictional concert"], mine.Rows.Select(row => row.Title));
        Assert.Equal(["Alex"], mine.Rows[0].Owners.Select(owner => owner.Name));
        Assert.Equal(["Kim"], mine.Rows[1].Owners.Select(owner => owner.Name));
        Assert.Equal(["Sam"], mine.Rows[2].Owners.Select(owner => owner.Name));

        var all = EventAgenda.Build([alex, sam, kim], allSchoolEvents: true, includePast: false, "", Today);
        Assert.Equal(3, all.Rows.Count);
        Assert.Equal([("Alex", true), ("Sam", false)], all.Rows[0].Owners.Select(owner => (owner.Name, owner.Concerns)));
        Assert.Equal("Fictional concert", all.Rows[2].Title);
        Assert.Equal([("Alex", false), ("Sam", true)], all.Rows[2].Owners.Select(owner => (owner.Name, owner.Concerns)));
        Assert.Equal(Localized.Format(SharedStrings.EventsOwnerListed, "Alex"), all.Rows[2].Owners[0].AccessibleName);
        Assert.Contains(Localized.Format(SharedStrings.EventsOwnerConcerns, "Sam"), all.Rows[2].AccessibleName);
        Assert.Equal(older, all.DownloadedAt);
    }

    [Fact]
    public void GenericClassActivityUsesItsDescriptionAsTitleAndShowsTeacherInitials()
    {
        var activity = Event("ACTIVITY", "Akce třídy", true, Timed(20, 8)) with
        {
            Description = "Science fair\nBring a notebook.",
            Type = "Akce třídy",
            Teachers = ["Novák Petr"],
            TeacherInitials = ["Nv"]
        };
        var row = Assert.Single(EventAgenda.Build(
            [Child("alex", "Alex", Snapshot(DateTimeOffset.UtcNow, activity))],
            allSchoolEvents: false, includePast: false, "", Today).Rows);

        Assert.Equal("Science fair", row.Title);
        Assert.Equal("Bring a notebook.", row.Description);
        Assert.Equal(["Nv"], row.TeacherInitials);
        Assert.Equal("Nv", row.TeacherInitialsText);
        Assert.True(row.HasType);
        Assert.Contains("Akce třídy", row.AccessibleName);
        Assert.DoesNotContain(row.Fields, field => field.Label == SharedStrings.EventsType);

        var noDescription = activity with { Title = "Akce tridy", Description = "" };
        var untitled = Assert.Single(EventAgenda.Build(
            [Child("alex", "Alex", Snapshot(DateTimeOffset.UtcNow, noDescription))],
            allSchoolEvents: false, includePast: false, "", Today).Rows);
        Assert.Equal(SharedStrings.EventsUntitled, untitled.Title);

        var withoutAbbreviation = activity with { TeacherInitials = [] };
        var fallback = Assert.Single(EventAgenda.Build(
            [Child("alex", "Alex", Snapshot(DateTimeOffset.UtcNow, withoutAbbreviation))],
            allSchoolEvents: false, includePast: false, "", Today).Rows);
        Assert.Equal(["NP"], fallback.TeacherInitials);
    }

    [Fact]
    public void EmptyAgendasExplainMissingDataScopeAndPastEvents()
    {
        Assert.Equal(SharedStrings.EventsNoAccounts, EventAgenda.Build([], false, false, "", Today).EmptyText);
        var notDownloaded = new ChildEvents(new(School, "new"), "New", null);
        var missing = EventAgenda.Build([notDownloaded], false, false, "", Today);
        Assert.Equal("", missing.EmptyText);
        Assert.Equal([SharedStrings.EventsNotDownloaded], missing.Notices);

        var schoolOnly = Child("alex", "Alex", Snapshot(DateTimeOffset.UtcNow, Event("SCHOOL1", "Fictional concert", false, Timed(22, 18))));
        Assert.Equal(SharedStrings.EventsNoneForChild, EventAgenda.Build([schoolOnly], false, false, "", Today).EmptyText);
        var sibling = Child("sam", "Sam", Snapshot(DateTimeOffset.UtcNow));
        var siblings = EventAgenda.Build([schoolOnly, sibling], false, false, "", Today);
        Assert.Equal(SharedStrings.EventsNoneForChildren, siblings.EmptyText);
        Assert.Single(EventAgenda.Build([schoolOnly, sibling], true, false, "", Today).Rows);

        var past = Child("alex", "Alex", Snapshot(DateTimeOffset.UtcNow, Event("PAST1", "Fictional assembly", true, Timed(-2, 10))));
        Assert.Equal(SharedStrings.EventsNoUpcoming, EventAgenda.Build([past], false, false, "", Today).EmptyText);
        Assert.Single(EventAgenda.Build([past], false, true, "", Today).Rows);

        var failed = past with { Archive = past.Archive! with { Status = EventRefreshStatus.Failed } };
        var stale = EventAgenda.Build([failed, notDownloaded], false, true, "", Today);
        Assert.Equal(2, stale.Notices.Count);
        Assert.StartsWith(Localized.Format(SharedStrings.ErrorInContext, "Alex", SharedStrings.EventsFailed), stale.Notices[0]);
        Assert.Single(stale.Rows);
    }

    private static DateTimeOffset At(int day, int hour, int minute = 0) =>
        new DateTimeOffset(2026, 12, 1, hour, minute, 0, TimeSpan.FromHours(1)).AddDays(day - 1);

    private static SchoolEventTime Timed(int day, int hour) => new(false, At(day, hour), At(day, hour).AddMinutes(90));

    private static SchoolEvent Event(string id, string title, bool concerns, params SchoolEventTime[] times) =>
        new(id, title, "", times.OrderBy(time => time.Start).ToArray(), "", [], [], [], "", null, concerns);

    private static EventSnapshot Snapshot(DateTimeOffset downloaded, params SchoolEvent[] events) => new(downloaded, events);

    private static ChildEvents Child(string user, string name, EventSnapshot snapshot, string url = School) =>
        new(new(url, user, ChildName: name), name, new(EventRefreshStatus.Downloaded, snapshot));

    private static async Task Refresh(LocalStore store, SchoolHandler handler, string url, string username, bool marksFail = false)
    {
        using var client = new KomensClient(url, handler);
        var messages = false;
        var refresh = client.RefreshAccountAsync("fixture-token", store, username, () =>
        {
            messages = true;
            return Task.CompletedTask;
        });
        if (marksFail) await Assert.ThrowsAsync<ObkException>(() => refresh);
        else await refresh;
        Assert.True(messages);
    }

    public void Dispose() => File.Delete(database);

    private sealed class SchoolHandler(string capabilities, Func<string, (HttpStatusCode Status, string Body)> events)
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
                "/api/3/absence/student" => (HttpStatusCode.NotFound, ""),
                "/api/3/events" or "/api/3/events/my" => events(path),
                _ => throw new InvalidOperationException(path)
            };
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
        }
    }
}
