using System.Globalization;
using Microsoft.Data.Sqlite;
using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Application.Discovery;
using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;

namespace PharmacyWarehouse.Agent.Infrastructure.Persistence;

/// <summary>
/// Saves the user's final choice in agent.db (one row, Id = 1: the Agent works with ONE database).
/// The username/password are encrypted with the same ISecretProtector as the login tokens,
/// so the Worker (SYSTEM) can read them later but a person opening agent.db cannot.
/// </summary>
public sealed class SqliteDatabaseSelectionStore : IDatabaseSelectionStore
{
    private const string Schema = """
        CREATE TABLE IF NOT EXISTS DatabaseSelection (
            Id INTEGER PRIMARY KEY CHECK (Id = 1),
            Provider TEXT NOT NULL,
            Location TEXT NOT NULL,
            DatabaseName TEXT NULL,
            EncryptedCredentials TEXT NULL,
            AccessLevel TEXT NOT NULL,
            VerifiedAt TEXT NOT NULL
        );
        """;

    private readonly ISecretProtector _secrets;
    private readonly Func<SqliteConnection> _open;

    /// <param name="openConnection">Must return an OPEN connection. Default: the real agent.db. Tests pass a temp file.</param>
    public SqliteDatabaseSelectionStore(ISecretProtector secrets, Func<SqliteConnection>? openConnection = null)
    {
        _secrets = secrets;
        _open = openConnection ?? SqliteDatabaseInitializer.Open;
    }

    public async Task SaveAsync(VerifiedSelection s, CancellationToken ct)
    {
        await using var conn = await OpenWithSchemaAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO DatabaseSelection (Id, Provider, Location, DatabaseName, EncryptedCredentials, AccessLevel, VerifiedAt)
            VALUES (1, @provider, @location, @db, @creds, @level, @at)
            ON CONFLICT(Id) DO UPDATE SET
                Provider = excluded.Provider,
                Location = excluded.Location,
                DatabaseName = excluded.DatabaseName,
                EncryptedCredentials = excluded.EncryptedCredentials,
                AccessLevel = excluded.AccessLevel,
                VerifiedAt = excluded.VerifiedAt;
            """;
        cmd.Parameters.AddWithValue("@provider", s.Selection.Provider.ToString());
        cmd.Parameters.AddWithValue("@location", s.Selection.Location);
        cmd.Parameters.AddWithValue("@db", s.Selection.DatabaseName is null ? DBNull.Value : s.Selection.DatabaseName);
        cmd.Parameters.AddWithValue("@creds", s.Selection.Credentials is null
            ? DBNull.Value
            : _secrets.Protect(DiscoveryJson.Serialize(s.Selection.Credentials)));
        cmd.Parameters.AddWithValue("@level", s.Level.ToString());
        cmd.Parameters.AddWithValue("@at", s.VerifiedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<VerifiedSelection?> GetAsync(CancellationToken ct)
    {
        await using var conn = await OpenWithSchemaAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Provider, Location, DatabaseName, EncryptedCredentials, AccessLevel, VerifiedAt
            FROM DatabaseSelection WHERE Id = 1;
            """;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        DatabaseCredentials? credentials = reader.IsDBNull(3)
            ? null
            : DiscoveryJson.Deserialize<DatabaseCredentials>(_secrets.Unprotect(reader.GetString(3)));

        var selection = new DatabaseSelection(
            Enum.Parse<DatabaseProvider>(reader.GetString(0)),
            reader.GetString(1),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            credentials);

        return new VerifiedSelection(
            selection,
            Enum.Parse<AccessLevel>(reader.GetString(4)),
            DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));
    }

    private async Task<SqliteConnection> OpenWithSchemaAsync(CancellationToken ct)
    {
        var conn = _open();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = Schema; // IF NOT EXISTS: also works for an agent.db created before this feature
            await cmd.ExecuteNonQueryAsync(ct);
            return conn;
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }
    }
}
