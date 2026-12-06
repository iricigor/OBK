using Microsoft.Data.Sqlite;
using OBK.Core;
using System.Net;
using System.Text;
using System.Text.Json;
using Xunit;

namespace OBK.Tests;

public sealed class MarksTests : IDisposable
{
    private const string Url = "https://school.example";
    private readonly string directory = Path.Combine(Path.GetTempPath(), "obk-marks-" + Guid.NewGuid().ToString("N"));
    private string Database => Path.Combine(directory, "marks.sqlite3");
    private LocalStore Store => new(Database);

    private static Mark Mark(string id = "m1", string grade = "3-") => new()
    {
        Id = id, SubjectId = "math", MarkText = grade,
        MarkDate = "2026-11-27T00:00:00+01:00", EditDate = "2026-11-27T14:30:00+01:00",
        Caption = "Fictional algebra assessment", Theme = "Equations", TeacherId = "teacher-1",
        Type = "W", TypeNote = "Short test", Weight = 3
    };

    private static MarksData Data(params Mark[] marks) => new()
    {
        Subjects =
        [
            new()
            {
                Subject = new() { Id = "math", Name = "Mathematics", Abbrev = "M" },
                Marks = marks.ToList(), AverageText = "2,86 ", SubjectNote = "Fictional subject note"
            }
        ]
    };

    private static object Capabilities(bool enabled = true) => new
    {
        EnabledModules = new[] { new { Module = "Marks", Rights = enabled ? new[] { "ShowMarks" } : Array.Empty<string>() } },
        SettingModules = new
        {
            Common = new
            {
                ActualSemester = new
                {
                    SemesterId = "1", From = "2026-09-01T00:00:00+02:00", To = "2027-01-31T23:59:59+01:00"
                }
            }
        }
    };

