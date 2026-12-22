using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Diagnostics;

namespace PharmacyWarehouse.Agent.Application.Discovery;

public sealed class DiscoveryService
{
    private readonly IReadOnlyList<IServerDiscoverer> _discoverers;
    private readonly DiscoveryOptions _options;

    public DiscoveryService(IEnumerable<IServerDiscoverer> discoverers, DiscoveryOptions options)
    {
        _discoverers = discoverers.ToList();
        _options = options;
    }

    /// <summary>
    /// Runs every discoverer in parallel. One provider failing or timing out never affects the others.
    /// Throws OperationCanceledException only if the CALLER cancelled.
    /// </summary>
    public async Task<ScanResult> ScanAsync(CancellationToken ct)
    {
        if (_discoverers.Count == 0)
            return ScanResult.SystemFailure("No database discoverers are registered.");

        try
        {
            using var overallCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            overallCts.CancelAfter(_options.OverallTimeout);

            var tasks = _discoverers.Select(d => RunProviderAsync(d, overallCts.Token, ct)).ToList();
            var results = await Task.WhenAll(tasks);

            var candidates = results
                .Where(r => r.IsSuccess)
                .SelectMany(r => r.Candidates)
                .DistinctBy(c => c.Key)
                .OrderBy(c => c.Provider)
                .ThenBy(c => c.DisplayName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return ScanResult.FromProviders(results, candidates);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ScanResult.SystemFailure("The scan could not run: " + ex.Message);
        }
    }

    private async Task<ProviderDiscoveryResult> RunProviderAsync(
        IServerDiscoverer discoverer, CancellationToken overallToken, CancellationToken userToken)
    {
        var provider = discoverer.Provider;
        var timeout = _options.GetProviderTimeout(provider);
        var sw = Stopwatch.StartNew();

        using var providerCts = CancellationTokenSource.CreateLinkedTokenSource(overallToken);
        providerCts.CancelAfter(timeout);

        try
        {
            // Task.Run: a discoverer that blocks synchronously must not block the others.
            var work = Task.Run(() => discoverer.DiscoverAsync(providerCts.Token));

            // If we give up on it, make sure a later exception is observed (no unobserved-task noise).
            _ = work.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

            // Safety net: returns when the token fires even if the discoverer ignores it.
            var found = await work.WaitAsync(providerCts.Token);

            return ProviderDiscoveryResult.Success(provider, found, sw.Elapsed);
        }
        catch (OperationCanceledException) when (userToken.IsCancellationRequested)
        {
            throw; // the user cancelled: not a timeout, not a failure
        }
        catch (OperationCanceledException)
        {
            var message = overallToken.IsCancellationRequested
                ? "The overall scan time limit was reached before this provider finished."
                : $"Discovery took longer than {timeout.TotalSeconds:0.#} seconds and was stopped.";

            return ProviderDiscoveryResult.Timeout(provider, message, sw.Elapsed);
        }
        catch (Exception ex)
        {
            return ProviderDiscoveryResult.Failure(provider, ex.Message, sw.Elapsed);
        }
    }
}
