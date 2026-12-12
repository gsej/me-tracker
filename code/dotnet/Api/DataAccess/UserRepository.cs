using Api.Controllers.Models;
using Microsoft.Data.Sqlite;

namespace Api.DataAccess
{
    public class UserRepository
    {
        private readonly string _connectionString;

        public UserRepository(string connectionString)
        {
            _connectionString = connectionString;
            EnsureTablesExist();
        }

        private void EnsureTablesExist()
        {
            using var connection = new SqliteConnection(_connectionString);
            connection.Open();
            var command = connection.CreateCommand();
            command.CommandText = """
                CREATE TABLE IF NOT EXISTS Users (
                    UserId TEXT NOT NULL PRIMARY KEY,
                    HeightInCm INTEGER NOT NULL
                )
                """;
            command.ExecuteNonQuery();

            AddColumnIfMissing(connection, "IsAdmin", "INTEGER NOT NULL DEFAULT 0");
            AddColumnIfMissing(connection, "WithingsEnabled", "INTEGER NOT NULL DEFAULT 0");

            // One row per "manager manages managed" pair, set by an admin.
            var manages = connection.CreateCommand();
            manages.CommandText = """
                CREATE TABLE IF NOT EXISTS Manages (
                    ManagerUserId TEXT NOT NULL,
                    ManagedUserId TEXT NOT NULL,
                    PRIMARY KEY (ManagerUserId, ManagedUserId)
                )
                """;
            manages.ExecuteNonQuery();
        }

        /// <summary>
        /// Adds a column to the Users table if it isn't already present, so an existing
        /// database picks up new columns (see WeightRepository's equivalent).
        /// </summary>
        private static void AddColumnIfMissing(SqliteConnection connection, string columnName, string columnType)
        {
            var pragma = connection.CreateCommand();
            pragma.CommandText = "PRAGMA table_info(Users)";
            using (var reader = pragma.ExecuteReader())
            {
                while (reader.Read())
                {
                    if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
                    {
                        return;
                    }
                }
            }

            var alter = connection.CreateCommand();
            alter.CommandText = $"ALTER TABLE Users ADD COLUMN {columnName} {columnType}";
            alter.ExecuteNonQuery();
        }

        private static UserEntity ReadUserEntity(SqliteDataReader reader) =>
            new(reader.GetString(0), reader.GetInt32(1), reader.GetInt64(2) != 0, reader.GetInt64(3) != 0);

        /// <summary>
        /// Gets all user entries.
        /// </summary>
        public async Task<IEnumerable<UserEntity>> GetAllAsync()
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = "SELECT UserId, HeightInCm, IsAdmin, WithingsEnabled FROM Users ORDER BY UserId";

