using Microsoft.Data.Sqlite;

namespace LoginApp;

public sealed record UserRecord(long Id, string UserName, string PasswordHash, long CredentialVersion);

public interface ICredentialStore
{
    Task<UserRecord?> FindAsync(string userName);

    /// <summary>
    /// Replaces the hash only if the record is still at <paramref name="expectedVersion"/>,
    /// and bumps the version in the same statement. Returns false if nothing was updated.
    /// </summary>
    Task<bool> TryReplaceHashAsync(long userId, long expectedVersion, string newHash);
}

public sealed class SqliteCredentialStore(string connectionString) : ICredentialStore
{
    /// <summary>Creates the table if needed and seeds one legacy account if it does not exist yet. Never deletes data.</summary>
    public async Task InitializeAsync(string seedUser, string seedPassword)
    {
        await using var db = await OpenAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS Users (
                Id INTEGER PRIMARY KEY,
                UserName TEXT NOT NULL UNIQUE,
                PasswordHash TEXT NOT NULL,
                CredentialVersion INTEGER NOT NULL);
            INSERT OR IGNORE INTO Users (UserName, PasswordHash, CredentialVersion) VALUES ($u, $h, 1);
            """;
        cmd.Parameters.AddWithValue("$u", seedUser);
        cmd.Parameters.AddWithValue("$h", HybridPasswordHasher.HashLegacy(seedPassword));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<UserRecord?> FindAsync(string userName)
    {
        await using var db = await OpenAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "SELECT Id, UserName, PasswordHash, CredentialVersion FROM Users WHERE UserName = $u";
        cmd.Parameters.AddWithValue("$u", userName);
        await using var r = await cmd.ExecuteReaderAsync();
        return await r.ReadAsync() ? new UserRecord(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetInt64(3)) : null;
    }

    public async Task<bool> TryReplaceHashAsync(long userId, long expectedVersion, string newHash)
    {
        await using var db = await OpenAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = """
            UPDATE Users
            SET PasswordHash = $h, CredentialVersion = CredentialVersion + 1
            WHERE Id = $id AND CredentialVersion = $v
            """;
        cmd.Parameters.AddWithValue("$h", newHash);
        cmd.Parameters.AddWithValue("$id", userId);
        cmd.Parameters.AddWithValue("$v", expectedVersion);
        return await cmd.ExecuteNonQueryAsync() == 1;
    }

    private async Task<SqliteConnection> OpenAsync()
    {
        var db = new SqliteConnection(connectionString);
        await db.OpenAsync();
        return db;
    }
}
