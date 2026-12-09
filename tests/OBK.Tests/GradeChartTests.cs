using OBK.Core;
using Xunit;

namespace OBK.Tests;

public sealed class GradeChartTests
{
    private static Mark Mark(string id, string text, int? weight, int day, bool points = false) => new()
    {
        Id = id, SubjectId = "math", MarkText = text, Weight = weight, IsPoints = points,
        MarkDate = $"2026-11-{day:00}T00:00:00+01:00", EditDate = $"2026-11-{day:00}T12:00:00+01:00"
    };

    private static SubjectMarks Subject(string average, params Mark[] marks) => new()
    {
        Subject = new() { Id = "math", Name = "Mathematics" }, Marks = marks.ToList(), AverageText = average
    };

    private static ChildGradeCharts ChildCharts(params SubjectMarks[] subjects) => new(new(
        new("https://school.example", "anna", ChildName: "Anna"),
        new() { Data = new() { Subjects = subjects.ToList() }, SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = [] },
        null), new());

    private static SubjectMarks OtherSubject(string id, string average, params Mark[] marks) => Subject(average, marks) with
    {
        Subject = new() { Id = id, Name = id },
        Marks = marks.Select(mark => mark with { SubjectId = id }).ToList()
    };

    [Fact]
    public void TimelineUsesSchoolPercentageLabelsWithoutChangingPointsRatios()
    {
        var percent = Mark("percent", "73%", null, 2, points: true) with { PointsText = "100", MaxPoints = 100 };
        var points = Mark("points", "85", null, 3, points: true) with { PointsText = "85/100", MaxPoints = 100 };
        var subject = Subject("2,00", percent, points, Mark("grade", "2", 1, 4));
        var layout = GradeChart.Timeline(GradeScale.For(subject)!, 600);

        Assert.Contains(layout.Shapes, shape => shape.Text == "73%");
        Assert.Contains(layout.Shapes, shape => shape.Text == "85/100");
        Assert.DoesNotContain(layout.Shapes, shape => shape.Text == "100");
        Assert.Equal("100", percent.PointsText);
        Assert.Equal("2,00", subject.AverageText);
    }

    [Fact]
    public void ChildHistoryWeightsSubjectsEquallyAndJoinsOnFirstAssessmentWithOnePointPerCalendarDay()
    {
        var charts = ChildCharts(
            Subject("2.50", Mark("same", "1", 3, 2), Mark("later", "3", 9, 4)) with { TemporaryMark = "1-" },
            OtherSubject("history", "5.00", Mark("same", "5", 1, 3), Mark("later", "5", 10, 4)));
        Assert.True(charts.History.Available);
        Assert.Equal([1m, 3m, 3.75m], charts.History.Points.Select(point => point.Average));
        Assert.Equal([2, 3, 4], charts.History.Points.Select(point => point.Date.Day));
        Assert.Equal("3.75*", charts.CalculatedValue);
        Assert.Null(charts.History.Target);
        Assert.False(charts.History.HasEstimates);
        Assert.All(charts.Bars!.Items, item =>
        {
            var original = charts.FindAssessment(item.Mark.Id)!;
            Assert.NotNull(original);
            Assert.Equal(original.Assessment!.MarkText, item.Mark.MarkText);
            Assert.Equal(original.Assessment.Weight, item.Mark.Weight);
        });
        Assert.Equal(4, charts.Bars.Items.Select(item => item.Mark.Id).Distinct().Count());
        var layout = GradeChart.Timeline(charts.Bars, 600);
        Assert.Equal(GradeChart.TimelineHeight, layout.Height);
        Assert.Contains(layout.Shapes, shape => shape.Text == "×10");
    }

    [Fact]
    public void ChildChartsReportIncompatibleUnvalidatedAndPartialSubjectsWithoutInventedConversions()
    {
        var charts = ChildCharts(
            Subject("", Mark("known", "2", 5, 2), Mark("text", "N", 1, 3), Mark("zero", "N", 0, 4),
                Mark("missing", "1", null, 5)),
            OtherSubject("percentage", "85 %", Mark("p", "85", 1, 2, true)),
            OtherSubject("other-scale", "6", Mark("o", "6", 1, 2)),
            OtherSubject("mismatch", "1.00", Mark("m", "5", 1, 2)),
            OtherSubject("no-average", "", Mark("n", "3", 1, 2)),
            OtherSubject("empty", ""));
        Assert.True(charts.History.Available);
        Assert.Equal(2, charts.History.OmittedCount);
        Assert.Equal(2.5m, Assert.Single(charts.History.Points).Average);
        Assert.Equal("Average history uses 2 of 6 subjects. Assessments skipped: 2.", charts.Coverage);
        Assert.Contains(charts.Period, charts.History.Explanation);
        Assert.Contains("no-average: " + OBK.Core.Localization.SharedStrings.MarksHistoryUnchecked, charts.Details);
        Assert.Contains("percentage:", charts.Details);
        Assert.Contains("mismatch:", charts.Details);
        Assert.Contains(GradeHistory.For(charts.Subjects.Single(entry => entry.Title == "mismatch").Subject).Explanation, charts.Details);
        Assert.DoesNotContain(charts.Bars!.Items, item => item.Mark.SubjectId is "percentage" or "other-scale" or "empty");
        Assert.Equal(4, charts.Bars.Items.Count(item => item.Mark.SubjectId == "math"));
        Assert.All(charts.History.Points, point => Assert.InRange(point.Average, 1, 5));
        Assert.Empty(charts.Subjects[0].Archive.Acknowledged);
    }

    [Fact]
    public void ChildChartsKeepOffsetDatesOverridesAndAccountsSeparate()
    {
        var subject = Subject("1.50", Mark("same", "1-", 2, 2) with
        {
            MarkDate = "2026-11-02T00:30:00+14:00"
        }, Mark("zero", "5", 0, 3));
        var owner = new Login("https://school.example", "anna", ChildName: "Same name");
        var other = owner with { Url = "https://other.example" };
        var archive = new MarksArchive
        {
            Data = new() { Subjects = [subject] }, SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = []
        };
        var first = new ChildGradeCharts(new(owner, archive, null), new());
        var second = new ChildGradeCharts(new(other, archive with
        {
            Data = new() { Subjects = [subject with { AverageText = "1.20" }] }
        }, null), new(Offset: 0.20m));
        Assert.Equal(1.5m, Assert.Single(first.History.Points).Average);
        Assert.Equal(1.2m, Assert.Single(second.History.Points).Average);
        Assert.Equal(2, first.History.Points[0].Date.Day);
        Assert.True(first.History.HasEstimates);
        Assert.Null(first.FindAssessment(second.Bars!.Items[0].Mark.Id));
        Assert.Null(second.FindAssessment(first.Bars!.Items[0].Mark.Id));
        var disabled = new ChildGradeCharts(new(owner, archive, null), GradeEstimation.Disabled);
        Assert.False(disabled.History.Available);
        Assert.Empty(disabled.History.Points);
        Assert.Null(disabled.Bars!.Items.Single(item => item.Mark.MarkText == "1-").Grade);
        Assert.False(disabled.Bars.HasEstimates);
        Assert.Equal("1-", archive.Data.Subjects[0].Marks[0].MarkText);
    }

