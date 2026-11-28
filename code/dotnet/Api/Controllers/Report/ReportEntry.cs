namespace Api.Controllers.Report;

/// <summary>A comment on one of the day's weighings.</summary>
public record ReportComment(string Text, bool Important);

/// <param name="FatKg">Average body fat (kg) over the day's readings that have one; null if none do.</param>
/// <param name="FatPercent">That day's body fat as a % of the weight of the same readings; null if none.</param>
/// <param name="FatReadingsWeight">Average weight of the day's readings that have fat; null if none do.</param>
/// <param name="DayBoneKg">Average bone (kg) over the day's readings that have one; null if none do.</param>
/// <param name="LatestBoneKg">The most recent bone reading on or before this day; null before the first.</param>
/// <param name="MuscleKg">Weight − fat − latest bone for the day's fat readings; null without both.</param>
public record Stage1ReportEntry(
    DateOnly Date,
    decimal Weight,
    IReadOnlyList<ReportComment> Comments,
    decimal? FatKg,
    decimal? FatPercent,
    decimal? FatReadingsWeight = null,
    decimal? DayBoneKg = null,
    decimal? LatestBoneKg = null,
    decimal? MuscleKg = null);

public record Stage2ReportEntry(DateOnly Date, 
    decimal? RecordedWeight, 
    decimal AverageWeight, 
    decimal Bmi, 
    decimal OneWeekChange,
    decimal TwoWeekChange,
    decimal FourWeekChange,
    decimal TwelveWeekChange,
    IReadOnlyList<ReportComment> Comments,
    // Body fat: that day's % (null on days without a fat reading), and a moving average in kg
    // over days with fat readings (carried forward across gaps; null before the first one).
    decimal? RecordedFatPercent = null,
    decimal? AverageFatKg = null,
    // Bone: the most recent reading on or before this day (never averaged — readings are rare).
    // Muscle: weight − fat − bone per day with a fat reading, moving-averaged like fat.
    decimal? LatestBoneKg = null,
    decimal? AverageMuscleKg = null
    );