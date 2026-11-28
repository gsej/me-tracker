using Api.Controllers.Models;
using Api.DataAccess;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Microsoft.Data.Sqlite;

namespace Tests.DataAccess;

public class WeightRepositoryTests : IDisposable
{
    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"weight-repo-tests-{Guid.NewGuid():N}.db");
    private readonly WeightRepository _repository;

    public WeightRepositoryTests()
    {
        _repository = new WeightRepository($"Data Source={_dbPath}");
    }

    public void Dispose()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    [Fact]
    public async Task AddThenGetById_RoundTripsAllFields()
    {
        var id = Guid.NewGuid();
        var date = new DateTime(2025, 1, 15, 6, 30, 0, DateTimeKind.Utc);
        await _repository.AddAsync(new WeightEntity(id, "alice", date, 82.5m, false));

        var loaded = await _repository.GetByIdAsync(id, "alice");

        using var _ = new AssertionScope();
        loaded.Should().NotBeNull();
        loaded!.WeightId.Should().Be(id);
        loaded.UserId.Should().Be("alice");
        loaded.Weight.Should().Be(82.5m);
        loaded.Deleted.Should().BeFalse();
        // Guards the "dates as UTC regardless of server timezone" behaviour.
        loaded.Date.Should().Be(date);
        loaded.Date.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public async Task GetAllAsync_NoArgs_ReturnsAllUsersRecordsIncludingDeleted()
    {
        // The parameterless overload backs the backup endpoint, which must read everything:
        // all users, including soft-deleted rows.
        await _repository.AddAsync(new WeightEntity(Guid.NewGuid(), "alice", new DateTime(2025, 1, 1), 80m, false));
        await _repository.AddAsync(new WeightEntity(Guid.NewGuid(), "alice", new DateTime(2025, 1, 2), 81m, true));
        await _repository.AddAsync(new WeightEntity(Guid.NewGuid(), "bob", new DateTime(2025, 1, 3), 90m, false));

        var all = (await _repository.GetAllAsync()).ToList();

        all.Should().HaveCount(3);
        all.Select(r => r.UserId).Should().Contain(new[] { "alice", "bob" });
        all.Should().Contain(r => r.Deleted);
    }

    [Fact]
    public async Task AddThenGetById_NormalisesUnspecifiedDateToUtc()
    {
        // An Unspecified-kind date is stored and returned as UTC with its clock value intact,
        // enforcing the "dates as UTC regardless of server timezone" invariant.
        var id = Guid.NewGuid();
        var unspecified = new DateTime(2025, 1, 15, 6, 30, 0, DateTimeKind.Unspecified);
        await _repository.AddAsync(new WeightEntity(id, "alice", unspecified, 82.5m, false));

        var loaded = await _repository.GetByIdAsync(id, "alice");

        loaded!.Date.Kind.Should().Be(DateTimeKind.Utc);
        loaded.Date.Should().Be(new DateTime(2025, 1, 15, 6, 30, 0, DateTimeKind.Utc));
    }

    [Fact]
    public async Task AddThenGetById_ConvertsLocalDateToUtc()
    {
        // A Local-kind date is converted (not just relabelled) to the equivalent UTC instant.
        var id = Guid.NewGuid();
        var local = new DateTime(2025, 1, 15, 6, 30, 0, DateTimeKind.Local);
        await _repository.AddAsync(new WeightEntity(id, "alice", local, 82.5m, false));

        var loaded = await _repository.GetByIdAsync(id, "alice");

        loaded!.Date.Kind.Should().Be(DateTimeKind.Utc);
        loaded.Date.Should().Be(local.ToUniversalTime());
    }

    [Fact]
    public async Task GetByIdAsync_DoesNotReturnAnotherUsersRecord()
    {
        var id = Guid.NewGuid();
        await _repository.AddAsync(new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false));

        var asBob = await _repository.GetByIdAsync(id, "bob");

        asBob.Should().BeNull();
    }

    [Fact]
    public async Task GetAllAsync_FiltersByUserAndExcludesDeleted()
    {
        await _repository.AddAsync(new WeightEntity(Guid.NewGuid(), "alice", new DateTime(2025, 1, 1), 80m, false));
        await _repository.AddAsync(new WeightEntity(Guid.NewGuid(), "alice", new DateTime(2025, 1, 2), 81m, true));
        await _repository.AddAsync(new WeightEntity(Guid.NewGuid(), "bob", new DateTime(2025, 1, 3), 90m, false));

        var aliceRecords = (await _repository.GetAllAsync("alice")).ToList();

        aliceRecords.Should().ContainSingle();
        aliceRecords[0].Weight.Should().Be(80m);
    }

    [Fact]
    public async Task DeleteAsync_SoftDeletes_RowRemainsButIsExcludedFromReads()
    {
        var id = Guid.NewGuid();
        var entity = new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false);
        await _repository.AddAsync(entity);

        await _repository.DeleteAsync(entity);

        using var _ = new AssertionScope();
        (await _repository.GetByIdAsync(id, "alice")).Should().BeNull();
        (await _repository.GetAllAsync("alice")).Should().BeEmpty();
        // Still physically present (backup reads everything, including deleted).
        (await _repository.GetAllAsync()).Should().ContainSingle(e => e.WeightId == id && e.Deleted);
    }

    [Fact]
    public async Task HardDeleteAsync_RemovesTheRowEntirely()
    {
        var id = Guid.NewGuid();
        var entity = new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false);
        await _repository.AddAsync(entity);

        await _repository.HardDeleteAsync(entity);

        (await _repository.GetAllAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task AddThenGetById_RoundTripsTheComment()
    {
        var id = Guid.NewGuid();
        await _repository.AddAsync(
            new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false, "after a big lunch"));

        var loaded = await _repository.GetByIdAsync(id, "alice");

        loaded!.Comment.Should().Be("after a big lunch");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task AddAsync_NormalisesEmptyOrWhitespaceCommentToNull(string? comment)
    {
        var id = Guid.NewGuid();
        await _repository.AddAsync(
            new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false, comment));

        var loaded = await _repository.GetByIdAsync(id, "alice");

        loaded!.Comment.Should().BeNull();
    }

    [Fact]
    public async Task AddAsync_TrimsSurroundingWhitespaceFromComment()
    {
        var id = Guid.NewGuid();
        await _repository.AddAsync(
            new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false, "  post-run  "));

        var loaded = await _repository.GetByIdAsync(id, "alice");

        loaded!.Comment.Should().Be("post-run");
    }

    [Fact]
    public async Task UpdateAsync_SetsAndClearsTheComment()
    {
        var id = Guid.NewGuid();
        var entity = new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false);
        await _repository.AddAsync(entity);

        entity.Comment = "felt bloated";
        await _repository.UpdateAsync(entity);
        (await _repository.GetByIdAsync(id, "alice"))!.Comment.Should().Be("felt bloated");

        entity.Comment = null;
        await _repository.UpdateAsync(entity);
        (await _repository.GetByIdAsync(id, "alice"))!.Comment.Should().BeNull();
    }

    [Fact]
    public async Task AddThenGetById_RoundTripsTheImportantFlag()
    {
        var id = Guid.NewGuid();
        await _repository.AddAsync(
            new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false, "started new meds", important: true));

        var loaded = await _repository.GetByIdAsync(id, "alice");

        loaded!.Important.Should().BeTrue();
    }

    [Fact]
    public async Task ImportantIsNeverStoredWithoutAComment()
    {
        var id = Guid.NewGuid();
        await _repository.AddAsync(
            new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false, "  ", important: true));
        (await _repository.GetByIdAsync(id, "alice"))!.Important.Should().BeFalse();

        var entity = (await _repository.GetByIdAsync(id, "alice"))!;
        entity.Comment = "important now";
        entity.Important = true;
        await _repository.UpdateAsync(entity);
        (await _repository.GetByIdAsync(id, "alice"))!.Important.Should().BeTrue();

        // Clearing the comment clears the flag.
        entity.Comment = null;
        await _repository.UpdateAsync(entity);
        (await _repository.GetByIdAsync(id, "alice"))!.Important.Should().BeFalse();
    }

    [Fact]
    public async Task AddThenGetById_RoundTripsFatAndBone()
    {
        var withBoth = Guid.NewGuid();
        var withNeither = Guid.NewGuid();
        await _repository.AddAsync(
            new WeightEntity(withBoth, "alice", new DateTime(2025, 1, 15), 82.5m, false, fatKg: 19.8343m, boneKg: 3.2m));
        await _repository.AddAsync(
            new WeightEntity(withNeither, "alice", new DateTime(2025, 1, 16), 82m, false));

        var both = await _repository.GetByIdAsync(withBoth, "alice");
        var neither = await _repository.GetByIdAsync(withNeither, "alice");

        using var _ = new AssertionScope();
        both!.FatKg.Should().Be(19.8343m);
        both.BoneKg.Should().Be(3.2m);
        neither!.FatKg.Should().BeNull();
        neither.BoneKg.Should().BeNull();
    }

    [Fact]
    public async Task UpdateAsync_PreservesFatAndBone()
    {
        // Editing a comment (the only PUT today) must not drop the fat/bone readings.
        var id = Guid.NewGuid();
        await _repository.AddAsync(
            new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false, fatKg: 20m, boneKg: 3.2m));

        var entity = (await _repository.GetByIdAsync(id, "alice"))!;
        entity.Comment = "later note";
        await _repository.UpdateAsync(entity);

        var loaded = (await _repository.GetByIdAsync(id, "alice"))!;
        loaded.FatKg.Should().Be(20m);
        loaded.BoneKg.Should().Be(3.2m);
    }

    [Fact]
    public async Task Constructor_AddsCommentColumnToAPreExistingTableWithoutIt()
    {
        // Simulate a database deployed before the Comment column existed: create the
        // old-shape Weights table by hand, then construct the repository against it.
        // The guarded ALTER TABLE must add the column so reads/writes still work.
        var legacyDbPath = Path.Combine(Path.GetTempPath(), $"weight-repo-legacy-{Guid.NewGuid():N}.db");
        try
        {
            using (var connection = new SqliteConnection($"Data Source={legacyDbPath}"))
            {
                connection.Open();
                var create = connection.CreateCommand();
                create.CommandText = """
                    CREATE TABLE Weights (
                        WeightId TEXT NOT NULL PRIMARY KEY,
                        UserId TEXT NOT NULL,
                        Date TEXT NOT NULL,
                        Weight TEXT NOT NULL,
                        Deleted INTEGER NOT NULL DEFAULT 0
                    )
                    """;
                create.ExecuteNonQuery();
            }

            var repository = new WeightRepository($"Data Source={legacyDbPath}");
            // A second construction must be a no-op (column already present).
            _ = new WeightRepository($"Data Source={legacyDbPath}");

            var id = Guid.NewGuid();
            await repository.AddAsync(
                new WeightEntity(id, "alice", new DateTime(2025, 1, 15), 82.5m, false, "migrated fine"));

            (await repository.GetByIdAsync(id, "alice"))!.Comment.Should().Be("migrated fine");

            // The Important column is added too, and works.
            var importantId = Guid.NewGuid();
            await repository.AddAsync(
                new WeightEntity(importantId, "alice", new DateTime(2025, 1, 16), 82m, false, "key day", important: true));
            (await repository.GetByIdAsync(importantId, "alice"))!.Important.Should().BeTrue();

            // So are FatKg and BoneKg.
            var fatId = Guid.NewGuid();
            await repository.AddAsync(
                new WeightEntity(fatId, "alice", new DateTime(2025, 1, 17), 82m, false, fatKg: 20m, boneKg: 3.2m));
            var withFat = (await repository.GetByIdAsync(fatId, "alice"))!;
            withFat.FatKg.Should().Be(20m);
            withFat.BoneKg.Should().Be(3.2m);
        }
        finally
        {
            if (File.Exists(legacyDbPath)) File.Delete(legacyDbPath);
        }
    }
}
