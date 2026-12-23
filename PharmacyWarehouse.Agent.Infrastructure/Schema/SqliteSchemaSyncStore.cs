using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Globalization;
using Microsoft.Data.Sqlite;
using PharmacyWarehouse.Agent.Application.Schema;

namespace PharmacyWarehouse.Agent.Infrastructure.Schema;

public sealed class SqliteSchemaSyncStore : ISchemaSyncStore
{
    private readonly string _connectionString;

    public SqliteSchemaSyncStore(string connectionString)
        => _connectionString = connectionString;

    public async Task<SchemaSyncState?> GetAsync(CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT Status, LastSentHash, Attempts, NextAttemptAt, LastError, Revision
            FROM SchemaSync WHERE Id = 1;
            """;

        await using var r = await command.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct))
            return null;

        return new SchemaSyncState(
            Enum.Parse<SchemaSyncStatus>(r.GetString(0)),
            r.IsDBNull(1) ? null : r.GetString(1),
            r.GetInt32(2),
            r.IsDBNull(3) ? null
                : DateTimeOffset.Parse(r.GetString(3), CultureInfo.InvariantCulture),
            r.IsDBNull(4) ? null : r.GetString(4),
            r.GetInt64(5));
    }

    // Every new selection gets a new Revision.
    public Task MarkPendingAsync(CancellationToken ct) => ExecuteAsync("""
        INSERT INTO SchemaSync (Id, Status, Attempts, Revision)
        VALUES (1, 'Pending', 0, 1)
        ON CONFLICT (Id) DO UPDATE SET
            Status = 'Pending', Attempts = 0, NextAttemptAt = NULL,
            LastError = NULL, Revision = Revision + 1;
        """, ct);

    public Task MarkSentAsync(long revision, string schemaHash, CancellationToken ct) => ExecuteAsync("""
        UPDATE SchemaSync SET
            Status = 'Sent', LastSentHash = $hash, NextAttemptAt = NULL, LastError = NULL
        WHERE Id = 1 AND Revision = $revision;
        """, ct, ("$revision", revision), ("$hash", schemaHash));

    public Task MarkRetryAsync(long revision, string error, DateTimeOffset nextAttemptAt, CancellationToken ct) => ExecuteAsync("""
        UPDATE SchemaSync SET
            Attempts = Attempts + 1, NextAttemptAt = $next, LastError = $error
        WHERE Id = 1 AND Revision = $revision;
        """, ct, ("$revision", revision), ("$error", error),
        ("$next", nextAttemptAt.ToString("O", CultureInfo.InvariantCulture)));

    public Task MarkFailedAsync(long revision, string error, CancellationToken ct) => ExecuteAsync("""
        UPDATE SchemaSync SET
            Status = 'Failed', NextAttemptAt = NULL, LastError = $error
        WHERE Id = 1 AND Revision = $revision;
        """, ct, ("$revision", revision), ("$error", error));

    private async Task ExecuteAsync(
        string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync(ct);
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(ct);

        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS SchemaSync (
                Id            INTEGER PRIMARY KEY CHECK (Id = 1),
                Status        TEXT    NOT NULL,
                LastSentHash  TEXT    NULL,
                Attempts      INTEGER NOT NULL,
                NextAttemptAt TEXT    NULL,
                LastError     TEXT    NULL,
                Revision      INTEGER NOT NULL
            );
            """;
        await command.ExecuteNonQueryAsync(ct);
        return connection;
    }
}

