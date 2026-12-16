using OBK.Core;
using Xunit;

namespace OBK.Tests;

public sealed class MarkSimulationTests
{
    private static Mark Mark(string id, string text, int? weight) => new()
    {
        Id = id, SubjectId = "subject", MarkText = text, Weight = weight,
        MarkDate = "2026-11-02T00:00:00+01:00", EditDate = "2026-11-02T12:00:00+01:00"
    };

    private static MarksEntry Entry(params Mark[] marks)
    {
        var subject = new SubjectMarks
        {
            Subject = new() { Id = "subject", Name = "Fictional subject" },
            Marks = marks.ToList(), AverageText = "2.80"
        };
        return new(new("https://school.example", "fictional"), subject, new()
        {
            Data = new() { Subjects = [subject] }, Acknowledged = [], SyncedAt = "2026-11-02T12:00:00+01:00"
        });
    }

    [Fact]
    public void ReplacesOneHypotheticalMarkAndNeverChangesArchiveOrUsesSchoolAverageAsBaseline()
    {
        var entry = Entry(Mark("a", "5", 3), Mark("b", "1", 2), Mark("c", "1", 2), Mark("d", "3", 3));
        var simulation = Assert.IsType<MarkSimulation>(MarkSimulation.For(entry));
        Assert.Equal(2, simulation.InitialWeight);
        Assert.Null(simulation.Grade);
        Assert.Null(simulation.Result);
        Assert.Equal(2.80m, simulation.Current.Value);
        simulation.Grade = 1;
        simulation.WeightText = "3";
        Assert.Equal(2.38m, simulation.Result!.Value);
        Assert.Equal(2, simulation.Result.Band);
        simulation.Grade = 5;
        Assert.Equal(3.31m, simulation.Result!.Value);
        simulation.WeightText = "20";
        Assert.Equal(4.27m, simulation.Result!.Value);
        Assert.Equal(4, entry.Subject.Marks.Count);
        Assert.Empty(entry.Archive.Acknowledged);
        Assert.All(entry.Subject.Marks, mark => Assert.True(entry.Archive.IsNew(mark)));
        var mismatch = entry with { Subject = entry.Subject with { AverageText = "1.00" } };
        Assert.Equal(2.80m, MarkSimulation.For(mismatch)!.Current.Value);
        simulation.Reset();
        Assert.Null(simulation.Grade);
        Assert.Equal("2", simulation.WeightText);
        Assert.Null(simulation.Result);
    }

