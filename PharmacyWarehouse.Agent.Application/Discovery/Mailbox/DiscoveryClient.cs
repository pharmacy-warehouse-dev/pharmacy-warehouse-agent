using System.Diagnostics;
using System.Text.Json;

namespace PharmacyWarehouse.Agent.Application.Discovery.Mailbox;

public enum ClientFailure
{
    None,
    AgentNotRunning,
    TimedOut,
    AgentReportedError
}

public sealed record ClientResult<T>(bool Succeeded, T? Value, ClientFailure Failure, string? Message)
{
    public static ClientResult<T> Ok(T value) => new(true, value, ClientFailure.None, null);
    public static ClientResult<T> Fail(ClientFailure failure, string message) => new(false, default, failure, message);
}

public sealed class DiscoveryClientOptions
{
    /// <summary>How long a request may stay Pending before we decide the Worker is not running.</summary>
    public TimeSpan PickupTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Total time we wait for an answer (scan = up to 30s, so keep this above that).</summary>
    public TimeSpan ResponseTimeout { get; init; } = TimeSpan.FromSeconds(60);

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(500);
}

/// <summary>WinForms side: sends a request through the mailbox and waits for the Worker's answer.</summary>
public sealed class DiscoveryClient
{
    private readonly IDiscoveryMailbox _mailbox;
    private readonly DiscoveryClientOptions _options;

    public DiscoveryClient(IDiscoveryMailbox mailbox, DiscoveryClientOptions? options = null)
    {
        _mailbox = mailbox;
        _options = options ?? new DiscoveryClientOptions();
    }

    public Task<ClientResult<ScanResult>> ScanAsync(CancellationToken ct) =>
        SendAsync<ScanResult>(DiscoveryRequestType.DiscoverServers, null, ct);

    public Task<ClientResult<DatabaseListResult>> ListDatabasesAsync(ListDatabasesRequest request, CancellationToken ct) =>
        SendAsync<DatabaseListResult>(DiscoveryRequestType.ListDatabases, DiscoveryJson.Serialize(request), ct);

    public Task<ClientResult<PermissionCheckResult>> CheckPermissionsAsync(DatabaseSelection selection, CancellationToken ct) =>
        SendAsync<PermissionCheckResult>(DiscoveryRequestType.CheckPermissions, DiscoveryJson.Serialize(selection), ct);

    private async Task<ClientResult<T>> SendAsync<T>(DiscoveryRequestType type, string? payload, CancellationToken ct)
    {
        var id = await _mailbox.EnqueueAsync(type, payload, ct);
        var clock = Stopwatch.StartNew();

        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();

                var snapshot = await _mailbox.GetAsync(id, ct);
                if (snapshot is null)
                    return ClientResult<T>.Fail(ClientFailure.AgentReportedError, "The request disappeared from the mailbox.");

                switch (snapshot.Status)
                {
                    case DiscoveryRequestStatus.Completed:
                        return Read<T>(snapshot);

                    case DiscoveryRequestStatus.Failed:
                    case DiscoveryRequestStatus.Cancelled:
                        return ClientResult<T>.Fail(ClientFailure.AgentReportedError,
                            snapshot.Error ?? "The Agent could not complete the request.");

                    case DiscoveryRequestStatus.Pending when clock.Elapsed > _options.PickupTimeout:
                        // If it is still Pending we withdraw it (also clears any secret). If false, the Worker just took it.
                        if (await _mailbox.CancelIfPendingAsync(id, ct))
                            return ClientResult<T>.Fail(ClientFailure.AgentNotRunning,
                                "The Agent service did not respond. Make sure the Pharmacy Warehouse Agent service is installed and running, then try again.");
                        break;

                    case DiscoveryRequestStatus.Processing when clock.Elapsed > _options.ResponseTimeout:
                        return ClientResult<T>.Fail(ClientFailure.TimedOut,
                            "The Agent is taking too long to answer. Try again in a moment.");
                }

                await Task.Delay(_options.PollInterval, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // The user closed the page / cancelled. Withdraw the request so a password doesn't sit in the table.
            await _mailbox.CancelIfPendingAsync(id, CancellationToken.None);
            throw;
        }
    }

    private static ClientResult<T> Read<T>(RequestSnapshot snapshot)
    {
        try
        {
            var value = snapshot.ResultJson is null ? default : DiscoveryJson.Deserialize<T>(snapshot.ResultJson);
            return value is null
                ? ClientResult<T>.Fail(ClientFailure.AgentReportedError, "The Agent returned an empty result.")
                : ClientResult<T>.Ok(value);
        }
        catch (JsonException)
        {
            return ClientResult<T>.Fail(ClientFailure.AgentReportedError, "The Agent returned an unreadable result.");
        }
    }
}
