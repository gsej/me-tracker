using Api.Controllers.Models;
using Api.DataAccess;
using Api.Filters;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers;

[ApiController]
[Route("api/backup")]
[ServiceFilter(typeof(ApiKeyAuthFilter))]
// A backup is every user's data and a restore replaces it, so both are admin-only.
[ServiceFilter(typeof(AdminFilter))]
public class BackupController : ControllerBase
{
    private readonly UserRepository _userRepository;
    private readonly WeightRepository _weightRepository;

    public BackupController(UserRepository userRepository, WeightRepository weightRepository)
    {
        _userRepository = userRepository;
        _weightRepository = weightRepository;
    }

    [HttpGet]
    public async Task<Backup> GetBackup()
    {
        var users = (await _userRepository.GetAllAsync())
            .Select(entity => new User(entity.UserId, entity.HeightInCm, entity.IsAdmin, entity.WithingsEnabled, entity.OidcSubject));

        var weightRecords = (await _weightRepository.GetAllAsync())
            .Select(entity => new WeightRecord(
                entity.WeightId,
                entity.UserId,
                entity.Date,
                entity.Weight,
                entity.Deleted,
                entity.Comment,
                entity.Important,
                entity.FatKg,
                entity.BoneKg))
            .OrderBy(record => record.Date);

        var manages = await _userRepository.GetManagesAsync();

        return new Backup(users, weightRecords, manages);
    }

    [HttpPost("restore")]
    public async Task<IActionResult> Restore([FromBody] Backup? backup)
    {
        // A restore is a full snapshot, so both sections are required.
        if (backup?.Users == null || backup.WeightRecords == null)
            return BadRequest("No records provided");

        // Backups from before a flag existed don't have it; those users keep their current value.
        var currentUsers = (await _userRepository.GetAllAsync())
            .ToDictionary(entity => entity.UserId);
        // The same goes for the link to their Keycloak user, unless the backup gives that to someone else.
        var backupSubjects = backup.Users.Select(user => user.oidcSubject).ToHashSet();
        // Likewise, a backup from before "manages" existed keeps the current relationships.
        var manages = backup.Manages ?? await _userRepository.GetManagesAsync();

        // Wipe everything, then re-insert users before weights.
        foreach (var entity in await _weightRepository.GetAllAsync())
        {
            await _weightRepository.HardDeleteAsync(entity);
        }
        await _userRepository.DeleteAllManagesAsync();
        foreach (var entity in await _userRepository.GetAllAsync())
        {
            await _userRepository.HardDeleteAsync(entity);
        }

        foreach (var user in backup.Users)
        {
            var current = currentUsers.GetValueOrDefault(user.UserId);
            var isAdmin = user.isAdmin ?? current?.IsAdmin ?? false;
            var withingsEnabled = user.withingsEnabled ?? current?.WithingsEnabled ?? false;
            var subject = user.oidcSubject
                          ?? (backupSubjects.Contains(current?.OidcSubject) ? null : current?.OidcSubject);
            await _userRepository.AddAsync(
                new UserEntity(user.UserId, user.heightInCm, isAdmin, withingsEnabled, subject));
        }
        // Only relationships between users in the restored set; a self-relationship is meaningless.
        var restoredUserIds = backup.Users.Select(user => user.UserId).ToHashSet();
        foreach (var pair in manages.Where(pair =>
                     pair.ManagerUserId != pair.ManagedUserId
                     && restoredUserIds.Contains(pair.ManagerUserId)
                     && restoredUserIds.Contains(pair.ManagedUserId)))
        {
            await _userRepository.AddManagesAsync(pair.ManagerUserId, pair.ManagedUserId);
        }
        foreach (var weightRecord in backup.WeightRecords)
        {
            await _weightRepository.AddAsync(new WeightEntity(
                weightRecord.WeightId == Guid.Empty ? Guid.NewGuid() : weightRecord.WeightId,
                weightRecord.UserId,
                weightRecord.Date,
                weightRecord.Weight,
                weightRecord.Deleted,
                weightRecord.Comment,
                weightRecord.Important,
                weightRecord.FatKg,
                weightRecord.BoneKg));
        }

        return Ok();
    }
}