    [Fact]
    public void DefaultWeightIsMostFrequentNotLargestAndExcludesZeroWeightAssessments()
    {
        var simulation = MarkSimulation.For(Entry(Mark("a", "1", 7), Mark("b", "2", 7),
            Mark("c", "3", 1), Mark("d", "N", 0), Mark("e", "N", 0), Mark("f", "N", 0)))!;
        Assert.Equal(7, simulation.InitialWeight);
        Assert.Equal(1.6m, simulation.Current.Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("1,5")]
    [InlineData("abc")]
    [InlineData("2147483648")]
    public void InvalidWeightClearsPreviousResultAndShowsError(string text)
    {
        var simulation = MarkSimulation.For(Entry(Mark("a", "2", 1)))!;
        simulation.Grade = 1;
        Assert.NotNull(simulation.Result);
        simulation.WeightText = text;
        Assert.True(simulation.HasError);
        Assert.NotEmpty(simulation.Error);
        Assert.Null(simulation.Result);
        Assert.EndsWith("—", simulation.AverageComparison);
        simulation.WeightText = "17";
        Assert.False(simulation.HasError);
        Assert.NotNull(simulation.Result);
    }

    [Fact]
    public void Int32MaximumWeightsDoNotOverflowOrLosePrecision()
    {
        var simulation = MarkSimulation.For(Entry(Mark("a", "5", int.MaxValue), Mark("b", "5", int.MaxValue)))!;
        simulation.Grade = 1;
        simulation.WeightText = int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.False(simulation.HasError);
        Assert.Equal(3.67m, simulation.Result!.Value);
        Assert.Equal(4, simulation.Result.Band);
    }

    [Theory]
    [InlineData("1", 2, 1)]
    [InlineData("2", 3, 2)]
    [InlineData("3", 4, 3)]
    [InlineData("4", 5, 4)]
    public void SemesterEstimatesKeepHalfDownBoundary(string existing, int next, int expected)
    {
        var simulation = MarkSimulation.For(Entry(Mark("a", existing, 1)))!;
        simulation.Grade = next;
        Assert.Equal(expected, simulation.Result!.Band);
    }

    [Theory]
    [InlineData("N", 1, false)]
    [InlineData("6", 1, false)]
    [InlineData("2", null, false)]
    [InlineData("2", 1, true)]
    [InlineData("2", 0, false)]
    public void MissingOrUnsupportedContributingAssessmentsPreventSimulation(string text, int? weight, bool points)
    {
        Assert.Null(MarkSimulation.For(Entry(Mark("a", text, weight) with { IsPoints = points })));
        var mixed = MarkSimulation.For(Entry(Mark("a", text, weight) with { IsPoints = points }, Mark("b", "1", 1)));
        if (weight == 0) Assert.NotNull(mixed);
        else Assert.Null(mixed);
    }

    [Fact]
    public void TextMarksAreSkippedOnlyWhenTheSchoolAverageConfirmsIt()
    {
        var marks = new[] { Mark("a", "1", 3), Mark("b", "N", 3), Mark("c", "1", 4), Mark("d", "X", 3), Mark("e", "1", 3) };
        var entry = Entry(marks) with { Subject = Entry(marks).Subject with { AverageText = "1,00" } };
        var simulation = Assert.IsType<MarkSimulation>(MarkSimulation.For(entry));
        Assert.Equal(2, simulation.SkippedCount);
        Assert.NotEmpty(simulation.SkippedNotice);
        Assert.Equal(1.00m, simulation.Current.Value);
        Assert.Equal(3, simulation.InitialWeight);
        simulation.Grade = 5;
        Assert.Equal(1.92m, simulation.Result!.Value);

        var mismatch = entry with { Subject = entry.Subject with { AverageText = "1,50" } };
        Assert.Null(MarkSimulation.For(mismatch));
        Assert.Equal(OBK.Core.Localization.SharedStrings.SimulationUnavailableData, MarkSimulation.UnavailableReason(mismatch));
        Assert.Null(MarkSimulation.For(entry with { Subject = entry.Subject with { AverageText = "" } }));
        var noGrades = Entry(Mark("x", "N", 1));
        Assert.Equal(OBK.Core.Localization.SharedStrings.SimulationUnavailableNoGrades, MarkSimulation.UnavailableReason(noGrades));
        Assert.True(entry.CanSimulate);
        Assert.Equal(OBK.Core.Localization.SharedStrings.SimulationHint, entry.SimulationHint);
    }

    [Fact]
    public void TimelineAddsOneHatchedGrayBarTomorrowSizedByTheChosenWeight()
    {
        var entry = Entry(Mark("a", "5", 3), Mark("b", "1", 2));
        var simulation = MarkSimulation.For(entry)!;
        var initial = simulation.Timeline;
        Assert.Equal(3, initial.Items.Count);
        var bar = initial.Items[^1];
        Assert.Equal(MarkSimulation.BarId, bar.Mark.Id);
        Assert.Equal("?", bar.Mark.MarkText);
        Assert.Equal(2, bar.Mark.Weight);
        Assert.Equal(DateTime.Today.AddDays(1), bar.Mark.Date.Date);
        simulation.Grade = 1;
        simulation.WeightText = "6";
        var layout = GradeChart.Timeline(simulation.Timeline, 600);
        var hit = layout.Bars.Single(item => item.MarkId == MarkSimulation.BarId);
        var rect = layout.Shapes.Single(shape => shape.Kind == ChartShapeKind.Rect && Math.Abs(shape.X - hit.X) < 0.01);
        Assert.Equal(ChartInk.Unknown, rect.Ink);
        Assert.True(rect.Hatched);
        Assert.Equal(56, rect.Height, 3);
        Assert.Contains(layout.Shapes, shape => shape.Text == "×6");
        Assert.Contains(layout.Shapes, shape => shape.Text == "1" && shape.Ink == ChartInk.GradeText &&
            Math.Abs(shape.X + shape.Width / 2 - (hit.X + hit.Width / 2)) < 1);
        Assert.Equal(2, entry.Subject.Marks.Count);
    }

    [Fact]
    public void WeightStepsStayWithinRangeAndRecoverFromInvalidText()
    {
        var simulation = MarkSimulation.For(Entry(Mark("a", "2", 1), Mark("b", "3", 1), Mark("c", "1", 4)))!;
        Assert.Equal("1", simulation.WeightText);
        Assert.False(simulation.CanDecreaseWeight);
        simulation.StepWeight(-1);
        Assert.Equal("1", simulation.WeightText);
        simulation.StepWeight(1);
        Assert.Equal("2", simulation.WeightText);
        Assert.True(simulation.CanDecreaseWeight);
        simulation.WeightText = "abc";
        Assert.True(simulation.CanDecreaseWeight);
        Assert.True(simulation.CanIncreaseWeight);
        simulation.StepWeight(1);
        Assert.Equal("1", simulation.WeightText);
        simulation.WeightText = int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
        Assert.False(simulation.CanIncreaseWeight);
        simulation.StepWeight(1);
        Assert.Equal(int.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture), simulation.WeightText);
    }

