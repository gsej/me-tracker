using System.ComponentModel.DataAnnotations;

namespace Api.Controllers.Models;

public record CreateWeightRecordRequest(
    DateTime Date,
    decimal Weight,
    [MaxLength(200)] string? Comment = null,
    bool Important = false,
    // Optional body fat reading, as the % the scale displays; stored as kg (see WeightController).
    [Range(1.0, 75.0)] decimal? BodyFatPercent = null,
    // Optional bone mass reading (kg) — taken only occasionally; independent of fat.
    [Range(0.5, 10.0)] decimal? BoneKg = null);
