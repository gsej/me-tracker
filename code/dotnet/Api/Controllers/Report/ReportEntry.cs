namespace Api.Controllers.Report;

/// <summary>A comment on one of the day's weighings.</summary>
public record ReportComment(string Text, bool Important);

/// <param name="FatKg">Average body fat (kg) over the day's readings that have one; null if none do.</param>
/// <param name="FatPercent">That day's body fat as a % of the weight of the same readings; null if none.</param>
public record Stage1ReportEntry(DateOnly Date, decimal Weight, IReadOnlyList<ReportComment> Comments, decimal? FatKg, decimal? FatPercent);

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
    decimal? AverageFatKg = null
    );