    [Fact]
    public void NoMarksAndPointsOrPercentageSubjectsAreIneligible()
    {
        Assert.Null(MarkSimulation.For(Entry()));
        var numeric = Entry(Mark("a", "2", 1));
        Assert.Null(MarkSimulation.For(numeric with { Subject = numeric.Subject with { PointsOnly = true } }));
        Assert.Null(MarkSimulation.For(numeric with { Subject = numeric.Subject with { AverageText = "85 %" } }));
    }

    [Fact]
    public void MinusGradesFollowConfiguredPolicyAndDiscloseEstimation()
    {
        var entry = Entry(Mark("a", "1-", 2), Mark("b", "2", 1)) with { Estimation = new(Offset: 0.25m) };
        var simulation = MarkSimulation.For(entry)!;
        simulation.Grade = 1;
        Assert.True(simulation.HasEstimates);
        Assert.NotEmpty(simulation.EstimationNotice);
        Assert.Equal(1.50m, simulation.Current.Value);
        Assert.Equal(1.38m, simulation.Result!.Value);
        Assert.Null(MarkSimulation.For(entry with { Estimation = GradeEstimation.Disabled }));
    }

    [Fact]
    public void JokerErasesOneMarkWithItsWeightMovesAndRestoresWithoutChangingTheArchive()
    {
        var entry = Entry(Mark("a", "5", 3), Mark("b", "1", 2), Mark("c", "1", 2), Mark("d", "3", 3));
        var joker = Assert.IsType<MarkJoker>(MarkJoker.For(entry));
        var changes = 0;
        joker.PropertyChanged += (_, _) => changes++;
        Assert.True(joker.NeedsSelection);
        Assert.Null(joker.Result);
        Assert.Equal("—", joker.ResultAverageText);
        Assert.Equal(2.80m, joker.Current.Value);
        joker.Toggle("a");
        Assert.Equal("a", joker.ErasedId);
        Assert.Equal(1.86m, joker.Result!.Value);
        Assert.Equal(2, joker.ResultBand);
        Assert.True(joker.HasErased);
        Assert.Contains("5", joker.ErasedText);
        Assert.Contains("3", joker.ErasedText);
        joker.Toggle("b");
        Assert.Equal("b", joker.ErasedId);
        Assert.Equal(3.25m, joker.Result!.Value);
        joker.Toggle("b");
        Assert.Null(joker.ErasedId);
        Assert.Null(joker.Result);
        Assert.Equal(3, changes);
        joker.Toggle("d");
        joker.Reset();
        Assert.True(joker.NeedsSelection);
        Assert.Equal(5, changes);
        Assert.Equal(4, entry.Subject.Marks.Count);
        Assert.All(entry.Subject.Marks, mark => Assert.True(entry.Archive.IsNew(mark)));
    }

    [Fact]
    public void JokerIgnoresZeroWeightAndSkippedMarksAndReportsWhenNothingRemains()
    {
        var marks = new[] { Mark("a", "1", 3), Mark("b", "N", 3), Mark("c", "5", 0) };
        var entry = Entry(marks) with { Subject = Entry(marks).Subject with { AverageText = "1,00" } };
        var joker = MarkJoker.For(entry)!;
        Assert.False(joker.CanErase("b"));
        Assert.False(joker.CanErase("c"));
        Assert.False(joker.CanErase("missing"));
        Assert.False(joker.CanErase(null));
        joker.Toggle("b");
        joker.Toggle("c");
        Assert.Null(joker.ErasedId);
        Assert.True(joker.CanErase("a"));
        joker.Toggle("a");
        Assert.Null(joker.Result);
        Assert.True(joker.NoneRemaining);
        Assert.False(joker.NeedsSelection);
        Assert.Null(MarkJoker.For(Entry()));
    }

    [Fact]
    public void JokerTimelineHatchesTheErasedBarGrayWithoutAddingABar()
    {
        var joker = MarkJoker.For(Entry(Mark("a", "5", 3), Mark("b", "1", 2)))!;
        Assert.Equal(2, joker.Timeline.Items.Count);
        Assert.DoesNotContain(GradeChart.Timeline(joker.Timeline, 600).Shapes, shape => shape.Hatched);
        joker.Toggle("a");
        var timeline = joker.Timeline;
        Assert.Equal(2, timeline.Items.Count);
        Assert.True(timeline.Items.Single(item => item.Mark.Id == "a").Excluded);
        Assert.False(timeline.Items.Single(item => item.Mark.Id == "b").Excluded);
        var layout = GradeChart.Timeline(timeline, 600);
        var hit = layout.Bars.Single(item => item.MarkId == "a");
        var rect = layout.Shapes.Single(shape => shape.Kind == ChartShapeKind.Rect && Math.Abs(shape.X - hit.X) < 0.01);
        Assert.Equal(ChartInk.Unknown, rect.Ink);
        Assert.True(rect.Hatched);
        Assert.Single(layout.Shapes, shape => shape.Hatched);
    }
}
