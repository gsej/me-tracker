using System.Globalization;

namespace Api.Controllers.Models;

public class WeightEntity
{
    public WeightEntity()
    {
    }

    public WeightEntity(Guid weightId, string userId, DateTime date, decimal weight, bool deleted, string? comment = null, bool important = false, decimal? fatKg = null, decimal? boneKg = null)
    {
        WeightId = weightId;
        UserId = userId;
        Date = date;
        Weight = weight;
        Deleted = deleted;
        Comment = comment;
        Important = important;
        FatKg = fatKg;
        BoneKg = boneKg;
    }

    public Guid WeightId { get; init; }

    public string UserId { get; init; } = null!;

    public DateTime Date { get; init; }

    public bool Deleted { get; set; } = false;

    public decimal Weight { get; set; }

    public string? Comment { get; set; }

    /// <summary>Marks the comment as important (shown in red on the chart). Always false without a comment.</summary>
    public bool Important { get; set; }

    /// <summary>Body fat in kg (entered as a %, converted using this row's weight). Null when not measured.</summary>
    public decimal? FatKg { get; set; }

    /// <summary>Bone mass in kg — an occasional reading, set only via backup/restore for now. Null when not measured.</summary>
    public decimal? BoneKg { get; set; }
}
