using Api.Controllers.Models;
using Api.DataAccess;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;

namespace Tests.DataAccess;

public class UserRepositoryTests : IDisposable
{
    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"user-repo-tests-{Guid.NewGuid():N}.db");
    private readonly UserRepository _repository;

    public UserRepositoryTests()
    {
        _repository = new UserRepository($"Data Source={_dbPath}");
    }

    public void Dispose()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    [Fact]
    public async Task AddThenGetById_RoundTripsTheUser()
    {
        await _repository.AddAsync(new UserEntity("alice", 172));

        var loaded = await _repository.GetByIdAsync("alice");

        loaded.Should().NotBeNull();
        loaded!.UserId.Should().Be("alice");
        loaded.HeightInCm.Should().Be(172);
    }

    [Fact]
    public async Task GetByIdAsync_ForUnknownUser_ReturnsNull()
    {
        var loaded = await _repository.GetByIdAsync("nobody");

        loaded.Should().BeNull();
    }

    [Fact]
    public async Task EnsureExistsAsync_ForUnknownUser_CreatesRowWithGivenHeight()
    {
        await _repository.EnsureExistsAsync("alice", 1000);

        var loaded = await _repository.GetByIdAsync("alice");
        loaded.Should().NotBeNull();
        loaded!.HeightInCm.Should().Be(1000);
    }

    [Fact]
    public async Task EnsureExistsAsync_ForExistingUser_LeavesHeightUnchanged()
    {
        await _repository.AddAsync(new UserEntity("alice", 172));

        await _repository.EnsureExistsAsync("alice", 1000);

        var loaded = await _repository.GetByIdAsync("alice");
        loaded!.HeightInCm.Should().Be(172);
    }
    [Fact]
    public async Task NewUser_IsNotAdmin()
    {
        await _repository.AddAsync(new UserEntity("alice", 172));

        var loaded = await _repository.GetByIdAsync("alice");
        loaded!.IsAdmin.Should().BeFalse();
        loaded.WithingsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Constructor_AddsIsAdminToADatabaseFromBeforeAdmins()
    {
        var oldDbPath = Path.Combine(Path.GetTempPath(), $"user-repo-old-{Guid.NewGuid():N}.db");
        try
        {
            using (var connection = new SqliteConnection($"Data Source={oldDbPath}"))
            {
                connection.Open();
                var command = connection.CreateCommand();
                command.CommandText = """
                    CREATE TABLE Users (UserId TEXT NOT NULL PRIMARY KEY, HeightInCm INTEGER NOT NULL);
                    INSERT INTO Users (UserId, HeightInCm) VALUES ('alice', 172);
                    """;
                command.ExecuteNonQuery();
            }
            SqliteConnection.ClearAllPools();

            var repository = new UserRepository($"Data Source={oldDbPath}");

            var loaded = await repository.GetByIdAsync("alice");
            loaded!.HeightInCm.Should().Be(172);
            loaded.IsAdmin.Should().BeFalse();
            loaded.WithingsEnabled.Should().BeFalse();
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(oldDbPath)) File.Delete(oldDbPath);
        }
    }

    [Fact]
    public async Task UpdateAsync_ChangesHeightAndFlags()
    {
        await _repository.AddAsync(new UserEntity("alice", 172));

        var updated = await _repository.UpdateAsync(new UserEntity("alice", 180, isAdmin: true, withingsEnabled: true));

        updated.Should().BeTrue();
        var loaded = await _repository.GetByIdAsync("alice");
        loaded!.HeightInCm.Should().Be(180);
        loaded.IsAdmin.Should().BeTrue();
        loaded.WithingsEnabled.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_ForUnknownUser_ReturnsFalse()
    {
        var updated = await _repository.UpdateAsync(new UserEntity("nobody", 180));

        updated.Should().BeFalse();
    }

    [Fact]
    public async Task EnsureInitialAdminAsync_OnEmptyDatabase_CreatesTheUserAsAdmin()
    {
        var promoted = await _repository.EnsureInitialAdminAsync("alice", 1000);

        promoted.Should().BeTrue();
        var loaded = await _repository.GetByIdAsync("alice");
        loaded!.IsAdmin.Should().BeTrue();
        loaded.HeightInCm.Should().Be(1000);
    }

    [Fact]
    public async Task EnsureInitialAdminAsync_WithNoAdmins_PromotesExistingUserKeepingHeight()
    {
        await _repository.AddAsync(new UserEntity("alice", 172));

        var promoted = await _repository.EnsureInitialAdminAsync("alice", 1000);

        promoted.Should().BeTrue();
        var loaded = await _repository.GetByIdAsync("alice");
        loaded!.IsAdmin.Should().BeTrue();
        loaded.HeightInCm.Should().Be(172);
    }

    [Fact]
    public async Task EnsureInitialAdminAsync_WhenAnAdminExists_ChangesNothing()
    {
        await _repository.AddAsync(new UserEntity("bob", 180, isAdmin: true));

        var promoted = await _repository.EnsureInitialAdminAsync("alice", 1000);

        promoted.Should().BeFalse();
        (await _repository.GetByIdAsync("alice")).Should().BeNull();
        (await _repository.AnyAdminAsync()).Should().BeTrue();
    }
}
