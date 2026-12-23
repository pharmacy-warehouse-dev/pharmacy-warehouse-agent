using PharmacyWarehouse.Agent.Application.Discovery;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Application.Schema;

// Add using lines for your existing IDatabaseSelectionStore,
// DatabaseSelection and AccessLevel types.
public sealed class SchemaSyncService
{
    private static readonly JsonSerializerOptions HashOptions =
        new() { Converters = { new JsonStringEnumConverter() } };

    private readonly ISchemaSyncStore _syncStore;
    private readonly IDatabaseSelectionStore _selectionStore;
    private readonly IEnumerable<ISchemaReader> _readers;
    private readonly ISchemaApi _api;
    private readonly Func<DatabaseSelection, CancellationToken, Task<AccessLevel>> _checkAccess;
    private readonly TimeProvider _clock;

    public SchemaSyncService(
        ISchemaSyncStore syncStore,
        IDatabaseSelectionStore selectionStore,
        IEnumerable<ISchemaReader> readers,
        ISchemaApi api,
        Func<DatabaseSelection, CancellationToken, Task<AccessLevel>> checkAccess,
        TimeProvider clock)
    {
        _syncStore = syncStore;
        _selectionStore = selectionStore;
        _readers = readers;
        _api = api;
        _checkAccess = checkAccess;
        _clock = clock;
    }

    // Safe to call often: does nothing unless a send is due.
    public async Task RunOnceAsync(CancellationToken ct)
    {
        var state = await _syncStore.GetAsync(ct);
        if (state is not { Status: SchemaSyncStatus.Pending })
            return;
        if (state.NextAttemptAt > _clock.GetUtcNow())
            return;

        var revision = state.Revision;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));

        try
        {
            var selection = await _selectionStore.GetAsync(timeout.Token);
            if (selection is null)
                return;

            if (await _checkAccess(selection.Selection, timeout.Token) != AccessLevel.ReadWrite)
            {
                await _syncStore.MarkFailedAsync(revision, "Read and write access is required.", ct);
                return;
            }

            var reader = _readers.FirstOrDefault(r => r.Provider == selection.Selection.Provider);
            if (reader is null)
            {
                await _syncStore.MarkFailedAsync(revision, "This database type is not supported yet.", ct);
                return;
            }

            var schema = await reader.ReadAsync(selection.Selection, timeout.Token);
            var hash = Hash(schema);

            if (hash == state.LastSentHash)
            {
                await _syncStore.MarkSentAsync(revision, hash, ct);
                return;
            }

            var result = await _api.UploadAsync(schema, timeout.Token);

            if (result.Succeeded)
                await _syncStore.MarkSentAsync(revision, hash, ct);
            else if (result.Retryable)
                await RetryAsync(state, result.Error ?? "Upload failed.", ct);
            else
                await _syncStore.MarkFailedAsync(revision, result.Error ?? "Upload rejected.", ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw; // the service is stopping: leave it Pending
        }
        catch (Exception ex)
        {
            // Type name only, so connection details never end up in agent.db.
            await RetryAsync(state, ex.GetType().Name, ct);
        }
    }

    // 30 s, 1 min, 2 min, 4 min ... up to 30 min.
    private Task RetryAsync(SchemaSyncState state, string error, CancellationToken ct)
    {
        var seconds = Math.Min(30 * Math.Pow(2, Math.Min(state.Attempts, 6)), 1800);
        var next = _clock.GetUtcNow().AddSeconds(seconds);
        return _syncStore.MarkRetryAsync(state.Revision, error, next, ct);
    }

    private static string Hash(DatabaseSchema schema) =>
        Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(schema, HashOptions)));
}
