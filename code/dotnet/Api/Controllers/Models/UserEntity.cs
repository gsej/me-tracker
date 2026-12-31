namespace Api.Controllers.Models;

public class UserEntity
{
    public UserEntity()
    {
    }

    public UserEntity(string userId, int heightInCm, bool isAdmin = false, bool withingsEnabled = false,
        string? oidcSubject = null)
    {
        UserId = userId;
        HeightInCm = heightInCm;
        IsAdmin = isAdmin;
        WithingsEnabled = withingsEnabled;
        OidcSubject = oidcSubject;
    }

    public string UserId { get; init; } = null!;

    public int HeightInCm { get; set; }

    /// <summary>Admins can view and change every user (see UserController).</summary>
    public bool IsAdmin { get; set; }

    /// <summary>Whether the user may use the Withings integration (set by an admin).</summary>
    public bool WithingsEnabled { get; set; }

    /// <summary>Their permanent ID in Keycloak; null until they first sign in there.</summary>
    public string? OidcSubject { get; init; }
}
