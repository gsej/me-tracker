namespace Api.Controllers.Report;

/// <summary>A comment on one of the day's weighings.</summary>
public record ReportComment(string Text, bool Important);

/// <param name="FatKg">Average body fat (kg) over the day's readings that have one; null if none do.</param>
/// <param name="FatReadingsWeight">Average weight of the day's readings that have fat; null if none do.</param>
/// <param name="DayBoneKg">Average bone (kg) over the day's readings that have one; null if none do.</param>
/// <param name="AverageBoneKg">Moving average of bone over the days with a reading, up to this day; null before the first.</param>
/// <param name="MuscleKg">Weight − fat − average bone for the day's fat readings; null without both.</param>
public record Stage1ReportEntry(
    DateOnly Date,
    decimal Weight,
    IReadOnlyList<ReportComment> Comments,
    decimal? FatKg,
    decimal? FatReadingsWeight = null,
    decimal? DayBoneKg = null,
    decimal? AverageBoneKg = null,
    decimal? MuscleKg = null);

public record Stage2ReportEntry(DateOnly Date,
    decimal AverageWeight,
    decimal Bmi,
    IReadOnlyList<ReportComment> Comments,
    // Body fat: a moving average in kg over days with fat readings (carried forward
    // across gaps; null before the first one).
    decimal? AverageFatKg = null,
    // Bone: a moving average like fat, over days with bone readings.
    // Muscle: weight − fat − average bone per day with a fat reading, moving-averaged like fat.
    decimal? AverageBoneKg = null,
    decimal? AverageMuscleKg = null
    );