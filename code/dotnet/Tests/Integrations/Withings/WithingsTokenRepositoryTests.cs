using Api.DataAccess;
using Api.Integrations.Withings;
using AwesomeAssertions;

namespace Tests.Integrations.Withings;

public class WithingsTokenRepositoryTests : IDisposable
{
    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"withings-token-tests-{Guid.NewGuid():N}.db");
    private readonly WithingsTokenRepository _repository;

    private static readonly WithingsTokens AliceTokens =
        new("111", "access-a", "refresh-a", new DateTimeOffset(2026, 12, 2, 11, 0, 0, TimeSpan.Zero));

    public WithingsTokenRepositoryTests()
    {
        DatabaseMigrator.Migrate($"Data Source={_dbPath}");
        _repository = new WithingsTokenRepository($"Data Source={_dbPath}");
    }

    public void Dispose()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    [Fact]
    public async Task SaveThenGet_RoundTripsTheTokens()
    {
        await _repository.SaveAsync("alice", AliceTokens);

        var loaded = await _repository.GetAsync("alice");

        loaded.Should().Be(AliceTokens);
    }

    [Fact]
    public async Task Save_ReplacesTheUsersExistingTokens()
    {
        await _repository.SaveAsync("alice", AliceTokens);
        var refreshed = AliceTokens with { AccessToken = "access-a2", RefreshToken = "refresh-a2" };

        await _repository.SaveAsync("alice", refreshed);

        (await _repository.GetAsync("alice")).Should().Be(refreshed);
    }

    [Fact]
    public async Task Get_ForAUserWithNoTokens_ReturnsNull()
    {
        await _repository.SaveAsync("alice", AliceTokens);

        (await _repository.GetAsync("bob")).Should().BeNull();
    }

    [Fact]
    public async Task Get_ReturnsTheExpiryInUtc()
    {
        var local = AliceTokens with { ExpiresAt = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.FromHours(1)) };
        await _repository.SaveAsync("alice", local);

        var loaded = await _repository.GetAsync("alice");

        loaded!.ExpiresAt.Should().Be(local.ExpiresAt);
        loaded.ExpiresAt.Offset.Should().Be(TimeSpan.Zero);
    }
}
