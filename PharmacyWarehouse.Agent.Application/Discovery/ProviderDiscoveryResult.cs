using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Application.Discovery;

public enum ProviderOutcome
{
    Succeeded,
    Failed,
    TimedOut
}

/// <summary>The result of ONE provider's discovery, independent from the other providers.</summary>
public sealed record ProviderDiscoveryResult(
    DatabaseProvider Provider,
    ProviderOutcome Outcome,
    IReadOnlyList<DiscoveryCandidate> Candidates,
    string? ErrorMessage,
    TimeSpan Duration)
{
    public bool IsSuccess => Outcome == ProviderOutcome.Succeeded;

    /// <summary>Succeeded but found nothing. This is NOT a failure.</summary>
    public bool FoundNothing => IsSuccess && Candidates.Count == 0;

    public static ProviderDiscoveryResult Success(
        DatabaseProvider provider, IReadOnlyList<DiscoveryCandidate> candidates, TimeSpan duration) =>
        new(provider, ProviderOutcome.Succeeded, candidates, null, duration);

    public static ProviderDiscoveryResult Failure(
        DatabaseProvider provider, string message, TimeSpan duration) =>
        new(provider, ProviderOutcome.Failed, Array.Empty<DiscoveryCandidate>(), message, duration);

    public static ProviderDiscoveryResult Timeout(
     DatabaseProvider provider, string message, TimeSpan duration) =>
     new(provider, ProviderOutcome.TimedOut, Array.Empty<DiscoveryCandidate>(), message, duration);
}
