namespace Api.Controllers.Models;

/// <summary>
/// A user in a backup. <paramref name="isAdmin"/> and <paramref name="withingsEnabled"/> are
/// null in backups made before those flags existed; a restore then keeps the user's current flag.
/// <paramref name="oidcSubject"/> is the user's Keycloak ID; null keeps the current link.
/// </summary>
public record User(
    string UserId,
    int heightInCm,
    bool? isAdmin = null,
    bool? withingsEnabled = null,
    string? oidcSubject = null);
