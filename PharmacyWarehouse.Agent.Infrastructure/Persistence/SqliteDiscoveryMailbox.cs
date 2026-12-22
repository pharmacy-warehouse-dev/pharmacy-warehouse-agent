using System.Globalization;
using Microsoft.Data.Sqlite;
using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;

namespace PharmacyWarehouse.Agent.Infrastructure.Persistence;

/// <summary>
/// The mailbox, stored in the same agent.db the Login already uses.
/// - Secrets (passwords) are encrypted with the same ISecretProtector as the tokens.
/// - A secret is erased as soon as the request is completed, failed or cancelled.
/// - Old requests are purged, so nothing piles up and no result is kept longer than a few minutes.
/// </summary>
public sealed class SqliteDiscoveryMailbox : IDiscoveryMailbox
{
    private static readonly TimeSpan Retention = TimeSpan.FromMinutes(10);

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS DiscoveryRequests (
            Id TEXT PRIMARY KEY,
            Type TEXT NOT NULL,
            Status TEXT NOT NULL,
            EncryptedPayload TEXT NULL,
            ResultJson TEXT NULL,
            Error TEXT NULL,
            CreatedAt TEXT NOT NULL,
            ClaimedAt TEXT NULL,
            CompletedAt TEXT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_DiscoveryRequests_Status ON DiscoveryRequests (Status, CreatedAt);
        """;

    private readonly ISecretProtector _secrets;
    private readonly Func<SqliteConnection> _open;

    /// <param name="openConnection">Must return an OPEN connection. Default: the real agent.db. Tests pass a temp file.</param>
    public SqliteDiscoveryMailbox(ISecretProtector secrets, Func<SqliteConnection>? openConnection = null)
    {
        _secrets = secrets;
        _open = openConnection ?? SqliteDatabaseInitializer.Open;
    }

    public async Task<Guid> EnqueueAsync(DiscoveryRequestType type, string? secretPayload, CancellationToken ct)
    {
        await using var conn = await OpenWithSchemaAsync(ct);

        // Housekeeping: drop anything old (also removes leftovers if the Worker crashed mid-request).
        await using (var purge = conn.CreateCommand())
        {
            purge.CommandText = "DELETE FROM DiscoveryRequests WHERE CreatedAt < @cutoff;";
            purge.Parameters.AddWithValue("@cutoff", Stamp(DateTime.UtcNow - Retention));
            await purge.ExecuteNonQueryAsync(ct);
        }

        var id = Guid.NewGuid();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO DiscoveryRequests (Id, Type, Status, EncryptedPayload, CreatedAt)
            VALUES (@id, @type, @status, @payload, @now);
            """;
        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.Parameters.AddWithValue("@type", type.ToString());
        cmd.Parameters.AddWithValue("@status", DiscoveryRequestStatus.Pending.ToString());
        cmd.Parameters.AddWithValue("@payload", secretPayload is null ? DBNull.Value : _secrets.Protect(secretPayload));
        cmd.Parameters.AddWithValue("@now", Stamp(DateTime.UtcNow));
        await cmd.ExecuteNonQueryAsync(ct);

        return id;
    }

    public async Task<ClaimedRequest?> TryClaimNextAsync(CancellationToken ct)
    {
        await using var conn = await OpenWithSchemaAsync(ct);
        await using var cmd = conn.CreateCommand();

        // One statement = atomic: if two readers race, only one UPDATE matches the Pending row.
        cmd.CommandText = """
            UPDATE DiscoveryRequests
            SET Status = 'Processing', ClaimedAt = @now
            WHERE Status = 'Pending'
              AND Id = (SELECT Id FROM DiscoveryRequests WHERE Status = 'Pending' ORDER BY CreatedAt LIMIT 1)
            RETURNING Id, Type, EncryptedPayload;
            """;
        cmd.Parameters.AddWithValue("@now", Stamp(DateTime.UtcNow));

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        var id = Guid.Parse(reader.GetString(0));
        var type = Enum.Parse<DiscoveryRequestType>(reader.GetString(1));
        var payload = reader.IsDBNull(2) ? null : _secrets.Unprotect(reader.GetString(2));

        return new ClaimedRequest(id, type, payload);
    }

    public Task CompleteAsync(Guid id, string resultJson, CancellationToken ct) =>
        FinishAsync(id, DiscoveryRequestStatus.Completed, resultJson, null, ct);

    public Task FailAsync(Guid id, string error, CancellationToken ct) =>
        FinishAsync(id, DiscoveryRequestStatus.Failed, null, error, ct);

    public async Task<RequestSnapshot?> GetAsync(Guid id, CancellationToken ct)
    {
        await using var conn = await OpenWithSchemaAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Type, Status, ResultJson, Error FROM DiscoveryRequests WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        return new RequestSnapshot(
            id,
            Enum.Parse<DiscoveryRequestType>(reader.GetString(0)),
            Enum.Parse<DiscoveryRequestStatus>(reader.GetString(1)),
            reader.IsDBNull(2) ? null : reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3));
    }

    public async Task<bool> CancelIfPendingAsync(Guid id, CancellationToken ct)
    {
        await using var conn = await OpenWithSchemaAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE DiscoveryRequests
            SET Status = 'Cancelled', EncryptedPayload = NULL, CompletedAt = @now
            WHERE Id = @id AND Status = 'Pending';
            """;
        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.Parameters.AddWithValue("@now", Stamp(DateTime.UtcNow));

        return await cmd.ExecuteNonQueryAsync(ct) > 0;
    }

    private async Task FinishAsync(Guid id, DiscoveryRequestStatus status, string? resultJson, string? error, CancellationToken ct)
    {
        await using var conn = await OpenWithSchemaAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE DiscoveryRequests
            SET Status = @status, ResultJson = @result, Error = @error, EncryptedPayload = NULL, CompletedAt = @now
            WHERE Id = @id AND Status = 'Processing';
            """;
        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.Parameters.AddWithValue("@status", status.ToString());
        cmd.Parameters.AddWithValue("@result", resultJson is null ? DBNull.Value : resultJson);
        cmd.Parameters.AddWithValue("@error", error is null ? DBNull.Value : error);
        cmd.Parameters.AddWithValue("@now", Stamp(DateTime.UtcNow));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<SqliteConnection> OpenWithSchemaAsync(CancellationToken ct)
    {
        var conn = _open();
        try
        {
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = Schema; // IF NOT EXISTS: cheap, and works for agent.db files created before this feature
            await cmd.ExecuteNonQueryAsync(ct);
            return conn;
        }
        catch
        {
            await conn.DisposeAsync();
            throw;
        }
    }

    private static string Stamp(DateTime utc) => utc.ToString("O", CultureInfo.InvariantCulture);
}
