namespace Api.Controllers.Models;

/// <summary>
/// A full-database snapshot: all users, all weight records (including soft-deleted) and every
/// "manages" relationship. <paramref name="Manages"/> is null in backups made before
/// relationships existed; a restore then keeps the current relationships. Withings tokens are
/// deliberately not included.
/// </summary>
public record Backup(
    IEnumerable<User>? Users,
    IEnumerable<WeightRecord>? WeightRecords,
    IEnumerable<ManagesRecord>? Manages = null);
