using Api.Controllers.Models;
using Api.DataAccess;
using Api.Integrations.Withings;
using AwesomeAssertions;
using Microsoft.Data.Sqlite;

namespace Tests.DataAccess;

public class DatabaseMigratorTests : IDisposable
{
    private readonly string _dbPath =
        Path.Combine(Path.GetTempPath(), $"migrator-tests-{Guid.NewGuid():N}.db");
    private string ConnectionString => $"Data Source={_dbPath};Pooling=False";

    public void Dispose()
    {
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }

    [Fact]
    public void Migrate_OnANewDatabase_CreatesTheTablesAndRecordsTheScripts()
    {
        DatabaseMigrator.Migrate(ConnectionString);

        Strings("SELECT name FROM sqlite_master WHERE type = 'table'").Should()
            .Contain(["Users", "Manages", "Weights", "WithingsTokens", "SchemaVersions"]);
        AppliedScripts().Select(Path.GetFileNameWithoutExtension).Should().Equal(
            "Api.Migrations.0001_InitialSchema",
            "Api.Migrations.0002_AddUserOidcSubject");
    }

    [Fact]
    public void Migrate_RunTwice_AppliesEachScriptOnce()
    {
        DatabaseMigrator.Migrate(ConnectionString);
        var afterFirst = AppliedScripts();

        DatabaseMigrator.Migrate(ConnectionString);

        AppliedScripts().Should().Equal(afterFirst);
    }

    [Fact]
    public async Task Migrate_OnADatabaseCreatedBeforeDbUp_KeepsItsData()
    {
        // As the repositories left it: the original tables, with the later columns added by ALTER TABLE.
        Execute("""
            CREATE TABLE Users (UserId TEXT NOT NULL PRIMARY KEY, HeightInCm INTEGER NOT NULL);
            ALTER TABLE Users ADD COLUMN IsAdmin INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE Users ADD COLUMN WithingsEnabled INTEGER NOT NULL DEFAULT 0;
            CREATE TABLE Manages (ManagerUserId TEXT NOT NULL, ManagedUserId TEXT NOT NULL,
                PRIMARY KEY (ManagerUserId, ManagedUserId));
            CREATE TABLE Weights (WeightId TEXT NOT NULL PRIMARY KEY, UserId TEXT NOT NULL, Date TEXT NOT NULL,
                Weight TEXT NOT NULL, Deleted INTEGER NOT NULL DEFAULT 0);
            ALTER TABLE Weights ADD COLUMN Comment TEXT;
            ALTER TABLE Weights ADD COLUMN Important INTEGER NOT NULL DEFAULT 0;
            ALTER TABLE Weights ADD COLUMN FatKg TEXT;
            ALTER TABLE Weights ADD COLUMN BoneKg TEXT;
            CREATE TABLE WithingsTokens (UserId TEXT NOT NULL PRIMARY KEY, WithingsUserId TEXT NOT NULL,
                AccessToken TEXT NOT NULL, RefreshToken TEXT NOT NULL, ExpiresAt TEXT NOT NULL);
            INSERT INTO Users VALUES ('alice', 172, 1, 1), ('bob', 180, 0, 0);
            INSERT INTO Manages VALUES ('alice', 'bob');
            INSERT INTO Weights VALUES ('955c82e8-124a-427b-9160-358db7e51e41', 'alice', '2025-01-15T06:30:00.0000000Z',
                '82.5', 0, 'note', 1, '20.1', '3.2');
            INSERT INTO WithingsTokens VALUES ('alice', '111', 'access', 'refresh', '2026-12-02T11:00:00.0000000+00:00');
            """);

        DatabaseMigrator.Migrate(ConnectionString);

        AppliedScripts().Should().HaveCount(2);
        var users = new UserRepository(ConnectionString);
        (await users.GetAllAsync()).Should().BeEquivalentTo(
            [new UserEntity("alice", 172, true, true), new UserEntity("bob", 180)]);
        (await users.GetManagesAsync()).Should().Equal(new ManagesRecord("alice", "bob"));
        var weight = (await new WeightRepository(ConnectionString).GetAllAsync("alice")).Should().ContainSingle().Subject;
        weight.Weight.Should().Be(82.5m);
        weight.Comment.Should().Be("note");
        weight.Important.Should().BeTrue();
        weight.FatKg.Should().Be(20.1m);
        weight.BoneKg.Should().Be(3.2m);
        (await new WithingsTokenRepository(ConnectionString).GetAsync("alice"))!.RefreshToken.Should().Be("refresh");
    }

    [Theory]
    [InlineData("CREATE TABLE Users (UserId TEXT NOT NULL PRIMARY KEY, HeightInCm INTEGER NOT NULL)")]
    [InlineData("CREATE TABLE Weights (WeightId TEXT NOT NULL PRIMARY KEY, UserId TEXT NOT NULL, Date TEXT NOT NULL, Weight TEXT NOT NULL, Deleted INTEGER NOT NULL DEFAULT 0, Comment TEXT)")]
    public void Migrate_OnADatabaseMissingLaterColumns_FailsAndChangesNothing(string createOldTable)
    {
        Execute(createOldTable);

        var act = () => DatabaseMigrator.Migrate(ConnectionString);

        act.Should().Throw<InvalidOperationException>().WithMessage("*0001_InitialSchema*")
            .WithInnerException<SqliteException>().WithMessage("*no such column*");
        Strings("SELECT name FROM sqlite_master WHERE type = 'table' AND name <> 'SchemaVersions'")
            .Should().ContainSingle();
        Strings("SELECT name FROM sqlite_master WHERE name = 'SchemaVersions'")
            .SelectMany(_ => AppliedScripts()).Should().BeEmpty();
    }

    private List<string> AppliedScripts() =>
        Strings("SELECT ScriptName FROM SchemaVersions ORDER BY ScriptName");

    private List<string> Strings(string sql)
    {
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        var results = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) results.Add(reader.GetString(0));
        return results;
    }

    private void Execute(string sql)
    {
        using var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
