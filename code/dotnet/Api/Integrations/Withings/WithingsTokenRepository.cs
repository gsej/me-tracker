using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Api.Integrations.Withings;

/// <summary>
/// Stores each me-tracker user's Withings tokens, one row per user. Owns its own table, so the
/// integration needs no changes to the rest of the schema. Not part of backup/restore: after a
/// restore to a fresh database, users simply connect again.
/// </summary>
public class WithingsTokenRepository
{
    private readonly string _connectionString;

    public WithingsTokenRepository(string connectionString)
    {
        _connectionString = connectionString;
        EnsureTableExists();
    }

    private void EnsureTableExists()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();
        var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS WithingsTokens (
                UserId TEXT NOT NULL PRIMARY KEY,
                WithingsUserId TEXT NOT NULL,
                AccessToken TEXT NOT NULL,
                RefreshToken TEXT NOT NULL,
                ExpiresAt TEXT NOT NULL
            )
            """;
        command.ExecuteNonQuery();
    }

    public async Task<WithingsTokens?> GetAsync(string userId)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var command = connection.CreateCommand();
        command.CommandText = """
            SELECT WithingsUserId, AccessToken, RefreshToken, ExpiresAt
            FROM WithingsTokens WHERE UserId = $userId
            """;
        command.Parameters.AddWithValue("$userId", userId);

        using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
        {
            return null;
        }

        return new WithingsTokens(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    /// <summary>Inserts or replaces the user's tokens.</summary>
    public async Task SaveAsync(string userId, WithingsTokens tokens)
    {
        using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync();
        var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO WithingsTokens (UserId, WithingsUserId, AccessToken, RefreshToken, ExpiresAt)
            VALUES ($userId, $withingsUserId, $accessToken, $refreshToken, $expiresAt)
            ON CONFLICT(UserId) DO UPDATE SET
                WithingsUserId = excluded.WithingsUserId,
                AccessToken = excluded.AccessToken,
                RefreshToken = excluded.RefreshToken,
                ExpiresAt = excluded.ExpiresAt
            """;
        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$withingsUserId", tokens.WithingsUserId);
        command.Parameters.AddWithValue("$accessToken", tokens.AccessToken);
        command.Parameters.AddWithValue("$refreshToken", tokens.RefreshToken);
        command.Parameters.AddWithValue("$expiresAt", tokens.ExpiresAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        await command.ExecuteNonQueryAsync();
    }
}
