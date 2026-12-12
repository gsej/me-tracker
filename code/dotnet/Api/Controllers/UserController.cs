using Api.Controllers.Models;
using Api.DataAccess;
using Api.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

/// <summary>
/// A user as the API returns it, to the user themselves or to an admin. <see cref="Manages"/>
/// lists the users this user manages; <see cref="ManagedBy"/> the users who manage them.
/// </summary>
public record UserDetails(
    string UserId,
    int HeightInCm,
    bool IsAdmin,
    bool WithingsEnabled,
    IReadOnlyList<string> Manages,
    IReadOnlyList<string> ManagedBy)
{
    public static UserDetails From(UserEntity entity, IEnumerable<ManagesRecord> manages)
    {
        var all = manages.ToList();
        return new(
            entity.UserId,
            entity.HeightInCm,
            entity.IsAdmin,
            entity.WithingsEnabled,
            all.Where(m => m.ManagerUserId == entity.UserId).Select(m => m.ManagedUserId).ToList(),
            all.Where(m => m.ManagedUserId == entity.UserId).Select(m => m.ManagerUserId).ToList());
    }
}

public record UpdateUserRequest(int HeightInCm, bool IsAdmin, bool WithingsEnabled);

/// <summary>
/// <c>/api/me</c>: the user the request acts as, plus who is really calling. <see cref="RealUserId"/>
/// is null unless acting as a managed user; <see cref="CanActAs"/> is the real caller's managed
/// users, so a client can offer the switch whoever it is currently acting as.
/// </summary>
public record MeDetails(
    string UserId,
    int HeightInCm,
    bool IsAdmin,
    bool WithingsEnabled,
    IReadOnlyList<string> Manages,
    IReadOnlyList<string> ManagedBy,
    string? RealUserId,
    IReadOnlyList<string> CanActAs);

/// <summary>
/// The calling user (<c>/api/me</c>), and, for admins only, every user (<c>/api/users</c>).
/// Users are created by authenticating (see <see cref="ApiKeyAuthFilter"/>), not here.
/// </summary>
[ApiController]
[ServiceFilter(typeof(ApiKeyAuthFilter))]
public class UserController : ControllerBase
{
    private readonly UserRepository _userRepository;

    public UserController(UserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    private string UserId => (string)HttpContext.Items[ApiKeyAuthFilter.UserIdKeyname]!;

    private string? RealUserId => HttpContext.Items[ApiKeyAuthFilter.RealUserIdKeyname] as string;

    [HttpGet("/api/me")]
    public async Task<MeDetails> GetMe()
    {
        // The auth filter guarantees the caller's row exists, and a managed user's row
        // exists because the Manages row names it.
        var user = await _userRepository.GetByIdAsync(UserId);
        var manages = await _userRepository.GetManagesAsync();
        var details = UserDetails.From(user!, manages);
        var realUserId = RealUserId ?? UserId;
        var canActAs = manages.Where(m => m.ManagerUserId == realUserId).Select(m => m.ManagedUserId).ToList();
        return new MeDetails(
            details.UserId, details.HeightInCm, details.IsAdmin, details.WithingsEnabled,
            details.Manages, details.ManagedBy, RealUserId, canActAs);
    }

    [HttpGet("/api/users")]
    [ServiceFilter(typeof(AdminFilter))]
    public async Task<IEnumerable<UserDetails>> GetAll()
    {
        var manages = await _userRepository.GetManagesAsync();
        return (await _userRepository.GetAllAsync()).Select(user => UserDetails.From(user, manages));
    }

    [HttpPut("/api/users/{userId}")]
    [ServiceFilter(typeof(AdminFilter))]
    public async Task<ActionResult<UserDetails>> Update(string userId, UpdateUserRequest request)
    {
        if (request.HeightInCm <= 0)
            return BadRequest("Height must be greater than zero");

        // Stops the last (or only) admin locking everyone out.
        if (userId == UserId && !request.IsAdmin)
            return BadRequest("You can't remove your own admin rights");

        var entity = new UserEntity(userId, request.HeightInCm, request.IsAdmin, request.WithingsEnabled);
        if (!await _userRepository.UpdateAsync(entity))
            return NotFound();

        return UserDetails.From(entity, await _userRepository.GetManagesAsync());
    }

    /// <summary>Makes <paramref name="managerId"/> manage <paramref name="managedId"/>. Idempotent.</summary>
    [HttpPut("/api/users/{managerId}/manages/{managedId}")]
    [ServiceFilter(typeof(AdminFilter))]
    public async Task<ActionResult<UserDetails>> AddManages(string managerId, string managedId)
    {
        if (managerId == managedId)
            return BadRequest("A user can't manage themselves");

        var manager = await _userRepository.GetByIdAsync(managerId);
        if (manager == null || await _userRepository.GetByIdAsync(managedId) == null)
            return NotFound();

        await _userRepository.AddManagesAsync(managerId, managedId);
        return UserDetails.From(manager, await _userRepository.GetManagesAsync());
    }

    /// <summary>Stops <paramref name="managerId"/> managing <paramref name="managedId"/>. Idempotent.</summary>
    [HttpDelete("/api/users/{managerId}/manages/{managedId}")]
    [ServiceFilter(typeof(AdminFilter))]
    public async Task<ActionResult<UserDetails>> RemoveManages(string managerId, string managedId)
    {
        var manager = await _userRepository.GetByIdAsync(managerId);
        if (manager == null)
            return NotFound();

        await _userRepository.RemoveManagesAsync(managerId, managedId);
        return UserDetails.From(manager, await _userRepository.GetManagesAsync());
    }
}
