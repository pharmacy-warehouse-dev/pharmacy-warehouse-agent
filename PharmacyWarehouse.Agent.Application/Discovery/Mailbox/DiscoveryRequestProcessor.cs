namespace PharmacyWarehouse.Agent.Application.Discovery.Mailbox;

/// <summary>Worker side: takes ONE request from the mailbox, runs it, writes the result back.</summary>
public sealed class DiscoveryRequestProcessor
{
    private readonly IDiscoveryMailbox _mailbox;
    private readonly DiscoveryService _discovery;
    private readonly DatabaseListingService _listing;
    private readonly PermissionCheckService _permissions;

    public DiscoveryRequestProcessor(
        IDiscoveryMailbox mailbox, DiscoveryService discovery, DatabaseListingService listing,
        PermissionCheckService permissions)
    {
        _mailbox = mailbox;
        _discovery = discovery;
        _listing = listing;
        _permissions = permissions;
    }

    /// <returns>false if the mailbox was empty.</returns>
    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        var request = await _mailbox.TryClaimNextAsync(ct);
        if (request is null) return false;

        try
        {
            var json = request.Type switch
            {
                DiscoveryRequestType.DiscoverServers =>
                    DiscoveryJson.Serialize(await _discovery.ScanAsync(ct)),

                DiscoveryRequestType.ListDatabases =>
                    DiscoveryJson.Serialize(await ListAsync(request.Payload, ct)),

                DiscoveryRequestType.CheckPermissions =>
                    DiscoveryJson.Serialize(await CheckAsync(request.Payload, ct)),

                _ => throw new InvalidOperationException($"Unknown request type {request.Type}.")
            };

            await _mailbox.CompleteAsync(request.Id, json, ct);
        }
        catch (OperationCanceledException)
        {
            // The Agent service is stopping. Don't leave the request hanging as "Processing".
            await _mailbox.FailAsync(request.Id, "The Agent service was stopping.", CancellationToken.None);
            throw;
        }
        catch (Exception ex)
        {
            await _mailbox.FailAsync(request.Id, "Unexpected error: " + ex.Message, CancellationToken.None);
        }

        return true;
    }

    private Task<PermissionCheckResult> CheckAsync(string? payload, CancellationToken ct)
    {
        var selection = payload is null ? null : DiscoveryJson.Deserialize<DatabaseSelection>(payload);
        if (selection is null)
            throw new InvalidOperationException("The CheckPermissions request had no readable payload.");

        return _permissions.CheckAsync(selection, ct);
    }

    private Task<DatabaseListResult> ListAsync(string? payload, CancellationToken ct)
    {
        var request = payload is null ? null : DiscoveryJson.Deserialize<ListDatabasesRequest>(payload);
        if (request is null)
            throw new InvalidOperationException("The ListDatabases request had no readable payload.");

        return _listing.ListAsync(request, ct);
    }
}

/// <summary>
/// A light loop that lives INSIDE the existing Worker (not a new service).
/// Call RunAsync(stoppingToken) next to the existing sync loop.
/// </summary>
public sealed class DiscoveryPollingLoop
{
    private readonly DiscoveryRequestProcessor _processor;
    private readonly TimeSpan _idleDelay;
    private readonly Action<string>? _log;

    public DiscoveryPollingLoop(
        DiscoveryRequestProcessor processor, TimeSpan? idleDelay = null, Action<string>? log = null)
    {
        _processor = processor;
        _idleDelay = idleDelay ?? TimeSpan.FromSeconds(1);
        _log = log;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var didWork = false;

            try
            {
                didWork = await _processor.ProcessNextAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _log?.Invoke("Discovery mailbox error: " + ex.Message);
            }

            if (didWork) continue; // more requests may be waiting

            try { await Task.Delay(_idleDelay, ct); }
            catch (OperationCanceledException) { break; }
        }
    }
}
