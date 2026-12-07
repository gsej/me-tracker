namespace Api.Controllers.Models;

public class UserEntity
{
    public UserEntity()
    {
    }

    public UserEntity(string userId, int heightInCm, bool isAdmin = false)
    {
        UserId = userId;
        HeightInCm = heightInCm;
        IsAdmin = isAdmin;
    }

    public string UserId { get; init; } = null!;

    public int HeightInCm { get; set; }

    /// <summary>Admins can view and change every user (see UserController).</summary>
    public bool IsAdmin { get; set; }
}
