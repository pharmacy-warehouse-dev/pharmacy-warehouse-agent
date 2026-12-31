using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Application.Heartbeat;

/// <summary>Mode is only used by the platform on the very first heartbeat.</summary>
public sealed record HeartbeatRequest(string AgentVersion, object? Mode);

/// <summary>StatusCode is null when nothing was received from the platform.</summary>
public sealed record HeartbeatResult(bool Succeeded, int? StatusCode, string Message);

public interface IHeartbeatApi
{
    Task<HeartbeatResult> SendAsync(HeartbeatRequest request, CancellationToken ct);
}

public sealed class HeartbeatService
{
    private readonly IDatabaseSelectionStore _selections;
    private readonly IHeartbeatApi _api;
    private readonly Func<AccessLevel, object?> _toPlatformMode;
    private readonly string _agentVersion;

    public HeartbeatService(IDatabaseSelectionStore selections, IHeartbeatApi api,
        Func<AccessLevel, object?> toPlatformMode, string agentVersion)
    {
        _selections = selections;
        _api = api;
        _toPlatformMode = toPlatformMode;
        _agentVersion = agentVersion;
    }

    public async Task<HeartbeatResult> SendOnceAsync(CancellationToken ct)
    {
        var saved = await _selections.GetAsync(ct);
        var mode = saved is null ? null : _toPlatformMode(saved.Level);
        return await _api.SendAsync(new HeartbeatRequest(_agentVersion, mode), ct);
    }
}
