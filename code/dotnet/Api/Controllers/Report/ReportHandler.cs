using Api.Controllers.Models;

namespace Api.Controllers.Report;

public class ReportHandler
{
    private readonly Settings _settings;

    public ReportHandler(Settings settings)
    {
        _settings = settings;
    }

    public WeightReport GetReport(IEnumerable<WeightEntity> records, int heightInCm)
    {
        // stage 1, reduce the records to a single entry for each date, averaging the weights
        // (and the body fat, over the readings that have it) and collecting that day's
        // non-empty comments (in time order).
        var stage1Entries = records
            .GroupBy(record => DateOnly.FromDateTime(record.Date))
            .Select(group =>
            {
                var withFat = group.Where(record => record.FatKg != null).ToList();
                var withBone = group.Where(record => record.BoneKg != null).ToList();
                decimal? fatKg = withFat.Count > 0 ? withFat.Average(record => record.FatKg!.Value) : null;
                decimal? fatReadingsWeight = withFat.Count > 0 ? withFat.Average(record => record.Weight) : null;
                decimal? fatPercent = withFat.Count > 0
                    ? Math.Round(fatKg!.Value / fatReadingsWeight!.Value * 100, 2)
                    : null;
                decimal? dayBoneKg = withBone.Count > 0 ? withBone.Average(record => record.BoneKg!.Value) : null;
                return new Stage1ReportEntry(
                    group.Key,
                    group.Average(record => record.Weight),
                    group
                        .OrderBy(record => record.Date)
                        .Where(record => !string.IsNullOrWhiteSpace(record.Comment))
                        .Select(record => new ReportComment(record.Comment!, record.Important))
                        .ToList(),
                    fatKg,
                    fatPercent,
                    fatReadingsWeight,
                    dayBoneKg);
            })
            .OrderBy(record => record.Date)
            .ToList();

        // Carry the latest bone reading forward day by day, and work out muscle for each day
        // with a fat reading: weight − fat − bone, using the bone reading current on that day.
        decimal? latestBoneKg = null;
        for (var i = 0; i < stage1Entries.Count; i++)
        {
            var day = stage1Entries[i];
            latestBoneKg = day.DayBoneKg ?? latestBoneKg;
            decimal? muscleKg = day.FatKg != null && latestBoneKg != null
                ? day.FatReadingsWeight!.Value - day.FatKg.Value - latestBoneKg.Value
                : null;
            stage1Entries[i] = day with { LatestBoneKg = latestBoneKg, MuscleKg = muscleKg };
        }

        // No records means no date range to walk — return an empty report rather than
        // throwing on Min()/Max() of an empty sequence (e.g. a new user opening the
        // report before logging any weight).
        if (stage1Entries.Count == 0)
        {
            return new WeightReport();
        }

        // stage two.
        var firstDate = stage1Entries.Min(entry => entry.Date);
        var lastDate = stage1Entries.Max(entry => entry.Date);

        var stage2Entries = new List<Stage2ReportEntry>();

        for (var date = firstDate; date <= lastDate; date = date.AddDays(1))
        {
            // create an entry. it will have the current date. 
            // The weight will be the average of the weights of the previous 7 days (i.e entries from date.AddDays(-7) to the current date, taking in account missing days).
            var previousEntries = stage1Entries
                .Where(entry => entry.Date > date.AddDays(-_settings.AverageWeightWindowInDays) && entry.Date <= date)
                .OrderBy(entry => entry.Date)
                .Select(entry => entry.Weight)
                .ToList();

            decimal? recordedWeight;
            decimal movingAverageWeight;

            if (previousEntries.Count == 0)
            {
                recordedWeight = null;
                movingAverageWeight = Math.Round(stage2Entries.Single(e => e.Date == date.AddDays(-1)).AverageWeight, 2);
            }
            else
            {
                recordedWeight = previousEntries.Last();
                movingAverageWeight = ExponentialMovingAverage(previousEntries, _settings.AverageWeightWindowInDays);
            }

            var heightInMetres = (decimal)heightInCm / 100;

            var bmi = Math.Round(movingAverageWeight / (heightInMetres * heightInMetres), 2);

            // Every N-week change compares the same 7-day moving average at both ends:
            // the value now against the value N weeks ago. Using a longer N*7-day trailing
            // average for the "now" side would mix bases (the stored value N weeks ago is
            // always the 7-day average) and can flip the sign of the reported change.
            var oneWeekChange = CalculateLastNWeekChange(stage2Entries, date, movingAverageWeight, 1);
            var twoWeekChange = CalculateLastNWeekChange(stage2Entries, date, movingAverageWeight, 2);
            var fourWeekChange = CalculateLastNWeekChange(stage2Entries, date, movingAverageWeight, 4);
            var twelveWeekChange = CalculateLastNWeekChange(stage2Entries, date, movingAverageWeight, 12);

            // Body fat follows the same moving average as weight, but only over days that have
            // a fat reading; with none in the window it carries the previous day's value forward
            // (null until the first fat reading).
            var averageFatKg = MovingAverageOrCarry(stage1Entries, e => e.FatKg, date,
                stage2Entries.LastOrDefault()?.AverageFatKg);
            // Muscle is averaged the same way, over days that have a muscle figure.
            var averageMuscleKg = MovingAverageOrCarry(stage1Entries, e => e.MuscleKg, date,
                stage2Entries.LastOrDefault()?.AverageMuscleKg);
            // Gap days (no weighing) keep the previous day's bone.
            var dayLatestBoneKg = stage1Entries.SingleOrDefault(e => e.Date == date)?.LatestBoneKg
                                  ?? stage2Entries.LastOrDefault()?.LatestBoneKg;

            var entry = new Stage2ReportEntry(date, 
                recordedWeight, 
                movingAverageWeight, 
                bmi, 
                oneWeekChange,
                twoWeekChange,
                fourWeekChange,
                twelveWeekChange,
                stage1Entries.SingleOrDefault(e => e.Date == date)?.Comments ?? [],
                stage1Entries.SingleOrDefault(e => e.Date == date)?.FatPercent,
                averageFatKg,
                dayLatestBoneKg,
                averageMuscleKg
                );
            stage2Entries.Add(entry);
        }

        var report = new WeightReport
        {
            Entries = stage2Entries
        };

        return report;
    }