    [Fact]
    public void ChildChartsWithoutArchivesExplainMissingData()
    {
        var charts = new ChildGradeCharts(new(new("https://school.example", "anna"), null, "Download failed"), new());
        Assert.Null(charts.Bars);
        Assert.False(charts.History.Available);
        Assert.Empty(charts.Subjects);
        Assert.Contains("Download failed", charts.History.Explanation);
    }

    [Theory]
    [InlineData("0.01", "1-", 1.01)]
    [InlineData("0,50", "1−", 1.50)]
    [InlineData("0.99", "4-", 4.99)]
    public void MinusGradesUseConfiguredOffsetWithinTheSupportedScale(string offset, string text, double expected)
    {
        var policy = new GradeEstimation(Offset: GradeEstimation.ParseOffset(offset));
        Assert.Equal((decimal)expected, GradeScale.Grade(Mark("a", text, 1, 2), policy));
        Assert.Null(GradeScale.Grade(Mark("a", text, 1, 2), GradeEstimation.Disabled));
        Assert.Null(GradeScale.Grade(Mark("a", text, 1, 2, points: true), policy));
        foreach (var unsupported in new[] { "5-", "2+", "1--", "1.5", "0-", "N" })
            Assert.Null(GradeScale.Grade(Mark("a", unsupported, 1, 2), policy));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1.00")]
    [InlineData("0.501")]
    [InlineData("-0.50")]
    [InlineData("NaN")]
    [InlineData("")]
    public void InvalidOffsetsAreRejected(string text) =>
        Assert.Throws<ObkException>(() => GradeEstimation.ParseOffset(text));

    [Fact]
    public void EstimatedValuesAgreeAcrossWeightedAveragesBarsHistoryAndChildSummaries()
    {
        var subject = Subject("1.38", Mark("a", "1", 1, 2), Mark("b", "1-", 3, 3), Mark("excluded", "N", 0, 4));
        var grades = GradeScale.For(subject)!;
        Assert.Equal(1.5m, grades.Items.Single(item => item.Mark.Id == "b").Grade);
        Assert.True(grades.HasEstimates);
        Assert.False(grades.Average.Calculated);
        Assert.Equal(1.38m, GradeScale.Calculate(subject));
        var history = GradeHistory.For(subject);
        Assert.True(history.Available);
        Assert.True(history.HasEstimates);
        Assert.Equal(1.375m, history.Points[^1].Average);
        Assert.Equal(0, history.OmittedCount);
        Assert.NotEmpty(history.Explanation);
        var timeline = GradeChart.Timeline(grades, 400);
        Assert.Contains(timeline.Shapes, shape => shape.Text == "1-*");
        Assert.Equal(1, grades.Items.Single(item => item.Mark.Id == "b").Band);
        var disabled = GradeHistory.For(subject, GradeEstimation.Disabled);
        Assert.True(disabled.Available);
        Assert.Equal(1, disabled.OmittedCount);
        Assert.Null(GradeScale.Calculate(subject, GradeEstimation.Disabled));
        Assert.Equal(GradeHistoryUnavailable.Mismatch,
            GradeHistory.For(subject, new(Offset: 0.60m)).Unavailable);

        var anna = new Login("https://school.example", "anna", ChildName: "Anna");
        var tom = new Login("https://school.example", "tom", ChildName: "Tom");
        var settings = new GradeEstimationSettings().WithPerChild(true, [anna, tom])
            .WithValue(tom, new(Offset: 0.20m));
        MarksArchive archive = new()
        {
            Data = new() { Subjects = [subject with { AverageText = "" }] },
            SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = []
        };
        var catalog = new MarksCatalog([new(anna, archive, null), new(tom, archive, null)], settings);
        Assert.Equal([1.38m, 1.15m], GradeScale.Overall(catalog).Select(overall => overall.Average!.Value));
        Assert.All(GradeScale.Overall(catalog), overall => Assert.True(overall.Average!.Calculated));
        Assert.Equal([1.38m, 1.15m], catalog.Subjects().Select(entry => entry.Grades!.Average.Value));
        var estimated = catalog.Subjects()[0].Assessments.Single(entry => entry.Assessment!.Id == "b");
        Assert.Equal("1-", estimated.Value);
        Assert.True(estimated.IsEstimated);
        Assert.Contains("1.50", estimated.ValueHint);
        Assert.Equal("1.38", subject.AverageText);
    }

    [Fact]
    public void ChildOverridesCopySharedSettingsPersistAndStayIsolatedWhenModeChanges()
    {
        var anna = new Login("https://school.example", "same", ChildName: "Anna");
        var otherSchool = anna with { Url = "https://other.example", ChildName = "Tom" };
        var defaults = new GradeEstimationSettings();
        Assert.True(defaults.Shared.Enabled);
        Assert.Equal(0.50m, defaults.Shared.Offset);
        Assert.False(defaults.PerChild);
        var settings = defaults.WithValue(null, new(Offset: 0.30m))
            .WithPerChild(true, [anna, otherSchool]).WithValue(anna, new(false, 0.70m));
        Assert.Equal(new GradeEstimation(false, 0.70m), settings.Resolve(anna with { ChildName = "Renamed" }));
        Assert.Equal(new GradeEstimation(Offset: 0.30m), settings.Resolve(otherSchool));
        settings = settings.WithPerChild(false, []).WithValue(null, new(Offset: 0.60m));
        Assert.Equal(0.60m, settings.Resolve(anna).Offset);
        var json = System.Text.Json.JsonSerializer.Serialize(settings);
        Assert.DoesNotContain("school.example", json);
        var restored = System.Text.Json.JsonSerializer.Deserialize<GradeEstimationSettings>(json)!;
        restored.Validate();
        restored = restored.WithPerChild(true, [anna, otherSchool]);
        Assert.False(restored.Resolve(anna).Enabled);
        Assert.Equal(0.70m, restored.Resolve(anna).Offset);
        Assert.Equal(0.30m, restored.Resolve(otherSchool).Offset);
        Assert.Throws<ObkException>(() => (restored with { Shared = new(Offset: 0.501m) }).Validate());
    }

    [Theory]
    [InlineData("1,50", 1)]
    [InlineData("2,50", 2)]
    [InlineData("2.51", 3)]
    [InlineData("4,50", 4)]
    [InlineData("5,00", 5)]
    public void BandsRoundHalfDown(string average, int band) =>
        Assert.Equal(band, GradeScale.Band(GradeScale.ParseAverage(average)!.Value));

    [Fact]
    public void MasterSwitchDisablesEveryChildWithoutDiscardingOverrides()
    {
        var anna = new Login("https://school.example", "anna", ChildName: "Anna");
        var tom = anna with { Username = "tom", ChildName = "Tom" };
        var settings = new GradeEstimationSettings().WithPerChild(true, [anna, tom])
            .WithValue(anna, new(Offset: 0.70m)).WithValue(tom, new(false, 0.20m));
        settings = settings.WithValue(null, settings.Shared with { Enabled = false });
        Assert.True(settings.PerChild);
        Assert.True(settings.Child(anna).Enabled);
        Assert.Equal(0.70m, settings.Child(anna).Offset);
        foreach (var owner in new[] { anna, tom, anna with { Username = "new" } })
        {
            Assert.False(settings.Resolve(owner).Enabled);
            var subject = Subject("", Mark("a", "1-", 3, 2));
            MarksArchive archive = new()
            {
                Data = new() { Subjects = [subject] }, SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = []
            };
            var catalog = new MarksCatalog([new(owner, archive, null)], settings);
            Assert.Null(GradeScale.Calculate(subject, settings.Resolve(owner)));
            Assert.False(GradeHistory.For(subject, settings.Resolve(owner)).Available);
            Assert.Null(catalog.Subjects()[0].Grades);
            Assert.Empty(GradeScale.Overall(catalog));
        }
        settings = settings.WithValue(null, settings.Shared with { Enabled = true });
        Assert.Equal(new GradeEstimation(true, 0.70m), settings.Resolve(anna));
        Assert.Equal(new GradeEstimation(false, 0.20m), settings.Resolve(tom));
        settings = settings.WithPerChild(false, []);
        Assert.Equal(settings.Shared, settings.Resolve(tom));
        Assert.Equal(new GradeEstimation(false, 0.20m), settings.Child(tom));
    }

    [Fact]
    public void ModifiedPointsAndTextualMarksStayTextOnlyWhileOtherScalesAreIneligible()
    {
        var grades = GradeScale.For(Subject("2,19 ", Mark("a", "2", 5, 2), Mark("b", "1-", null, 3),
            Mark("c", "85", null, 4, points: true), Mark("d", "N", 1, 5)), GradeEstimation.Disabled)!;

        Assert.Equal([2, null, null, null], grades.Items.Select(item => item.Grade));
        Assert.Null(GradeScale.For(Subject("2,00", Mark("a", "2", 5, 2), Mark("b", "6", 1, 3))));
        Assert.True(GradeScale.For(Subject("N", Mark("a", "2", 5, 2)))!.Average.Calculated);
        Assert.Null(GradeScale.For(Subject("5,50", Mark("a", "2", 5, 2))));
        Assert.Null(GradeScale.For(Subject("1,00", Mark("a", "1-", 5, 2)), GradeEstimation.Disabled));
    }

    [Fact]
    public void OverallAveragesEligibleSubjectsPerChildOnly()
    {
        var anna = new Login("https://school.example", "anna", ChildName: "Anna");
        var tom = new Login("https://school.example", "tom", ChildName: "Tom");
        MarksArchive Archive(params SubjectMarks[] subjects) => new()
        {
            Data = new() { Subjects = subjects.ToList() }, SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = []
        };
        var catalog = new MarksCatalog([
            new(anna, Archive(Subject("1,50", Mark("a", "1", 1, 2)) with { Subject = new() { Id = "m", Name = "M" } },
                Subject("2,25", Mark("b", "2", 1, 2)) with { Subject = new() { Id = "c", Name = "C" } },
                Subject("1,00", Mark("p", "90", null, 2, points: true)) with { Subject = new() { Id = "p", Name = "P" } }), null),
            new(tom, null, "offline")]);

        var overall = Assert.Single(GradeScale.Overall(catalog));
        Assert.Null(overall.Percent);
        var percents = new MarksCatalog([new(anna, Archive(
            Subject("80 %", Mark("a", "80", null, 2, points: true)) with { Subject = new() { Id = "e", Name = "E" } },
            Subject("90,50 %", Mark("b", "Z", 10, 2)) with { Subject = new() { Id = "s", Name = "S" } }), null)]);
        Assert.Equal(85.25m, Assert.Single(GradeScale.Overall(percents)).Percent!.Value);
        Assert.Equal(1.88m, overall.Average!.Value);
        Assert.False(overall.ShowOwner);
    }

    [Fact]
    public void PlacementKeepsDateOrderWithoutOverlapAndFitsManyBars()
    {
        var start = DateTimeOffset.Parse("2026-10-01T00:00:00+02:00");
        var dates = new[] { 0, 20, 21, 21, 22, 60 }.Select(day => start.AddDays(day)).ToArray();
        var centers = GradeChart.Place(dates, 300, 20, 6);
        Assert.All(centers.Zip(centers.Skip(1)), pair => Assert.True(pair.Second - pair.First >= 26 - 1e-9));
        Assert.InRange(centers[0], 10, 290);
        Assert.InRange(centers[^1], 10, 290);

        var many = Enumerable.Range(0, 60).Select(day => start.AddDays(day / 3)).ToArray();
        var dense = GradeChart.Place(many, 300, 3, 2);
        Assert.All(dense, x => Assert.InRange(x, 1.5, 298.5));
        Assert.All(dense.Zip(dense.Skip(1)), pair => Assert.True(pair.Second > pair.First));
    }

    [Theory]
    [InlineData("1.50", 1)]
    [InlineData("1.51", 2)]
    [InlineData("2.50", 2)]
    [InlineData("2.51", 3)]
    [InlineData("3.50", 3)]
    [InlineData("3.51", 4)]
    [InlineData("4.50", 4)]
    [InlineData("4.51", 5)]
    public void SemesterEndRoundsEachSubjectHalfDown(string average, int expected)
    {
        var owner = new Login("https://school.example", "anna");
        var archive = new MarksArchive
        {
            Data = new() { Subjects = [Subject(average, Mark("a", "1", 1, 2))] },
            SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = []
        };
        var catalog = new MarksCatalog([new(owner, archive, null)]);
        var result = Assert.Single(GradeScale.Overall(catalog, roundSubjectAverages: true));
        Assert.Equal(expected, result.Average!.Value);
        Assert.True(result.SemesterEndEstimate);
        Assert.False(result.Average.Calculated);
    }

    [Fact]
    public void SemesterEndUsesSameEligibleSourcesPerChildWithoutChangingPercentages()
    {
        SubjectMarks Entry(string id, string average, params Mark[] marks) =>
            Subject(average, marks) with { Subject = new() { Id = id, Name = id } };
        MarksArchive Archive(params SubjectMarks[] subjects) => new()
        {
            Data = new() { Subjects = subjects.ToList() },
            SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = []
        };
        var first = Archive(
            Entry("math", "1.42", Mark("a", "1", 1, 2)),
            Entry("science", "2.18", Mark("b", "2", 10, 2)),
            Entry("english", "1.20", Mark("c", "1", 1, 2)),
            Entry("points", "80 %", Mark("p", "80", null, 2, points: true)),
            Entry("missing", "-", Mark("u", "N", 1, 2)),
            Entry("other-scale", "2", Mark("o", "6", 1, 2)));
        var second = Archive(Entry("calculated", "", Mark("d", "3-", 1, 2)));
        var catalog = new MarksCatalog([
            new(new("https://school.example", "anna"), first, null),
            new(new("https://school.example", "tom"), second, null),
            new(new("https://school.example", "offline"), null, "offline")]);
        var original = System.Text.Json.JsonSerializer.Serialize(first);
        var current = GradeScale.Overall(catalog);
        var rounded = GradeScale.Overall(catalog, roundSubjectAverages: true);
        Assert.Equal([1.60m, 3.50m], current.Where(row => row.Average is not null).Select(row => row.Average!.Value));
        Assert.Equal([1.33m, 3m], rounded.Where(row => row.Average is not null).Select(row => row.Average!.Value));
        Assert.Equal(current.Single(row => row.Percent is not null), rounded.Single(row => row.Percent is not null));
        Assert.All(rounded, row => Assert.True(row.ShowOwner));
        Assert.True(rounded.Last().Average!.Calculated);
        Assert.Contains(OBK.Core.Localization.SharedStrings.MarksSemesterEndEstimate, rounded[0].Text);
        Assert.Contains(OBK.Core.Localization.SharedStrings.MarksCurrentAverage, current[0].Text);
        Assert.Equal(original, System.Text.Json.JsonSerializer.Serialize(first));
        var disabled = new MarksCatalog(catalog.Accounts,
            new GradeEstimationSettings { Shared = GradeEstimation.Disabled });
        Assert.Equal(2, GradeScale.Overall(disabled, roundSubjectAverages: true).Count);
        Assert.Empty(GradeScale.Overall(new MarksCatalog([]), roundSubjectAverages: true));
        Assert.Empty(GradeScale.Overall(new MarksCatalog([new(new("https://school.example", "empty"),
            Archive(Entry("text", "-", Mark("x", "N", 1, 2))), null)]), roundSubjectAverages: true));
    }

    [Theory]
    [InlineData("2.80", "3")]
    [InlineData("1.50", "1")]
    [InlineData("1.51", "2")]
    public void RoundedSubjectPresentationKeepsOriginalAverageAndAssessmentValues(string average, string rounded)
    {
        var subject = Subject(average, Mark("a", "2", 1, 2));
        var archive = new MarksArchive
        {
            Data = new() { Subjects = [subject] }, SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = []
        };
        var entry = new MarksEntry(new("https://school.example", "anna"), subject, archive);
        Assert.True(entry.CanShowRoundedValue);
        Assert.Equal(rounded, entry.RoundedValue);
        Assert.Equal(average, entry.Value);
        Assert.Contains(average, entry.RoundedValueHint);
        Assert.Contains(rounded, entry.RoundedValueHint);
        Assert.Contains(entry.RoundedValueHint, entry.RoundedAccessibleName);
        var assessment = Assert.Single(entry.Assessments);
        Assert.False(assessment.CanShowRoundedValue);
        Assert.Equal("", assessment.RoundedValue);
        Assert.Equal("2", assessment.Value);
        Assert.Equal(assessment.AccessibleName, assessment.RoundedAccessibleName);
        foreach (var excluded in new[]
        {
            Subject("80 %", Mark("p", "80", null, 2, points: true)),
            Subject("-", Mark("u", "N", 1, 2)),
            Subject("2.80", Mark("o", "6", 1, 2))
        })
        {
            var unsupported = entry with { Subject = excluded };
            Assert.False(unsupported.CanShowRoundedValue);
            Assert.Equal("", unsupported.RoundedValue);
            Assert.Equal(unsupported.AccessibleName, unsupported.RoundedAccessibleName);
        }
    }

    [Fact]
    public void MissingSchoolAverageIsCalculatedOnlyFromUnmodifiedWeightedGrades()
    {
        var grades = GradeScale.For(Subject(" - ", Mark("a", "1", 2, 2), Mark("b", "3", 1, 3), Mark("z", "5", 0, 4)))!;
        Assert.Equal(1.67m, grades.Average.Value);
        Assert.True(grades.Average.Calculated);
        var entry = new MarksEntry(new("https://school.example", "anna"), Subject(" - ", Mark("a", "1", 2, 2), Mark("b", "3", 1, 3)),
            new() { Data = new() { Subjects = [] }, SyncedAt = "2026-11-29T00:00:00+01:00", Acknowledged = [] });
        Assert.EndsWith("*", entry.Value);
        Assert.True(entry.IsCalculated);

        Assert.Null(GradeScale.For(Subject("", Mark("a", "1", 2, 2), Mark("b", "1-", 1, 3)), GradeEstimation.Disabled));
        Assert.Null(GradeScale.For(Subject("", Mark("a", "1", 2, 2), Mark("b", "2", null, 3))));
        Assert.Null(GradeScale.For(Subject("", Mark("a", "1", 0, 2))));
        Assert.False(GradeScale.For(Subject("2,00", Mark("a", "1", 2, 2)))!.Average.Calculated);
    }

    [Fact]
    public void PercentSubjectsUseSchoolValueOrSumOfPointsOnlyWhenComplete()
    {
        Mark P(string id, string text, decimal max, string? pointsText = null) =>
            Mark(id, text, null, 2, points: true) with { MaxPoints = max, PointsText = pointsText };

        var school = GradeScale.Percent(Subject("91,50 %", P("a", "100", 100)))!;
        Assert.Equal(91.5m, school.Value);
        Assert.False(school.Calculated);
        var calculated = GradeScale.Percent(Subject("", P("a", "45", 50), P("b", "0", 0, "30/50")))!;
        Assert.Equal(75m, calculated.Value);
        Assert.True(calculated.Calculated);
        Assert.Null(GradeScale.Percent(Subject("", P("a", "45", 0))));
        Assert.Null(GradeScale.Percent(Subject("", P("a", "60", 50))));
        Assert.Null(GradeScale.Percent(Subject("2,00", Mark("a", "2", 1, 2))));
        Assert.Null(GradeScale.For(Subject("91,50 %", P("a", "100", 100))));
        Assert.Equal(83m, GradeScale.Percent(Subject("83,00 %", P("a", "100", 100), Mark("z", "Z", 10, 3)))!.Value);
        Assert.Null(GradeScale.Percent(Subject("", P("a", "100", 100), Mark("z", "Z", 10, 3))));

        var gauge = GradeChart.PercentGauge(school, 400);
        Assert.Single(gauge.Shapes, shape => shape.Ink == ChartInk.Gradient);
        Assert.Equal(34, Assert.Single(gauge.Shapes, shape => shape.Kind == ChartShapeKind.Line).X, 3);
        Assert.DoesNotContain(gauge.Shapes, shape => shape.Text is "1" or "5");
    }

    [Fact]
    public void PercentageHistoryUsesCumulativePointsNotMeanPercentagesOrWeightsAndGroupsLocalDates()
    {
        var first = Mark("first", "50%", 0, 2, true) with
        {
            PointsText = "1/2", MarkDate = "2026-11-02T00:30:00+14:00"
        };
        var second = Mark("second", "90%", 100, 3, true) with { PointsText = "9", MaxPoints = 10 };
        var third = Mark("third", "1", null, 3, true) with { MaxPoints = 8, EditDate = "2026-12-01T00:00:00Z" };
        var subject = Subject("55,00 %", third, second, first);
        var history = GradeHistory.For(subject);
        Assert.True(history.Available);
        Assert.True(history.IsPercent);
        Assert.False(history.Unchecked);
        Assert.Equal([2, 3], history.Points.Select(point => point.Date.Day));
        Assert.Equal([50m, 55m], history.Points.Select(point => point.Average));
        Assert.Equal([50m, 90m, 12.5m], SubjectPercentages.For(subject)!.Items.Select(item => item.Percent!.Value));
        Assert.Contains("55.00 %", history.AccessibleName);
        Assert.Null(history.Target);
        Assert.DoesNotContain("1–5", history.Explanation);
        Assert.Equal("55,00 %", subject.AverageText);
        Assert.Equal("1/2", first.PointsText);
        Assert.Null(ChildCharts(subject).Bars);
        Assert.False(ChildCharts(subject).History.Available);
    }

    [Theory]
    [InlineData("83.33%", true)]
    [InlineData("83,3 %", true)]
    [InlineData("83.34 %", false)]
    [InlineData("83.3333 %", true)]
    [InlineData("83.3334 %", false)]
    [InlineData("", true)]
    public void PercentageHistoryChecksDisplayedSchoolPrecisionAndLabelsUncheckedResults(string average, bool available)
    {
        var subject = Subject(average,
            Mark("a", "1", null, 2, true) with { MaxPoints = 2 },
            Mark("b", "9", null, 3, true) with { MaxPoints = 10 });
        var history = GradeHistory.For(subject);
        Assert.Equal(available, history.Available);
        Assert.Equal(string.IsNullOrEmpty(average), history.Unchecked);
        if (available)
        {
            Assert.Equal(10m / 12 * 100, history.Points[^1].Average);
            Assert.Equal(history.Points, GradeHistory.For(subject with { Marks = subject.Marks.AsEnumerable().Reverse().ToList() }).Points);
        }
        else
        {
            Assert.Equal(GradeHistoryUnavailable.Mismatch, history.Unavailable);
            Assert.Empty(history.Points);
        }
    }

    [Theory]
    [InlineData("2")]
    [InlineData("1-")]
    [InlineData("1−")]
    [InlineData("6")]
    public void PercentageChartsRejectMixedNumericGradesWithoutChangingTheGauge(string numericGrade)
    {
        var subject = Subject("80 %", Mark("p", "80%", null, 2, true) with { PointsText = "8/10" },
            Mark("grade", numericGrade, 1, 3));
        Assert.Null(SubjectPercentages.For(subject));
        var history = GradeHistory.For(subject);
        Assert.Equal(GradeHistoryUnavailable.MixedScale, history.Unavailable);
        Assert.Contains(OBK.Core.Localization.SharedStrings.MarksPercentMixedScale, history.Explanation);
        Assert.Equal(80m, GradeScale.Percent(subject)!.Value);
        Assert.Equal(2, subject.Marks.Count);
    }

    [Fact]
    public void PercentageBarsKeepStatusesUnknownAndRespectSchoolPercentageLabels()
    {
        var percent = Mark("p", "73%", null, 2, true) with { PointsText = "100", MaxPoints = 100 };
        var status = Mark("status", "S", 3, 3);
        var subject = Subject("73%", percent, status);
        var percentages = SubjectPercentages.For(subject)!;
        Assert.Equal(73m, percentages.Items[0].Percent);
        Assert.Null(percentages.Items[1].Percent);
        Assert.NotNull(SubjectPercentages.For(subject with { AverageText = "" }));
        Assert.Contains("73%", percentages.AccessibleName);
        Assert.Contains("S", percentages.AccessibleName);
        var layout = GradeChart.PercentTimeline(percentages, 600, "status", "p");
        Assert.Equal(2, layout.Bars.Count);
        Assert.Contains(layout.Shapes, shape => shape.Hatched && shape.Ink == ChartInk.Unknown);
        Assert.Contains(layout.Shapes, shape => shape.Ink == ChartInk.Selection);
        Assert.Contains(layout.Shapes, shape => shape.Ink == ChartInk.Hover);
        Assert.Equal("status", layout.Hit(layout.Bars[1].X + layout.Bars[1].Width / 2));
        Assert.Contains(layout.Shapes, shape => shape.Text == "73%");
        Assert.Equal(GradeHistoryUnavailable.MissingPoints, GradeHistory.For(subject).Unavailable);
    }

    [Theory]
    [InlineData("80%", null, 0)]
    [InlineData("8", null, 0)]
    [InlineData("11", null, 10)]
    [InlineData("-1", null, 10)]
    [InlineData("8", "8/0", 0)]
    public void PercentageHistoryExplainsMissingOrInvalidPointsWithoutGuessingContributions(string text, string? points, int max)
    {
        var subject = Subject("80%", Mark("p", text, null, 2, true) with { PointsText = points, MaxPoints = max });
        var history = GradeHistory.For(subject);
        Assert.False(history.Available);
        Assert.Equal(GradeHistoryUnavailable.MissingPoints, history.Unavailable);
        Assert.Empty(history.Points);
        Assert.Contains(OBK.Core.Localization.SharedStrings.MarksPercentMissingPoints, history.Explanation);
        Assert.NotNull(SubjectPercentages.For(subject));
    }

    [Fact]
    public void PercentageLayoutsUseFixedScaleAndPaletteWithHigherResultsAtTheTop()
    {
        var subject = Subject("50%",
            Mark("zero", "0%", null, 2, true) with { PointsText = "0/10" },
            Mark("half", "50%", null, 3, true) with { PointsText = "5/10" },
            Mark("full", "100%", null, 4, true) with { PointsText = "10/10" });
        var bars = GradeChart.PercentTimeline(SubjectPercentages.For(subject)!, 600);
        var rectangles = bars.Shapes.Where(shape => shape.Ink == ChartInk.GradeValue).ToArray();
        Assert.Equal([2d, 28d, 56d], rectangles.Select(shape => shape.Height));
        Assert.Equal([5m, 3m, 1m], rectangles.Select(shape => shape.GradeValue));
        Assert.Equal(GradeChart.TimelineHeight, bars.Height);
        Assert.All(new[] { 0d, 44d }, width => Assert.Empty(GradeChart.PercentTimeline(SubjectPercentages.For(subject)!, width).Shapes));
        Assert.Empty(GradeChart.PercentTimeline(new([]), 600).Shapes);
        var history = new GradeHistory([new(new(2026, 11, 2), 0), new(new(2026, 11, 3), 100)],
            GradeHistoryUnavailable.None) { IsPercent = true };
        var graph = GradeChart.History(history, 600);
        var dots = graph.Shapes.Where(shape => shape.Ink == ChartInk.GradeValue).ToArray();
        Assert.Equal([81d, 11d], dots.Select(shape => shape.Y));
        Assert.Equal([5m, 1m], dots.Select(shape => shape.GradeValue));
        var line = Assert.Single(graph.Shapes, shape => shape.Ink == ChartInk.Gradient);
        Assert.Equal(14, line.GradientTop);
        Assert.Equal(70, line.GradientHeight);
        Assert.Contains(graph.Shapes, shape => shape.Text == "0 %");
        Assert.Contains(graph.Shapes, shape => shape.Text == "100 %");
        Assert.Contains(graph.Shapes, shape => shape.Text == "100.00 %");
        Assert.Empty(graph.Bars);
    }

    [Fact]
    public void HistoryGroupsAssessmentDatesExcludesZeroWeightsAndRetainsRawAverages()
    {
        var subject = Subject("1,44", Mark("new", "1", 5, 27), Mark("old", "2", 3, 24),
            Mark("homework", "2", 1, 19), Mark("excluded", "N", 0, 20));
        var history = GradeHistory.For(subject);
        Assert.True(history.Available);
        Assert.Equal([19, 24, 27], history.Points.Select(point => point.Date.Day));
        Assert.Equal([2m, 2m, 13m / 9], history.Points.Select(point => point.Average));

        var sameDay = Subject("1,67", Mark("a", "1", 2, 2), Mark("b", "3", 1, 2) with
        {
            MarkDate = "2026-11-02T23:30:00-03:00", EditDate = "2026-12-01T00:00:00Z"
        });
        var point = Assert.Single(GradeHistory.For(sameDay).Points);
        Assert.Equal(new DateTime(2026, 11, 2), point.Date);
        Assert.Equal(5m / 3, point.Average);
        Assert.Equal(GradeHistory.For(sameDay with { Marks = sameDay.Marks.AsEnumerable().Reverse().ToList() }).Points,
            GradeHistory.For(sameDay).Points);
    }

    [Theory]
    [InlineData("1.67", true)]
    [InlineData("1,667", true)]
    [InlineData("1.66", false)]
    [InlineData("1.666", false)]
    [InlineData("1.7", true)]
    [InlineData("1.6", false)]
    [InlineData("2", true)]
    public void HistoryValidationUsesTheSchoolsDisplayedRoundingPrecision(string average, bool supported)
    {
        var history = GradeHistory.For(Subject(average, Mark("a", "1", 2, 2), Mark("b", "3", 1, 3)));
        Assert.Equal(supported, history.Available);
        if (!supported)
        {
            Assert.Equal(GradeHistoryUnavailable.Mismatch, history.Unavailable);
            Assert.Empty(history.Points);
            Assert.NotEmpty(history.Explanation);
        }
    }

    [Fact]
    public void HistorySkipsUnknownInputsAndLabelsPartialResultsWithoutChangingSchoolAverages()
    {
        var numeric = Mark("a", "2", 2, 2);
        foreach (var unsupported in new[] { Mark("b", "1-", 1, 3), Mark("b", "N", 1, 3),
                     Mark("b", "80", 1, 3, points: true), Mark("b", "6", 1, 3), Mark("b", "1", null, 3) })
        {
            var subject = Subject("1,00", numeric, unsupported);
            var history = GradeHistory.For(subject, GradeEstimation.Disabled);
            Assert.True(history.Available);
            Assert.Equal(1, history.OmittedCount);
            Assert.Equal(2m, Assert.Single(history.Points).Average);
            Assert.NotEmpty(history.Explanation);
            Assert.Equal("1,00", subject.AverageText);
            Assert.Equal(GradeHistoryUnavailable.NoGrades, GradeHistory.For(Subject("1,00", unsupported), GradeEstimation.Disabled).Unavailable);
        }
        Assert.True(GradeHistory.For(Subject("", numeric, Mark("unknown", "1-", 1, 3)), GradeEstimation.Disabled).Available);
        foreach (var average in new[] { "", "-", "N", "5.5" })
        {
            var noAverage = GradeHistory.For(Subject(average, numeric));
            Assert.True(noAverage.Available);
            Assert.True(noAverage.Unchecked);
            Assert.Equal(2m, Assert.Single(noAverage.Points).Average);
            Assert.Contains(OBK.Core.Localization.SharedStrings.MarksHistoryUnchecked, noAverage.Explanation);
        }
        Assert.False(GradeHistory.For(Subject("2", numeric)).Unchecked);
        Assert.Equal(GradeHistoryUnavailable.MixedScale, GradeHistory.For(Subject("80%", numeric)).Unavailable);
        Assert.Equal(GradeHistoryUnavailable.NoGrades, GradeHistory.For(Subject("2")).Unavailable);
        Assert.Equal(GradeHistoryUnavailable.NoGrades, GradeHistory.For(Subject("2", numeric with { Weight = 0 })).Unavailable);
        Assert.Equal(GradeHistoryUnavailable.NoGrades, GradeHistory.For(Subject("2", numeric) with { PointsOnly = true }).Unavailable);
        var mismatch = Subject("1.00", numeric);
        Assert.Equal(GradeHistoryUnavailable.Mismatch, GradeHistory.For(mismatch).Unavailable);
        Assert.Equal(1m, GradeScale.For(mismatch)!.Average.Value);
        Assert.True(GradeHistory.For(Subject("2", numeric with { Weight = int.MaxValue })).Available);
    }

    [Fact]
    public void HistoryLayoutUsesInvertedGradesAndProportionalDatesWithoutInteractiveBars()
    {
        var history = GradeHistory.For(Subject("2.00", Mark("a", "3", 1, 2), Mark("b", "1", 1, 3),
            Mark("c", "2", 1, 12)));
        var layout = GradeChart.History(history, 300);
        var dots = layout.Shapes.Where(shape => shape.Kind == ChartShapeKind.Rect && shape.Ink == ChartInk.GradeValue).ToArray();
        Assert.Equal(3, dots.Length);
        Assert.True(dots[1].Y < dots[0].Y);
        Assert.Equal((dots[2].X - dots[0].X) / 10, dots[1].X - dots[0].X, 5);
        var labels = layout.Shapes.Where(shape => shape.Kind == ChartShapeKind.Text && shape.X == 0).ToArray();
        Assert.Equal(4, labels.Length);
        Assert.Equal(GradeScale.Format(1), labels[0].Text);
        Assert.Equal(GradeScale.Format(3.6m), labels[^1].Text);
        Assert.True(labels[0].Y < labels[^1].Y);
        Assert.Empty(layout.Bars);
        Assert.Null(layout.Hit(dots[0].X));
        Assert.Empty(GradeChart.History(history, 80).Shapes);
        var single = GradeChart.History(GradeHistory.For(Subject("1.00", Mark("a", "1", 1, 2))), 220);
        Assert.Equal(GradeChart.TimelineHeight, GradeChart.History(history, 300).Height);
        Assert.DoesNotContain(layout.Shapes, shape => shape.X + shape.Width > 300 - 52 + 3 && shape.Y < 28);
        Assert.All(single.Shapes, shape =>
        {
            Assert.InRange(shape.X, 0, 220);
            Assert.InRange(shape.Y, 0, GradeChart.HistoryHeight);
            Assert.InRange(shape.X + shape.Width, 0, 220);
            Assert.InRange(shape.Y + shape.Height, 0, GradeChart.HistoryHeight);
        });
    }

    [Fact]
    public void HistoryColorsFollowValuesRatherThanTimeOrTheVisibleScale()
    {
        foreach (var values in new decimal[][] { [1, 5], [5, 1], [1.25m, 1.75m], [2.5m, 2.5m], [5] })
        {
            var history = new GradeHistory(values.Select((value, index) =>
                new GradeHistoryPoint(new DateTime(2026, 11, 2 + index * 10), value)).ToArray(), GradeHistoryUnavailable.None);
            var layout = GradeChart.History(history, 400);
            var dots = layout.Shapes.Where(shape => shape.Ink == ChartInk.GradeValue).ToArray();
            Assert.Equal(values, dots.Select(shape => shape.GradeValue));
            var lines = layout.Shapes.Where(shape => shape.Ink == ChartInk.Gradient).ToArray();
            Assert.Equal(values.Length - 1, lines.Length);
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index];
                Assert.Equal(dots[index].X + 3, line.X, 8);
                Assert.Equal(dots[index].Y + 3, line.Y, 8);
                Assert.Equal(dots[index + 1].X + 3, line.X + line.Width, 8);
                Assert.Equal(dots[index + 1].Y + 3, line.Y + line.Height, 8);
                Assert.Equal((double)((values[index] - 1) / 4),
                    (line.Y - line.GradientTop) / line.GradientHeight, 8);
                Assert.Equal((double)((values[index + 1] - 1) / 4),
                    (line.Y + line.Height - line.GradientTop) / line.GradientHeight, 8);
            }
        }
    }

    [Theory]
    [InlineData("1", "2")]
    [InlineData("2", "2.4")]
    [InlineData("3", "3.6")]
    [InlineData("4", "4.8")]
    [InlineData("5", "5")]
    public void HistoryMaximumAddsTwentyPercentHeadroomWithinTwoToFive(string grade, string maximum)
    {
        var history = GradeHistory.For(Subject(grade, Mark("a", grade, 1, 2)));
        Assert.Equal(decimal.Parse(maximum, System.Globalization.CultureInfo.InvariantCulture), history.Maximum);
        Assert.InRange(history.Maximum, 2m, 5m);
    }

    [Fact]
    public void HistoryScaleUsesTheHighestPointRatherThanTheLatestAverage()
    {
        var history = GradeHistory.For(Subject("1.67", Mark("a", "5", 1, 1), Mark("b", "1", 5, 2)));
        Assert.True(history.Available);
        Assert.Equal(5m / 3, history.Points[^1].Average);
        Assert.Equal(5m, history.Maximum);
    }

    [Fact]
    public void HistoryAddsProportionalMonthStartsAndARealSchoolProvisionalTarget()
    {
        var subject = Subject("3", Mark("a", "2", 1, 2) with { MarkDate = "2026-09-30T00:00:00+02:00" },
            Mark("b", "4", 1, 2) with { MarkDate = "2026-12-02T00:00:00+01:00" }) with { TemporaryMark = "4" };
        var history = GradeHistory.For(subject);
        Assert.Equal(4m, history.Target);
        Assert.Equal(4m, history.Maximum);
        var layout = GradeChart.History(history, 400);
        var dots = layout.Shapes.Where(shape => shape.Kind == ChartShapeKind.Rect && shape.Ink == ChartInk.GradeValue).ToArray();
        var months = layout.Shapes.Where(shape => shape.Kind == ChartShapeKind.Line && shape.Ink == ChartInk.Grid && shape.Width == 0).ToArray();
        Assert.Equal(4, months.Length);
        Assert.Equal(52, months[0].X);
        foreach (var (line, days) in months.Zip(new[] { 0, 30, 61, 91 }))
            Assert.Equal(months[0].X + (dots[^1].X + 3 - months[0].X) * days / 92, line.X, 5);
        var target = Assert.Single(layout.Shapes, shape => shape.Ink == ChartInk.Target);
        Assert.True(target.Dashed);
        Assert.Equal(0, target.Height);
        Assert.Equal(84, target.Y);
        foreach (var text in new[] { "", "N", "1-", "6" })
        {
            var unsupportedTarget = GradeHistory.For(subject with { TemporaryMark = text }, GradeEstimation.Disabled);
            Assert.Null(unsupportedTarget.Target);
            Assert.DoesNotContain(GradeChart.History(unsupportedTarget, 400).Shapes, shape => shape.Ink == ChartInk.Target);
        }
        var lowAverage = GradeHistory.For(Subject("1", Mark("a", "1", 1, 2)) with { TemporaryMark = "3" });
        Assert.Equal(3m, lowAverage.Maximum);
        var estimatedTarget = GradeHistory.For(subject with { TemporaryMark = "4-" }, new(Offset: 0.25m));
        Assert.Equal(4.25m, estimatedTarget.Target);
        Assert.True(estimatedTarget.EstimatedTarget);
        Assert.True(estimatedTarget.HasEstimates);
    }

    [Theory]
    [InlineData("1.84", "2.3", true)]
    [InlineData("2.16", "2.6", true)]
    [InlineData("2.5", "3", true)]
    [InlineData("2.5001", "3.1", false)]
    public void HistoryRoundsMaximumUpToTenthsAndUsesHalfGradeGuidesOnlyThroughThree(
        string average, string expectedMaximum, bool halfGrades)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var history = new GradeHistory([new(new(2026, 10, 9), decimal.Parse(average, culture))], GradeHistoryUnavailable.None);
        Assert.Equal(decimal.Parse(expectedMaximum, culture), history.Maximum);
        var layout = GradeChart.History(history, 400);
        var grids = layout.Shapes.Where(shape => shape.Kind == ChartShapeKind.Line && shape.Height == 0 && shape.Ink == ChartInk.Grid).ToArray();
        var labels = layout.Shapes.Where(shape => shape.Kind == ChartShapeKind.Text && shape.X == 0).ToArray();
        Assert.Equal(halfGrades, labels.Any(shape => shape.Text == GradeScale.Format(1.5m)));
        if (expectedMaximum == "2.6")
        {
            Assert.Equal(5, grids.Length);
            Assert.DoesNotContain(labels, shape => shape.Text == GradeScale.Format(2.5m));
        }
        var target = history with { Points = [new(new(2026, 10, 9), 1)], Target = 2.21m };
        Assert.Equal(2.3m, target.Maximum);
    }

    [Fact]
    public void BothChartsStartAtTheFirstCalendarMonthWithoutInventingEarlierAssessments()
    {
        var first = Mark("a", "1", 1, 9) with { MarkDate = "2026-10-09T00:30:00+14:00" };
        var last = Mark("b", "3", 1, 20) with { MarkDate = "2026-10-20T23:30:00-12:00" };
        var subject = Subject("2", first, last);
        var history = GradeHistory.For(subject);
        var graph = GradeChart.History(history, 400);
        var bars = GradeChart.Timeline(GradeScale.For(subject)!, 400);
        var graphStart = Assert.Single(graph.Shapes, shape => shape.Ink == ChartInk.Grid && shape.Width == 0);
        var barStart = Assert.Single(bars.Shapes, shape => shape.Ink == ChartInk.Grid && shape.Width == 0);
        Assert.Equal(52, graphStart.X);
        Assert.Equal(0, barStart.X);
        var dot = graph.Shapes.First(shape => shape.Kind == ChartShapeKind.Rect && shape.Ink == ChartInk.GradeValue);
        Assert.Equal(52 + (400 - 52 - 52) * 8d / 19, dot.X + 3, 5);
        Assert.Equal((400 - bars.Bars[0].Width) * 8d / 19, bars.Bars[0].X, 5);
        var startLabel = new DateTime(2026, 10, 1).ToString(OBK.Core.Localization.SharedStrings.DateShortFormat,
            OBK.Core.Localization.LanguageSettings.Culture);
        Assert.Contains(graph.Shapes, shape => shape.Text == startLabel);
        Assert.Contains(bars.Shapes, shape => shape.Text == startLabel);
        Assert.Equal(2, history.Points.Count);
        Assert.Equal(2, bars.Bars.Count);
        Assert.Equal(new DateTime(2026, 10, 9), history.Points[0].Date);
        var single = GradeChart.History(GradeHistory.For(Subject("1", first)), 400);
        Assert.Contains(single.Shapes, shape => shape.Text == first.Date.ToString(
            OBK.Core.Localization.SharedStrings.DateShortFormat, OBK.Core.Localization.LanguageSettings.Culture));
    }

    [Fact]
    public void EditedOrRemovedAssessmentsReconstructHistoryRatherThanPreserveOldObservations()
    {
        var subject = Subject("2.00", Mark("a", "3", 1, 2), Mark("b", "1", 1, 3));
        var before = GradeHistory.For(subject);
        var after = GradeHistory.For(subject with
        {
            Marks = [subject.Marks[0] with { MarkText = "1", EditDate = "2026-11-29T00:00:00Z" }, subject.Marks[1]],
            AverageText = "1.00"
        });
        Assert.Equal(3m, before.Points[0].Average);
        Assert.Equal(1m, after.Points[0].Average);
        Assert.Equal(before.Points[0].Date, after.Points[0].Date);
        Assert.Single(GradeHistory.For(subject with { Marks = [subject.Marks[1]], AverageText = "1" }).Points);
    }

    [Fact]
    public void TimelineScalesToSubjectMaxWeightAndMarksUnknownsWithoutInventingValues()
    {
        var grades = GradeScale.For(Subject("2,00", Mark("a", "2", 4, 2), Mark("b", "1", 8, 3),
            Mark("z", "3", 0, 4), Mark("m", "2", null, 5), Mark("x", "1-", 2, 6)), GradeEstimation.Disabled)!;
        var layout = GradeChart.Timeline(grades, 400, "b");
        var bars = layout.Shapes.Where(shape => shape.Kind == ChartShapeKind.Rect && shape.Ink != ChartInk.Selection).ToArray();

        Assert.Equal(2 * bars[0].Height, bars[1].Height, 3);
        Assert.Equal(2, bars[2].Height);
        Assert.True(bars[3].Hatched);
        Assert.True(bars[4].Hatched);
        Assert.Equal(0, bars[4].Grade);
        Assert.Contains(layout.Shapes, shape => shape.Text == "×0" && shape.Ink == ChartInk.Secondary);
        Assert.Contains(layout.Shapes, shape => shape.Text == "×8" && shape.Ink == ChartInk.OnGrade && shape.Y >= bars[1].Y);
        Assert.Single(layout.Shapes, shape => shape.Ink == ChartInk.Selection);
        Assert.Single(GradeChart.Timeline(grades, 400, "b", "a").Shapes, shape => shape.Ink == ChartInk.Hover);
        Assert.Equal("b", layout.Hit(layout.Bars[1].X + 1));
    }
}