            var results = new List<UserEntity>();
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                results.Add(ReadUserEntity(reader));
            }
            return results;
        }

        public async Task<UserEntity?> GetByIdAsync(string userId)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = "SELECT UserId, HeightInCm, IsAdmin, WithingsEnabled FROM Users WHERE UserId = $userId";
            command.Parameters.AddWithValue("$userId", userId);

            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return ReadUserEntity(reader);
            }
            return null;
        }

        /// <summary>
        /// Inserts a user row if one does not already exist. Idempotent and safe under
        /// concurrent callers (relies on the UserId primary key), so it can be called on
        /// every authenticated request to guarantee the auth identity has a profile row.
        /// </summary>
        public async Task EnsureExistsAsync(string userId, int defaultHeightInCm)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = "INSERT OR IGNORE INTO Users (UserId, HeightInCm) VALUES ($userId, $heightInCm)";
            command.Parameters.AddWithValue("$userId", userId);
            command.Parameters.AddWithValue("$heightInCm", defaultHeightInCm);
            await command.ExecuteNonQueryAsync();
        }

        public async Task AddAsync(UserEntity entity)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = """
                INSERT INTO Users (UserId, HeightInCm, IsAdmin, WithingsEnabled)
                VALUES ($userId, $heightInCm, $isAdmin, $withingsEnabled)
                """;
            command.Parameters.AddWithValue("$userId", entity.UserId);
            command.Parameters.AddWithValue("$heightInCm", entity.HeightInCm);
            command.Parameters.AddWithValue("$isAdmin", entity.IsAdmin ? 1 : 0);
            command.Parameters.AddWithValue("$withingsEnabled", entity.WithingsEnabled ? 1 : 0);
            await command.ExecuteNonQueryAsync();
        }

        /// <summary>Changes a user's height and flags. Returns false if there is no such user.</summary>
        public async Task<bool> UpdateAsync(UserEntity entity)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = """
                UPDATE Users SET HeightInCm = $heightInCm, IsAdmin = $isAdmin, WithingsEnabled = $withingsEnabled
                WHERE UserId = $userId
                """;
            command.Parameters.AddWithValue("$userId", entity.UserId);
            command.Parameters.AddWithValue("$heightInCm", entity.HeightInCm);
            command.Parameters.AddWithValue("$isAdmin", entity.IsAdmin ? 1 : 0);
            command.Parameters.AddWithValue("$withingsEnabled", entity.WithingsEnabled ? 1 : 0);
            return await command.ExecuteNonQueryAsync() == 1;
        }

        public async Task<bool> AnyAdminAsync()
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = "SELECT EXISTS (SELECT 1 FROM Users WHERE IsAdmin = 1)";
            return (long)(await command.ExecuteScalarAsync())! != 0;
        }

        /// <summary>
        /// Bootstraps the first admin: if no user is an admin, makes <paramref name="userId"/>
        /// one, creating their row (with <paramref name="defaultHeightInCm"/>) if needed. Does
        /// nothing once any admin exists. Returns true if it made <paramref name="userId"/> admin.
        /// </summary>
        public async Task<bool> EnsureInitialAdminAsync(string userId, int defaultHeightInCm)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            using var transaction = connection.BeginTransaction();

            var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = """
                INSERT OR IGNORE INTO Users (UserId, HeightInCm)
                SELECT $userId, $heightInCm
                WHERE NOT EXISTS (SELECT 1 FROM Users WHERE IsAdmin = 1)
                """;
            insert.Parameters.AddWithValue("$userId", userId);
            insert.Parameters.AddWithValue("$heightInCm", defaultHeightInCm);
            await insert.ExecuteNonQueryAsync();

            var promote = connection.CreateCommand();
            promote.Transaction = transaction;
            promote.CommandText = """
                UPDATE Users SET IsAdmin = 1
                WHERE UserId = $userId AND NOT EXISTS (SELECT 1 FROM Users WHERE IsAdmin = 1)
                """;
            promote.Parameters.AddWithValue("$userId", userId);
            var promoted = await promote.ExecuteNonQueryAsync() == 1;

            await transaction.CommitAsync();
            return promoted;
        }

        /// <summary>Deletes a user and any "manages" relationships they are part of.</summary>
        public async Task HardDeleteAsync(UserEntity entity)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = """
                DELETE FROM Manages WHERE ManagerUserId = $userId OR ManagedUserId = $userId;
                DELETE FROM Users WHERE UserId = $userId;
                """;
            command.Parameters.AddWithValue("$userId", entity.UserId);
            await command.ExecuteNonQueryAsync();
        }

        /// <summary>Every "manages" relationship, ordered by manager then managed user.</summary>
        public async Task<IReadOnlyList<ManagesRecord>> GetManagesAsync()
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = "SELECT ManagerUserId, ManagedUserId FROM Manages ORDER BY ManagerUserId, ManagedUserId";

            var results = new List<ManagesRecord>();
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                results.Add(new ManagesRecord(reader.GetString(0), reader.GetString(1)));
            }
            return results;
        }

        /// <summary>Whether <paramref name="managerUserId"/> manages <paramref name="managedUserId"/>.</summary>
        public async Task<bool> ManagesAsync(string managerUserId, string managedUserId)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = """
                SELECT EXISTS (SELECT 1 FROM Manages WHERE ManagerUserId = $manager AND ManagedUserId = $managed)
                """;
            command.Parameters.AddWithValue("$manager", managerUserId);
            command.Parameters.AddWithValue("$managed", managedUserId);
            return (long)(await command.ExecuteScalarAsync())! != 0;
        }

        /// <summary>Records that one user manages another. Idempotent.</summary>
        public async Task AddManagesAsync(string managerUserId, string managedUserId)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = """
                INSERT OR IGNORE INTO Manages (ManagerUserId, ManagedUserId) VALUES ($manager, $managed)
                """;
            command.Parameters.AddWithValue("$manager", managerUserId);
            command.Parameters.AddWithValue("$managed", managedUserId);
            await command.ExecuteNonQueryAsync();
        }

        /// <summary>Removes a "manages" relationship. Does nothing if there isn't one.</summary>
        public async Task RemoveManagesAsync(string managerUserId, string managedUserId)
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM Manages WHERE ManagerUserId = $manager AND ManagedUserId = $managed";
            command.Parameters.AddWithValue("$manager", managerUserId);
            command.Parameters.AddWithValue("$managed", managedUserId);
            await command.ExecuteNonQueryAsync();
        }

        /// <summary>Removes every "manages" relationship (used by restore).</summary>
        public async Task DeleteAllManagesAsync()
        {
            using var connection = new SqliteConnection(_connectionString);
            await connection.OpenAsync();
            var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM Manages";
            await command.ExecuteNonQueryAsync();
        }
    }
}
