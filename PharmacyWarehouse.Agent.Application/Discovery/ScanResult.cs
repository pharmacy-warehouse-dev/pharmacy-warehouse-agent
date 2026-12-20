using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Application.Discovery;

public enum ScanStatus
{
    Completed,
    PartiallyCompleted,
    Failed
}

public sealed record ScanResult(
    ScanStatus Status,
    IReadOnlyList<DiscoveryCandidate> Candidates,
    IReadOnlyList<ProviderDiscoveryResult> Providers,
    string? SystemError)
{
    /// <summary>
    /// Rules:
    /// - no provider succeeded            -> Failed
    /// - every provider succeeded         -> Completed (even if it found nothing)
    /// - some succeeded, some did not     -> PartiallyCompleted
    /// </summary>
    public static ScanResult FromProviders(
        IReadOnlyList<ProviderDiscoveryResult> providers,
        IReadOnlyList<DiscoveryCandidate> candidates)
    {
        var succeeded = providers.Count(p => p.IsSuccess);

        var status =
            succeeded == 0 ? ScanStatus.Failed :
            succeeded == providers.Count ? ScanStatus.Completed :
            ScanStatus.PartiallyCompleted;

        return new ScanResult(status, candidates, providers, null);
    }

    /// <summary>The scan could not run at all (not a provider problem).</summary>
    public static ScanResult SystemFailure(string message) =>
        new(ScanStatus.Failed,
            Array.Empty<DiscoveryCandidate>(),
            Array.Empty<ProviderDiscoveryResult>(),
            message);
}
