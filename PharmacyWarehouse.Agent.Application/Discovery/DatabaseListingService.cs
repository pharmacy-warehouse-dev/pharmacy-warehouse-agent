namespace PharmacyWarehouse.Agent.Application.Discovery;

public sealed class DatabaseListingService
{
    private readonly IReadOnlyList<IDatabaseLister> _listers;
    private readonly TimeSpan _timeout;

    public DatabaseListingService(IEnumerable<IDatabaseLister> listers, TimeSpan? timeout = null)
    {
        _listers = listers.ToList();
        _timeout = timeout ?? TimeSpan.FromSeconds(15);
    }

    /// <summary>Never throws except OperationCanceledException when the CALLER cancelled.</summary>
    public async Task<DatabaseListResult> ListAsync(ListDatabasesRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Location))
            return DatabaseListResult.Error(ListOutcome.Failed, "No server was selected.");

        if (request.Credentials.Mode == AuthenticationMode.UsernamePassword &&
            string.IsNullOrWhiteSpace(request.Credentials.Username))
            return DatabaseListResult.Error(ListOutcome.InvalidCredentials, "Enter a username.");

        var lister = _listers.FirstOrDefault(l => l.Provider == request.Provider);
        if (lister is null)
            return DatabaseListResult.Error(ListOutcome.Failed,
                $"Listing databases is not supported for {request.Provider}.");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_timeout);

        try
        {
            var work = Task.Run(() => lister.ListAsync(request, cts.Token));
            _ = work.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

            var result = await work.WaitAsync(cts.Token);

            return result.IsSuccess
                ? DatabaseListResult.Success(result.Databases
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList())
                : result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return DatabaseListResult.Error(ListOutcome.TimedOut,
                $"The server did not answer within {_timeout.TotalSeconds:0.#} seconds.");
        }
        catch (Exception ex)
        {
            return DatabaseListResult.Error(ListOutcome.Failed, "Could not list databases: " + ex.Message);
        }
    }
}
