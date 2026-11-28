using Api;
using Api.Controllers.Models;
using Api.Controllers.Report;
using AwesomeAssertions;
using AwesomeAssertions.Execution;

namespace Tests;

public class ReportHandlerTests
{
    private readonly ReportHandler _reportHandler;
    private readonly Settings _settings;

    public ReportHandlerTests()
    {
        _settings = new Settings();
        _reportHandler = new ReportHandler(_settings);
    }
    [Fact]
    public void HandleShouldAverageWeightsForEachDay()
    {
        // i.e. if the same date has multiple weights, these will be merged into a single entry with the average weight for that date.
        
        var date1 = new DateTime(2023, 10, 1);
        var date2 = new DateTime(2023, 10, 2);
        
        var weights = new List<WeightEntity>
        {
            new (Guid.NewGuid(), "user", date1, 70, false),
            new (Guid.NewGuid(), "user",date1, 80, false),
            new (Guid.NewGuid(), "user",date1, 90, false),
            new (Guid.NewGuid(), "user",date2, 100, false),
            new (Guid.NewGuid(), "user",date2, 102, false),
            new (Guid.NewGuid(), "user",date2, 101, false)
        };

        var report = _reportHandler.GetReport(weights, 170);
        
        var date1Entry = report.Entries.SingleOrDefault(entry => entry.Date == DateOnly.FromDateTime(date1));
        var date2Entry = report.Entries.SingleOrDefault(entry => entry.Date == DateOnly.FromDateTime(date2));

        date1Entry.Should().NotBeNull();
        date1Entry!.RecordedWeight.Should().Be(80);
        date1Entry!.AverageWeight.Should().Be(80);
        
        date2Entry.Should().NotBeNull();
        date2Entry!.RecordedWeight.Should().Be(101);
        // EWMA of [80, 101] with alpha = 2/(7+1) = 0.25: 0.25*101 + 0.75*80.
        date2Entry!.AverageWeight.Should().Be(85.25m);
    }
    
    [Fact]
    public void HandleShouldReturnOneEntryForEachDateInRange()
    {
        var firstDate = new DateTime(2023, 10, 1);
        var lastDate = new DateTime(2023, 10, 5);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", firstDate, 70, false), 
            new(Guid.NewGuid(), "user", lastDate, 100, false)
        };
        
        var report = _reportHandler.GetReport(weights, 170);