    private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
    };

    [Theory]
    [InlineData("73%", "100", true, "73%")]
    [InlineData("84,5 %", "100", true, "84,5 %")]
    [InlineData("85", "85/100", true, "85/100")]
    [InlineData("45", "45", true, "45")]
    [InlineData("73%", "", true, "73%")]
    [InlineData("45", null, true, "45")]
    [InlineData("45", "  ", true, "45")]
    [InlineData("2", "100", false, "2")]
    public void AssessmentDisplayPreservesSchoolPercentagesAndGenuinePoints(
        string markText, string? pointsText, bool isPoints, string expected)
    {
        var mark = Mark(grade: markText) with { IsPoints = isPoints, PointsText = pointsText, MaxPoints = 100 };
        var subject = Data(mark).Subjects[0] with { AverageText = "92,00 %" };
        var archive = new MarksArchive
        {
            Data = new() { Subjects = [subject] }, SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = []
        };
        var original = JsonSerializer.Serialize(archive);
        var entry = new MarksEntry(new(Url, "child"), subject, archive, mark);

        Assert.Equal(expected, entry.Value);
        Assert.Equal(expected, entry.ValueHint);
        Assert.Contains(expected, entry.AccessibleName);
        Assert.Equal("92,00 %", (entry with { Assessment = null }).Value);
        Assert.Equal(original, JsonSerializer.Serialize(archive));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task AccountRefreshAttemptsBothDataSetsAndKeepsSuccessfulSnapshots(bool marksFail, bool messagesFail)
    {
        var store = Store;
        store.SaveMarks(Url, "child", new(Data(Mark(grade: "3")), null));
        var old = Folders.Empty();
        Message Message(string id) => new()
        {
            Id = id, Title = "Fictional message", Text = "", SentDate = SchoolYear.Current().Start.ToString("O"), Attachments = []
        };
        old["received"].Add(Message("old"));
        store.SaveArchive(Url, "child", SchoolYear.Current(), "School", old);
        using var client = new KomensClient(Url, new Handler(Json(Capabilities()),
            marksFail ? new(HttpStatusCode.Forbidden) : Json(Data(Mark(grade: "1")))));
        var messagesAttempted = false;
        var refresh = client.RefreshAccountAsync("token", store, "child", () =>
        {
            messagesAttempted = true;
            if (messagesFail) throw new ObkException("Fictional message failure");
            var fresh = Folders.Empty();
            fresh["received"].Add(Message("new"));
            store.SaveArchive(Url, "child", SchoolYear.Current(), "School", fresh);
            return Task.CompletedTask;
        });
        if (marksFail || messagesFail)
        {
            var error = await Assert.ThrowsAsync<ObkException>(() => refresh);
            var causes = Assert.IsType<AggregateException>(error.InnerException);
            Assert.Equal((marksFail ? 1 : 0) + (messagesFail ? 1 : 0), causes.InnerExceptions.Count);
            if (messagesFail) Assert.Contains("Fictional message failure", error.Message);
        }
        else await refresh;
        Assert.True(messagesAttempted);
        Assert.Equal(marksFail ? "3" : "1", Assert.Single(Assert.Single(store.LoadMarks(Url, "child")!.Data.Subjects).Marks).MarkText);
        Assert.Equal(messagesFail ? "old" : "new",
            Assert.Single(store.LoadArchive(Url, "child", SchoolYear.Current())!.Folders["received"]).Id);
    }

    [Fact]
    public void CatalogFiltersOwnersSubjectsAndPointsWithoutCombiningAccountsOrInventingWeights()
    {
        var store = Store;
        var anna = new Login(Url, "anna", Password: "not-retained", ChildName: "Anna");
        var tomas = new Login(Url, "tomas", ChildName: "Tomáš");
        var points = Mark("points", "85") with
        {
            IsPoints = true, Weight = null, MaxPoints = 100, PointsText = "85/100",
            Caption = "Fictional listening test", MarkDate = "2026-11-26T00:00:00+01:00"
        };
        store.SaveMarks(Url, anna.Username, new(Data(Mark(), points), null));
        store.SaveMarks(Url, tomas.Username, new(Data(Mark()), null));
        var catalog = MarksCatalog.Read(store, [anna, tomas, new(Url, "missing")]);

        Assert.All(catalog.Accounts, account => Assert.Null(account.Owner.Password));
        Assert.Contains("missing", catalog.Notice);
        Assert.Equal(2, catalog.Subjects().Count);
        Assert.Single(catalog.Subjects("tomas"));
        var results = catalog.Recent();
        Assert.Equal(["m1", "m1", "points"], results.Select(entry => entry.Assessment!.Id));
        Assert.NotEqual(results[0].Key, results[1].Key);
        var match = Assert.Single(catalog.Recent("listening"));
        Assert.Equal("85/100", match.Value);
        Assert.DoesNotContain("3", MarksEntry.WeightText(match.Assessment!));
        Assert.Single(catalog.Subjects("85/100"));
        Assert.Equal("Anna · Mathematics", match.RowSubtitle);
        Assert.Equal([false, true, false], results.Select(entry => entry.IsAlternate));
        var singleChild = MarksCatalog.Read(store, [anna]);
        Assert.All(singleChild.Recent(), entry => Assert.False(entry.ShowOwner));
        Assert.Equal("Mathematics", Assert.Single(singleChild.Recent("listening")).RowSubtitle);
        Assert.DoesNotContain("Anna", Assert.Single(singleChild.Subjects()).RowSubtitle);
    }

    [Fact]
    public void AllMarksArrangesWithinDateSubjectAndSeparateChildGroupsAfterFiltering()
    {
        var store = Store;
        var first = new Login(Url, "first", ChildName: "Alex");
        var second = new Login(Url, "second", ChildName: "Alex");
        var older = Mark("old") with { Caption = "Álgebra", MarkDate = "2026-09-01T12:00:00Z" };
        var yesterday = Mark("yesterday") with { Caption = "Zebra", MarkDate = "2026-11-29T12:00:00Z" };
        var today = Mark("today") with { Caption = "Álgebra", MarkDate = "2026-11-30T12:00:00Z" };
        store.SaveMarks(Url, first.Username, new(Data(older, yesterday, today), null));
        store.SaveMarks(Url, second.Username, new(Data(today), null));
        var catalog = MarksCatalog.Read(store, [second, first]);
        var referenceDate = new DateTime(2026, 11, 30);

        Assert.Equal(4, catalog.AllMarks().Count);
        Assert.Equal(["today", "today", "yesterday", "old"], catalog.AllMarks().Select(entry => entry.Assessment!.Id));
        var titles = catalog.AllMarks(sort: MarksSort.Title);
        Assert.Equal(["today", "today", "old", "yesterday"], titles.Select(entry => entry.Assessment!.Id));
        Assert.Equal(titles.Select(entry => (entry.Key, entry.Assessment!.Id)),
            new MarksCatalog(catalog.Accounts.Reverse().ToArray()).AllMarks(sort: MarksSort.Title)
                .Select(entry => (entry.Key, entry.Assessment!.Id)));

        var dated = catalog.AllMarks(sort: MarksSort.Title, grouping: MarksGrouping.Date, today: referenceDate);
        Assert.Equal([2, 1, 1], dated.GroupBy(entry => entry.GroupKey).Select(group => group.Count()));
        Assert.Equal(["today", "today", "yesterday", "old"], dated.Select(entry => entry.Assessment!.Id));
        Assert.All(dated, entry => Assert.NotEmpty(entry.GroupLabel));
        var childGroups = catalog.AllMarks(grouping: MarksGrouping.Child).GroupBy(entry => entry.GroupKey).ToArray();
        Assert.Equal(2, childGroups.Length);
        Assert.All(childGroups, group => Assert.Single(group.Select(entry => entry.Owner.Username).Distinct()));
        Assert.All(childGroups, group => Assert.Equal("Alex", group.First().GroupLabel));
        Assert.Equal([false, true, false, false], catalog.AllMarks(grouping: MarksGrouping.Child).Select(entry => entry.IsAlternate));

        var matches = catalog.AllMarks("ALGEBRA", grouping: MarksGrouping.Subject);
        Assert.Equal(3, matches.Count);
        Assert.Single(matches.Select(entry => entry.GroupKey).Distinct());
        Assert.Contains(matches, entry => entry.Assessment!.Id == "old");
        Assert.Empty(catalog.AllMarks("unmatched", grouping: MarksGrouping.Date));
        Assert.All(MarksCatalog.Read(store, [first]).AllMarks(grouping: MarksGrouping.Child),
            entry => Assert.Empty(entry.GroupKey));

        var science = Data(Mark("science") with { SubjectId = "science", Caption = "A title" }).Subjects[0] with
        {
            Subject = new() { Id = "science", Name = "Science" }
        };
        store.SaveMarks(Url, first.Username, new(new MarksData { Subjects = [science, Data(older, today).Subjects[0]] }, null));
        catalog = MarksCatalog.Read(store, [first]);
        Assert.Equal(["today", "old", "science"], catalog.AllMarks(sort: MarksSort.Subject).Select(entry => entry.Assessment!.Id));
        Assert.Equal(["science", "today", "old"], catalog.AllMarks(sort: MarksSort.Title).Select(entry => entry.Assessment!.Id));
    }

    [Fact]
    public async Task ArrangementKeepsSelectionsAndSingleChildFallbackWithoutAcknowledgingMarks()
    {
        var store = Store;
        var first = new Login(Url, "first", ChildName: "First");
        var second = new Login(Url, "second", ChildName: "Second");
        store.SaveMarks(Url, first.Username, new(Data(Mark()), null));
        store.SaveMarks(Url, second.Username, new(Data(Mark()), null));
        store.SaveMarks(Url, first.Username, new(Data(Mark() with { Caption = "Changed assessment" }), null));
        var model = new OBK.App.MarksViewModel(store, _ => { }, () => Task.CompletedTask, () => true) { IsRecent = true };
        await model.LoadAsync([first, second]);
        model.SelectedEntry = model.Entries.Single(entry => entry.Owner.Username == first.Username);
        model.Sort = MarksSort.Title;
        model.Grouping = MarksGrouping.Child;
        Assert.Equal(2, model.EntriesView.Groups!.Count);
        Assert.Equal(first.Username, model.SelectedAssessment!.Owner.Username);
        Assert.Equal(1, MarksCatalog.Read(store, [first]).NewCount);
        model.Search = "changed";
        Assert.Single(model.Entries);
        Assert.Equal(1, MarksCatalog.Read(store, [first]).NewCount);
        model.Search = "";
        await model.LoadAsync([first]);
        Assert.Equal(MarksGrouping.None, model.Grouping);
        Assert.DoesNotContain(model.GroupOptions, option => option.Value == MarksGrouping.Child);
        await model.LoadAsync([first, second]);
        Assert.Equal(MarksGrouping.Child, model.Grouping);
        model.IsSubjects = true;
        Assert.Null(model.EntriesView.Groups);
        Assert.All(model.Entries, entry => Assert.True(entry.IsSubject));
    }

    [Fact]
    public async Task HeaderCountsAssessmentsInScopeRegardlessOfSearchAndTab()
    {
        var store = Store;
        var anna = new Login(Url, "anna", ChildName: "Anna");
        var tomas = new Login(Url, "tomas", ChildName: "Tomáš");
        store.SaveMarks(Url, anna.Username, new(Data(Mark(), Mark("m2")), null));
        store.SaveMarks(Url, tomas.Username, new(Data(Mark()), null));
        var model = new OBK.App.MarksViewModel(store, _ => { }, () => Task.CompletedTask, () => true);
        await model.LoadAsync([anna, tomas, new(Url, "missing")]);
        Assert.Equal(3, model.TotalCount);
        Assert.Contains("missing", model.Notice);
        Assert.DoesNotContain("Anna", model.CountText);
        Assert.DoesNotContain("Tomáš", model.CountText);
        var countText = model.CountText;
        model.Search = "no matching assessments";
        Assert.Empty(model.Entries);
        model.IsRecent = true;
        Assert.Empty(model.Entries);
        Assert.Equal(3, model.TotalCount);
        Assert.Equal(countText, model.CountText);
        await model.LoadAsync([anna]);
        Assert.Equal(2, model.TotalCount);
        Assert.NotEqual(countText, model.CountText);
        store.SaveMarks(Url, anna.Username, new(Data(), null));
        await model.LoadAsync([anna]);
        Assert.Equal(0, model.TotalCount);
        Assert.DoesNotContain("Anna", model.CountText);
        await model.LoadAsync([]);
        Assert.Equal(0, model.TotalCount);
        Assert.True(model.Empty);
    }

    [Fact]
    public async Task MarksUseAuthenticatedGetAndPreserveTextPointsAndSemester()
    {
        var points = Mark("points", "85") with { IsPoints = true, Weight = null, MaxPoints = 100, PointsText = "85/100" };
        var handler = new Handler(Json(Capabilities()), Json(Data(Mark(), points)));
        using var client = new KomensClient(Url, handler);

        var result = await client.FetchMarksAsync("sample-token");

        Assert.Equal(["/api/3/user", "/api/3/marks"], handler.Requests.Select(r => r.Path));
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("Bearer sample-token", request.Authorization);
        });
        var subject = Assert.Single(result.Data.Subjects);
        Assert.Equal("2,86 ", subject.AverageText);
        Assert.Equal("3-", subject.Marks[0].MarkText);
        Assert.Null(subject.Marks[1].Weight);
        Assert.True(subject.Marks[1].IsPoints);
        Assert.Equal("85/100", subject.Marks[1].PointsText);
        Assert.Equal("1", result.Semester!.SemesterId);
    }

    [Fact]
    public async Task MissingMarksRightDoesNotCallMarksOrReplaceOfflineData()
    {
        var store = Store;
        var original = store.SaveMarks(Url, "anna", new(Data(Mark()), null));
        var handler = new Handler(Json(Capabilities(enabled: false)));
        using var client = new KomensClient(Url, handler);

        await Assert.ThrowsAsync<ObkException>(() => client.RefreshMarksAsync("token", store, "anna"));

        Assert.Single(handler.Requests);
        Assert.Equal(original.SyncedAt, Store.LoadMarks(Url, "anna")!.SyncedAt);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"EnabledModules\":null}")]
    [InlineData("{\"EnabledModules\":[{\"Module\":\"Marks\",\"Rights\":[3]}]}")]
    [InlineData("{\"EnabledModules\":[{\"Module\":\"Marks\"}]}")]
    [InlineData("{\"EnabledModules\":[],\"SettingModules\":{\"Common\":{\"ActualSemester\":{\"SemesterId\":\"1\"}}}}")]
    public async Task MalformedCapabilitiesAreNotTreatedAsUnsupported(string body)
    {
        var handler = new Handler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        using var client = new KomensClient(Url, handler);
        await Assert.ThrowsAsync<ObkException>(() => client.FetchMarksAsync("token"));
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task AbsentSemesterDoesNotInventOneOrPreventMarksRetrieval()
    {
        using var client = new KomensClient(Url, new Handler(
            Json(new { EnabledModules = new[] { new { Module = "Marks", Rights = new[] { "ShowMarks" } } } }),
            Json(Data())));

        var result = await client.FetchMarksAsync("token");

        Assert.Null(result.Semester);
        Assert.Empty(Assert.Single(result.Data.Subjects).Marks);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Subjects\":null}")]
    [InlineData("{\"Subjects\":[null]}")]
    [InlineData("{\"Subjects\":[{\"Subject\":{\"Id\":\"math\",\"Name\":\"Mathematics\"},\"Marks\":null}]}")]
    [InlineData("{\"Subjects\":[{\"Subject\":{\"Id\":\"math\",\"Name\":\"Mathematics\"},\"Marks\":[{}]}]}")]
    public async Task MalformedMarksDoNotReplaceTheSnapshot(string body)
    {
        var store = Store;
        var original = store.SaveMarks(Url, "anna", new(Data(Mark()), null));
        using var client = new KomensClient(Url, new Handler(Json(Capabilities()),
            new(HttpStatusCode.OK) { Content = new StringContent(body) }));

        await Assert.ThrowsAsync<ObkException>(() => client.RefreshMarksAsync("token", store, "anna"));

        Assert.Equal(original.SyncedAt, Store.LoadMarks(Url, "anna")!.SyncedAt);
        Assert.Equal("3-", Assert.Single(Assert.Single(Store.LoadMarks(Url, "anna")!.Data.Subjects).Marks).MarkText);
    }

    [Fact]
    public void DuplicateOrMismatchedAssessmentsAndInvalidDatesAreRejectedBeforeSaving()
    {
        var store = Store;
        store.SaveMarks(Url, "anna", new(Data(Mark()), null));
        foreach (var invalid in new[]
        {
            Data(Mark(), Mark()),
            Data(Mark() with { SubjectId = "different" }),
            Data(Mark() with { MarkDate = "not a date" }),
            Data(Mark() with { EditDate = "not a date" }),
            Data(Mark() with { Weight = -1 }),
            Data(Mark() with { MaxPoints = -1 })
        })
            Assert.Throws<ObkException>(() => store.SaveMarks(Url, "anna", new(invalid, null)));

        Assert.Single(Assert.Single(Store.LoadMarks(Url, "anna")!.Data.Subjects).Marks);
    }

    [Fact]
    public async Task HttpFailureLeavesTheOriginalSnapshotReadable()
    {
        var store = Store;
        var original = store.SaveMarks(Url, "anna", new(Data(Mark()), null));
        using var client = new KomensClient(Url, new Handler(Json(Capabilities()),
            new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        await Assert.ThrowsAsync<ObkException>(() => client.RefreshMarksAsync("token", store, "anna"));

        Assert.Equal(original.SyncedAt, Store.LoadMarks(Url, "anna")!.SyncedAt);
    }

    [Fact]
    public void FirstSnapshotIsBaselineButAnEmptyBaselineStillDetectsLaterArrivals()
    {
        var store = Store;
        var first = store.SaveMarks(Url, "anna", new(Data(Mark()), null));
        Assert.False(first.IsNew(Mark()));
        store.SaveMarks(Url, "tomas", new(Data(), null));
        var later = store.SaveMarks(Url, "tomas", new(Data(Mark()), null));
        Assert.True(later.IsNew(Mark()));
        Assert.False(Store.LoadMarks(Url, "anna")!.IsNew(Mark()));
    }

    [Fact]
    public void NewAndEditedVersionsPersistAndStaleAcknowledgementIsRejected()
    {
        var store = Store;
        var original = Mark();
        store.SaveMarks(Url, "anna", new(Data(original), null));
        var edited = original with { MarkText = "2" };
        var arrived = Mark("m2", "1");
        var updated = store.SaveMarks(Url + "/", "anna", new(Data(edited, arrived), null));
        Assert.True(updated.IsNew(edited));
        Assert.True(updated.IsNew(arrived));
        Assert.Throws<ObkException>(() => store.AcknowledgeMark(Url, "anna", original.SubjectId, original.Id, original.Version));
        Assert.True(Store.LoadMarks(Url, "anna")!.IsNew(edited));

        store.AcknowledgeMark(Url + "/", "anna", edited.SubjectId, edited.Id, edited.Version);
        var reopened = Store.LoadMarks(Url, "anna")!;
        Assert.False(reopened.IsNew(edited));
        Assert.True(reopened.IsNew(arrived));
        var secondEdit = edited with { Caption = "Corrected description" };
        Assert.True(store.SaveMarks(Url, "anna", new(Data(secondEdit, arrived), null)).IsNew(secondEdit));
    }

    [Fact]
    public void ServerUnreadAndConfirmationChangesDoNotCreateLocalNewVersions()
    {
        var store = Store;
        var original = Mark() with
        {
            Extra = new() { ["IsNew"] = JsonSerializer.SerializeToElement(true) }
        };
        store.SaveMarks(Url, "anna", new(Data(original), null));
        var serverFlagsChanged = original with
        {
            Extra = new()
            {
                ["IsNew"] = JsonSerializer.SerializeToElement(false),
                ["MarkConfirmationState"] = JsonSerializer.SerializeToElement("Confirmed")
            }
        };

        var refreshed = store.SaveMarks(Url, "anna", new(Data(serverFlagsChanged), null));

        Assert.False(refreshed.IsNew(serverFlagsChanged));
    }

    [Fact]
    public void StoredPayloadIsEncryptedAndIsolatedBySchoolAndAccount()
    {
        var store = Store;
        store.SaveMarks(Url, "anna", new(Data(Mark()), null));
        store.SaveMarks(Url, "tomas", new(Data(Mark(grade: "1")), null));
        store.SaveMarks("https://other-school.example", "anna", new(Data(Mark(grade: "5")), null));
        Assert.Equal("3-", Store.LoadMarks(Url + "/", "anna")!.Data.Subjects[0].Marks[0].MarkText);
        Assert.Equal("1", Store.LoadMarks(Url, "tomas")!.Data.Subjects[0].Marks[0].MarkText);
        Assert.Equal("5", Store.LoadMarks("https://other-school.example", "anna")!.Data.Subjects[0].Marks[0].MarkText);
        Assert.Null(Store.LoadMarks(Url, "not-saved"));
        using var connection = new SqliteConnection($"Data Source={Database};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT snapshot FROM marks LIMIT 1";
        var payload = (byte[])command.ExecuteScalar()!;
        Assert.DoesNotContain("Fictional algebra assessment", Encoding.UTF8.GetString(payload));
        Assert.DoesNotContain("Fictional subject note", Encoding.UTF8.GetString(payload));
    }

    private sealed class Handler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> remaining = new(responses);
        public List<(string Path, HttpMethod Method, string? Authorization)> Requests { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.AbsolutePath, request.Method, request.Headers.Authorization?.ToString()));
            return Task.FromResult(remaining.Dequeue());
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }
}
