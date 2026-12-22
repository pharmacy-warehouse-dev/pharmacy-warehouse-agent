using System.Text.Json;
using System.Text.Json.Serialization;

namespace PharmacyWarehouse.Agent.Application.Discovery.Mailbox;

public enum DiscoveryRequestType
{
    DiscoverServers,
    ListDatabases,
    CheckPermissions
}

public enum DiscoveryRequestStatus
{
    Pending,
    Processing,
    Completed,
    Failed,
    Cancelled
}

/// <summary>A request the Worker has just taken. Payload is already decrypted.</summary>
public sealed record ClaimedRequest(Guid Id, DiscoveryRequestType Type, string? Payload);

public sealed record RequestSnapshot(
    Guid Id,
    DiscoveryRequestType Type,
    DiscoveryRequestStatus Status,
    string? ResultJson,
    string? Error);

/// <summary>
/// The "mailbox" between WinForms (writes requests, reads results) and the Worker (reads requests, writes results).
/// Requests are short-lived: results are temporary and old rows are purged.
/// </summary>
public interface IDiscoveryMailbox
{
    /// <param name="secretPayload">May contain a password. The implementation must encrypt it at rest.</param>
    Task<Guid> EnqueueAsync(DiscoveryRequestType type, string? secretPayload, CancellationToken ct);

    /// <summary>Atomically takes the oldest Pending request. Two callers can never get the same request.</summary>
    Task<ClaimedRequest?> TryClaimNextAsync(CancellationToken ct);

    Task CompleteAsync(Guid id, string resultJson, CancellationToken ct);

    Task FailAsync(Guid id, string error, CancellationToken ct);

    Task<RequestSnapshot?> GetAsync(Guid id, CancellationToken ct);

    /// <returns>true if the request was still Pending and is now Cancelled; false if the Worker already took it.</returns>
    Task<bool> CancelIfPendingAsync(Guid id, CancellationToken ct);
}

/// <summary>One place for the JSON settings used on both sides of the mailbox.</summary>
public static class DiscoveryJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}