        report.Entries.Count.Should().Be(5);
        report.Entries.First().Date.Should().Be(DateOnly.FromDateTime(firstDate));
        report.Entries.Last().Date.Should().Be(DateOnly.FromDateTime(lastDate));
    }
    
    [Fact]
    public void HandleShouldReturnEntriesExponentiallyWeightingThePrevious7Days()
    {
        var firstDate = new DateTime(2023, 10, 1);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", firstDate, 100, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(1), 99, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(2), 98, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(3), 97, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(4), 96, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(5), 95, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(6), 94, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(7), 93, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(8), 92, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(9), 91, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(13), 500, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(17), 500, false),
        };

        var report = _reportHandler.GetReport(weights, 170);
        
        using var _ = new AwesomeAssertions.Execution.AssertionScope();
        
        report.Entries.Count.Should().Be(18);

        // RecordedWeight is unchanged by the switch to EWMA (it is the latest value in the
        // window). AverageWeight is now exponentially weighted (alpha = 2/(7+1) = 0.25), so
        // recent days pull the figure more than older ones.
        report.Entries[0].RecordedWeight.Should().Be(100);
        report.Entries[0].AverageWeight.Should().BeApproximately(100m, 0.01m);

        report.Entries[1].RecordedWeight.Should().Be(99);
        report.Entries[1].AverageWeight.Should().BeApproximately(99.75m, 0.01m);

        report.Entries[2].RecordedWeight.Should().Be(98);
        report.Entries[2].AverageWeight.Should().BeApproximately(99.31m, 0.01m);

        report.Entries[3].RecordedWeight.Should().Be(97);
        report.Entries[3].AverageWeight.Should().BeApproximately(98.73m, 0.01m);

        report.Entries[4].RecordedWeight.Should().Be(96);
        report.Entries[4].AverageWeight.Should().BeApproximately(98.05m, 0.01m);

        report.Entries[5].RecordedWeight.Should().Be(95);
        report.Entries[5].AverageWeight.Should().BeApproximately(97.29m, 0.01m);

        report.Entries[6].RecordedWeight.Should().Be(94);
        report.Entries[6].AverageWeight.Should().BeApproximately(96.47m, 0.01m);

        report.Entries[7].RecordedWeight.Should().Be(93);
        report.Entries[7].AverageWeight.Should().BeApproximately(95.47m, 0.01m);

        report.Entries[8].RecordedWeight.Should().Be(92);
        report.Entries[8].AverageWeight.Should().BeApproximately(94.47m, 0.01m);

        report.Entries[9].RecordedWeight.Should().Be(91);
        report.Entries[9].AverageWeight.Should().BeApproximately(93.47m, 0.01m);

        report.Entries[13].RecordedWeight.Should().Be(500);
        report.Entries[13].AverageWeight.Should().BeApproximately(194.23m, 0.01m);

        report.Entries[17].RecordedWeight.Should().Be(500);
        report.Entries[17].AverageWeight.Should().BeApproximately(500m, 0.01m);
    }
    
    [Fact]
    public void HandleShouldNotThrowWhenDataHasGapWiderThanTheMovingAverageWindows()
    {
        // A gap longer than the 2-week window means some days have no records within any
        // trailing window. The report should still be produced for every day in the range
        // rather than throwing on an empty average.
        var firstDate = new DateTime(2023, 10, 1);
        var lastDate = firstDate.AddDays(30);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", firstDate, 100, false),
            new(Guid.NewGuid(), "user", lastDate, 90, false)
        };

        var report = _reportHandler.GetReport(weights, 170);

        using var _ = new AssertionScope();

        report.Entries.Count.Should().Be(31);

        // Deep inside the gap there are no records in any window, so the average carries
        // forward the last known value.
        var midGapEntry = report.Entries.Single(e => e.Date == DateOnly.FromDateTime(firstDate.AddDays(20)));
        midGapEntry.RecordedWeight.Should().BeNull();
        midGapEntry.AverageWeight.Should().Be(100);
    }

    [Fact]
    public void HandleShouldReturnEmptyReportWhenThereAreNoWeights()
    {
        // A user with no recorded weights (e.g. one who just opened the report) has no date
        // range to walk, so the report is empty rather than throwing.
        var report = _reportHandler.GetReport(new List<WeightEntity>(), 170);

        report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void NWeekChangeShouldCompareTheSevenDayAverageAtBothEnds()
    {
        // Regression test for the N-week change columns.
        //
        // Each N-week change must be (7-day moving average now) − (7-day moving average N
        // weeks ago): the *same* basis at both ends, exactly like OneWeekChange. The bug
        // compared a longer N*7-day trailing average "now" against the stored 7-day average
        // "then", which mixes bases and can even flip the sign of the result.
        //
        // Timeline (one weight per day, firstDate = day 0, report runs to day 90 = "today"):
        //   days  0..6  : 72  (the plateau the 12-week change looks back to)
        //   days  7..83 : 80  (a heavier middle stretch that inflates long trailing averages)
        //   days 84..90 : 70  (the recent 7-day plateau = "today")
        //
        // Both the recent and the 12-weeks-ago plateaus are flat for a full 7 days, so each
        // 7-day average equals its plateau value exactly, giving round expected numbers.
        var firstDate = new DateTime(2023, 1, 1);

        decimal WeightForDay(int day) => day switch
        {
            <= 6 => 72m,
            <= 83 => 80m,
            _ => 70m
        };

        var weights = Enumerable.Range(0, 91)
            .Select(day => new WeightEntity(Guid.NewGuid(), "user", firstDate.AddDays(day), WeightForDay(day), false))
            .ToList();

        var report = _reportHandler.GetReport(weights, 170);

        var today = report.Entries.Single(e => e.Date == DateOnly.FromDateTime(firstDate.AddDays(90)));

        using var _ = new AssertionScope();

        // Today's 7-day average is 70. Looking back: 1/2/4 weeks ago sits in the 80 stretch,
        // and 12 weeks ago sits in the 72 plateau.
        today.AverageWeight.Should().Be(70m);
        today.OneWeekChange.Should().Be(-10m);    // 70 − 80
        today.TwoWeekChange.Should().Be(-10m);    // 70 − 80
        today.FourWeekChange.Should().Be(-10m);   // 70 − 80
        today.TwelveWeekChange.Should().Be(-2m);  // 70 − 72, i.e. lighter now, so negative
    }

    [Fact]
    public void HandleShouldReturnCalculateBmi()
    {
        var firstDate = new DateTime(2023, 10, 1);
        var lastDate = new DateTime(2023, 10, 5);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", firstDate, 70, false), 
            new(Guid.NewGuid(), "user", lastDate, 100, false)
        };
        
        var report = _reportHandler.GetReport(weights, 170);

        using var _ = new AssertionScope();
        
        foreach (var entry in report.Entries)
        {
            var expectedBmi = Math.Round(entry.AverageWeight / (1.7m * 1.7m), 2);
            entry.Bmi.Should().Be(expectedBmi);
        }
    }

    [Fact]
    public void HandleShouldCollectEachDaysCommentsOnItsEntry()
    {
        var date1 = new DateTime(2023, 10, 1, 8, 0, 0);
        var date3 = new DateTime(2023, 10, 3, 8, 0, 0);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", date1, 70, false, "after holiday"),
            new(Guid.NewGuid(), "user", date1.AddHours(12), 71, false, "evening", important: true),
            new(Guid.NewGuid(), "user", date1.AddHours(1), 70, false, "  "),
            new(Guid.NewGuid(), "user", date3, 69, false)
        };

        var report = _reportHandler.GetReport(weights, 170);

        using var _ = new AssertionScope();

        report.Entries.Single(e => e.Date == new DateOnly(2023, 10, 1)).Comments
            .Should().Equal(new ReportComment("after holiday", false), new ReportComment("evening", true));
        // A gap day (no weighing) and a weighing without a comment both have no comments.
        report.Entries.Single(e => e.Date == new DateOnly(2023, 10, 2)).Comments.Should().BeEmpty();
        report.Entries.Single(e => e.Date == new DateOnly(2023, 10, 3)).Comments.Should().BeEmpty();
    }

    [Fact]
    public void HandleShouldReportNoFatBeforeTheFirstFatReading()
    {
        var firstDate = new DateTime(2023, 10, 1);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", firstDate, 80, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(1), 80, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(2), 80, false, fatKg: 20m),
        };

        var report = _reportHandler.GetReport(weights, 170);

        using var _ = new AssertionScope();
        report.Entries[0].RecordedFatPercent.Should().BeNull();
        report.Entries[0].AverageFatKg.Should().BeNull();
        report.Entries[1].AverageFatKg.Should().BeNull();
        report.Entries[2].RecordedFatPercent.Should().Be(25m);
        report.Entries[2].AverageFatKg.Should().Be(20m);
    }

    [Fact]
    public void HandleShouldAverageFatOnlyOverReadingsThatHaveIt()
    {
        // Same day: two readings with fat, one without. The day's fat is the average of the
        // two fat readings, and its % is against the weight of those same readings.
        var date = new DateTime(2023, 10, 1, 7, 0, 0);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", date, 80, false, fatKg: 20m),
            new(Guid.NewGuid(), "user", date.AddHours(1), 80, false, fatKg: 22m),
            new(Guid.NewGuid(), "user", date.AddHours(2), 100, false),
        };

        var entry = _reportHandler.GetReport(weights, 170).Entries.Single();

        using var _ = new AssertionScope();
        entry.AverageFatKg.Should().Be(21m);
        entry.RecordedFatPercent.Should().Be(26.25m); // 21 / 80
    }

    [Fact]
    public void HandleShouldMovingAverageFatAndCarryItAcrossGaps()
    {
        var firstDate = new DateTime(2023, 10, 1);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", firstDate, 80, false, fatKg: 20m),
            // Day 1 has a weight but no fat reading: it doesn't pull the fat average.
            new(Guid.NewGuid(), "user", firstDate.AddDays(1), 80, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(2), 80, false, fatKg: 24m),
            // Then nothing with fat for longer than the 7-day window.
            new(Guid.NewGuid(), "user", firstDate.AddDays(20), 80, false),
        };

        var report = _reportHandler.GetReport(weights, 170);

        using var _ = new AssertionScope();
        report.Entries[1].RecordedFatPercent.Should().BeNull();
        report.Entries[1].AverageFatKg.Should().Be(20m);
        // EWMA of [20, 24] with alpha 0.25: 0.25*24 + 0.75*20.
        report.Entries[2].AverageFatKg.Should().Be(21m);
        // Days 3..8 still have day 2 (and maybe day 0) in the window.
        report.Entries[20].RecordedFatPercent.Should().BeNull();
        report.Entries[20].AverageFatKg.Should().Be(report.Entries[8].AverageFatKg);
    }

    [Fact]
    public void HandleShouldCarryTheLatestBoneReadingForward()
    {
        var firstDate = new DateTime(2023, 10, 1);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", firstDate, 80, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(1), 80, false, boneKg: 3.2m),
            // Day 2 is a gap day (no weighing); day 3 has no bone reading.
            new(Guid.NewGuid(), "user", firstDate.AddDays(3), 80, false),
            new(Guid.NewGuid(), "user", firstDate.AddDays(4), 80, false, boneKg: 3.0m),
        };

        var report = _reportHandler.GetReport(weights, 170);

        report.Entries.Select(e => e.LatestBoneKg).Should().Equal(null, 3.2m, 3.2m, 3.2m, 3.0m);
    }

    [Fact]
    public void HandleShouldWorkOutMuscleFromWeightFatAndTheCurrentBone()
    {
        var firstDate = new DateTime(2023, 10, 1);

        var weights = new List<WeightEntity>
        {
            // Fat but no bone yet: no muscle.
            new(Guid.NewGuid(), "user", firstDate, 80, false, fatKg: 20m),
            // Bone arrives: muscle = 80 − 20 − 3 = 57.
            new(Guid.NewGuid(), "user", firstDate.AddDays(1), 80, false, fatKg: 20m, boneKg: 3m),
            // Later fat readings use that bone: 84 − 20 − 3 = 61.
            new(Guid.NewGuid(), "user", firstDate.AddDays(2), 84, false, fatKg: 20m),
            // A day without fat doesn't pull the muscle average.
            new(Guid.NewGuid(), "user", firstDate.AddDays(3), 100, false),
        };

        var report = _reportHandler.GetReport(weights, 170);

        using var _ = new AssertionScope();
        report.Entries[0].AverageMuscleKg.Should().BeNull();
        report.Entries[1].AverageMuscleKg.Should().Be(57m);
        // EWMA of [57, 61] with alpha 0.25: 0.25*61 + 0.75*57.
        report.Entries[2].AverageMuscleKg.Should().Be(58m);
        report.Entries[3].AverageMuscleKg.Should().Be(58m);
    }

    [Fact]
    public void HandleShouldUseOnlyTheFatReadingsWeightForMuscle()
    {
        // Two readings on one day, only one with fat: muscle uses that reading's weight.
        var date = new DateTime(2023, 10, 1, 7, 0, 0);

        var weights = new List<WeightEntity>
        {
            new(Guid.NewGuid(), "user", date, 80, false, fatKg: 20m, boneKg: 3m),
            new(Guid.NewGuid(), "user", date.AddHours(12), 82, false),
        };

        var entry = _reportHandler.GetReport(weights, 170).Entries.Single();

        entry.AverageMuscleKg.Should().Be(57m);
    }

    [Fact]
    public void SummaryShouldBeNullForAnEmptyReport()
    {
        _reportHandler.GetSummary(new WeightReport()).Should().BeNull();
    }

    [Fact]
    public void SummaryShouldGiveTheLatestValuesAndTheirChanges()
    {
        // 85 days of steadily falling weight (100 → 83.2), so every look-back exists, with a
        // constant fat/bone reading only on the last 8 days.
        var firstDate = new DateTime(2023, 1, 1);
        var weights = Enumerable.Range(0, 85)
            .Select(day => day >= 77
                ? new WeightEntity(Guid.NewGuid(), "user", firstDate.AddDays(day), 100 - day * 0.2m, false, fatKg: 20m, boneKg: 3m)
                : new WeightEntity(Guid.NewGuid(), "user", firstDate.AddDays(day), 100 - day * 0.2m, false))
            .ToList();

        var report = _reportHandler.GetReport(weights, 170);
        var summary = _reportHandler.GetSummary(report)!;

        var latest = report.Entries[^1];
        decimal Change(Func<Stage2ReportEntry, decimal> value, int weeks) =>
            Math.Round(value(latest) - value(report.Entries[^(1 + 7 * weeks)]), 2);

        using var _ = new AssertionScope();
        summary.Date.Should().Be(latest.Date);

        summary.Weight.Now.Should().Be(Math.Round(latest.AverageWeight, 2));
        summary.Weight.OneWeekChange.Should().Be(Change(e => e.AverageWeight, 1));
        summary.Weight.TwoWeekChange.Should().Be(Change(e => e.AverageWeight, 2));
        summary.Weight.FourWeekChange.Should().Be(Change(e => e.AverageWeight, 4));
        summary.Weight.TwelveWeekChange.Should().Be(Change(e => e.AverageWeight, 12));
        summary.Bmi.FourWeekChange.Should().Be(Change(e => e.Bmi, 4));

        // Fat started 7 days ago, so only the 1-week change exists; the rest are null.
        summary.FatKg.Now.Should().Be(20m);
        summary.FatKg.OneWeekChange.Should().Be(0m);
        summary.FatKg.TwoWeekChange.Should().BeNull();
        summary.FatKg.TwelveWeekChange.Should().BeNull();
        summary.BoneKg.Now.Should().Be(3m);
        summary.MuscleKg.Now.Should().Be(Math.Round(latest.AverageMuscleKg!.Value, 2));
    }

    [Fact]
    public void SummaryPercentRowsShouldBeAShareOfTheAverageWeightWithChangesInPoints()
    {
        // A flat 80 kg throughout, so % figures are exact: fat goes 20 → 16 kg (25% → 20%).
        var firstDate = new DateTime(2023, 1, 1);
        var weights = Enumerable.Range(0, 15)
            .Select(day => new WeightEntity(Guid.NewGuid(), "user", firstDate.AddDays(day), 80, false,
                fatKg: day < 7 ? 20m : 16m, boneKg: 4m))
            .ToList();

        var summary = _reportHandler.GetSummary(_reportHandler.GetReport(weights, 170))!;
        var report = _reportHandler.GetReport(weights, 170);
        var weekAgo = report.Entries[^8];

        using var _ = new AssertionScope();
        summary.BonePercent.Now.Should().Be(5m);              // 4 / 80
        summary.BonePercent.OneWeekChange.Should().Be(0m);
        summary.FatPercent.Now.Should().Be(Math.Round(report.Entries[^1].AverageFatKg!.Value / 80 * 100, 2));
        summary.FatPercent.OneWeekChange.Should().Be(
            Math.Round((report.Entries[^1].AverageFatKg!.Value - weekAgo.AverageFatKg!.Value) / 80 * 100, 2));
        summary.MusclePercent.Now.Should().Be(Math.Round(report.Entries[^1].AverageMuscleKg!.Value / 80 * 100, 2));
        // Fat + muscle + bone = weight, so the three % figures add up to 100.
        (summary.FatPercent.Now + summary.MusclePercent.Now + summary.BonePercent.Now)
            .Should().BeApproximately(100m, 0.02m);
    }
}
