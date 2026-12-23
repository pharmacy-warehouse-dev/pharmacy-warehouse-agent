using PharmacyWarehouse.Agent.Application.Discovery;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Application.Schema;

// DatabaseProvider and DatabaseSelection stand for your existing types.
// Rename them to match your code and add the needed using lines.

// One implementation per provider (Infrastructure).
public interface ISchemaReader
{
    DatabaseProvider Provider { get; }

    // Throws on real failure. An empty database returns an empty table list.
    Task<DatabaseSchema> ReadAsync(DatabaseSelection selection, CancellationToken ct);
}

// HTTP call to the platform (Infrastructure).
public interface ISchemaApi
{
    Task<SchemaUploadResult> UploadAsync(DatabaseSchema schema, CancellationToken ct);
}

public sealed record SchemaUploadResult(
    bool Succeeded,
    bool Retryable,     // true: network or 5xx. false: the backend rejected the data
    string? Error);

// SQLite table in agent.db (Infrastructure).
public interface ISchemaSyncStore
{
    Task<SchemaSyncState?> GetAsync(CancellationToken ct);

    // A new selection was saved: status Pending, attempts 0.
    Task MarkPendingAsync(CancellationToken ct);

    Task MarkSentAsync(long Revision, string schemaHash, CancellationToken ct);

    // Temporary problem: stays Pending, try again later.
    Task MarkRetryAsync(long Revision, string error, DateTimeOffset nextAttemptAt, CancellationToken ct);

    // Permanent problem: stop until the user acts.
    Task MarkFailedAsync(long Revision, string error, CancellationToken ct);
}

public sealed record SchemaSyncState( 
    SchemaSyncStatus Status,
    string? LastSentHash,
    int Attempts,
    DateTimeOffset? NextAttemptAt,
    string? LastError,
    long Revision);

public enum SchemaSyncStatus
{
    Pending,
    Sent,
    Failed
}

