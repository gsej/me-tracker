namespace Api.Controllers.Report;

/// <summary>
/// One measure on the summary: its value on the latest day and its change over the last
/// 1, 2, 4 and 12 weeks. A null value or change means there's no data for it (a change is
/// null when there's nothing that far back).
/// </summary>
public record SummaryRow(
    decimal? Now,
    decimal? OneWeekChange,
    decimal? TwoWeekChange,
    decimal? FourWeekChange,
    decimal? TwelveWeekChange);

/// <summary>
/// The latest figures and recent changes. Weight, BMI, fat and muscle are moving averages;
/// bone is the latest reading. The *Percent rows are the kg figures as a % of the average
/// weight, with changes in percentage points.
/// </summary>
public record WeightSummary(
    DateOnly Date,
    SummaryRow Weight,
    SummaryRow Bmi,
    SummaryRow FatKg,
    SummaryRow MuscleKg,
    SummaryRow BoneKg,
    SummaryRow FatPercent,
    SummaryRow MusclePercent,
    SummaryRow BonePercent);