    /// <summary>
    /// The moving average of an optional per-day value over the trailing window, using only the
    /// days that have it. With none in the window it carries <paramref name="previous"/> forward
    /// (null until the value first appears).
    /// </summary>
    private decimal? MovingAverageOrCarry(List<Stage1ReportEntry> stage1Entries, Func<Stage1ReportEntry, decimal?> value,
        DateOnly date, decimal? previous)
    {
        var inWindow = stage1Entries
            .Where(entry => value(entry) != null && entry.Date > date.AddDays(-_settings.AverageWeightWindowInDays) && entry.Date <= date)
            .OrderBy(entry => entry.Date)
            .Select(entry => value(entry)!.Value)
            .ToList();
        return inWindow.Count > 0
            ? ExponentialMovingAverage(inWindow, _settings.AverageWeightWindowInDays)
            : previous;
    }

    /// <summary>
    /// The summary of a report: each measure's value on the latest day, and its change over the
    /// last 1, 2, 4 and 12 weeks. Null for an empty report.
    /// </summary>
    public WeightSummary? GetSummary(WeightReport report)
    {
        var latest = report.Entries.LastOrDefault();
        if (latest == null)
        {
            return null;
        }

        var byDate = report.Entries.ToDictionary(e => e.Date);

        SummaryRow Row(Func<Stage2ReportEntry, decimal?> value)
        {
            var now = value(latest);
            decimal? ChangeOver(int weeks) =>
                now != null && byDate.TryGetValue(latest.Date.AddDays(-7 * weeks), out var then) && value(then) is { } previous
                    ? Math.Round(now.Value - previous, 2)
                    : null;
            return new SummaryRow(
                now == null ? null : Math.Round(now.Value, 2),
                ChangeOver(1), ChangeOver(2), ChangeOver(4), ChangeOver(12));
        }

        // A kg figure as a % of that day's average weight.
        Func<Stage2ReportEntry, decimal?> PercentOf(Func<Stage2ReportEntry, decimal?> kg) =>
            e => kg(e) / e.AverageWeight * 100;

        return new WeightSummary(
            latest.Date,
            Row(e => e.AverageWeight),
            Row(e => e.Bmi),
            Row(e => e.AverageFatKg),
            Row(e => e.AverageMuscleKg),
            Row(e => e.LatestBoneKg),
            Row(PercentOf(e => e.AverageFatKg)),
            Row(PercentOf(e => e.AverageMuscleKg)),
            Row(PercentOf(e => e.LatestBoneKg)));
    }

    // Exponentially weighted moving average over an oldest-to-newest ordered list, so recent
    // measurements count for more than older ones. alpha = 2/(N+1) ties the decay to the window
    // length, keeping each report period (1/2/4/12 week) distinctly responsive.
    private static decimal ExponentialMovingAverage(IList<decimal> ordered, int windowInDays)
    {
        var alpha = 2m / (windowInDays + 1);
        var average = ordered[0];
        for (var i = 1; i < ordered.Count; i++)
        {
            average = alpha * ordered[i] + (1 - alpha) * average;
        }
        return average;
    }

    private decimal CalculateLastNWeekChange(List<Stage2ReportEntry> stage2Entries, DateOnly date, decimal movingAverageWeight, int weeks)
    {
        var lastWeeksEntry = stage2Entries.SingleOrDefault(e => e.Date == date.AddDays(-7 * weeks));

        var weeksChange = lastWeeksEntry != null
            ? Math.Round(movingAverageWeight - lastWeeksEntry.AverageWeight, 2)
            : 0;
        return weeksChange;
    }
}