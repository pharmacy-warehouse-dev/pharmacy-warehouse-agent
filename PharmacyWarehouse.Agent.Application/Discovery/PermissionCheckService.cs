namespace PharmacyWarehouse.Agent.Application.Discovery;

public sealed class PermissionCheckService
{
    private readonly IReadOnlyList<IPermissionChecker> _checkers;
    private readonly TimeSpan _timeout;

    public PermissionCheckService(IEnumerable<IPermissionChecker> checkers, TimeSpan? timeout = null)
    {
        _checkers = checkers.ToList();
        _timeout = timeout ?? TimeSpan.FromSeconds(20);
    }

    /// <summary>Never throws except OperationCanceledException when the CALLER cancelled.</summary>
    public async Task<PermissionCheckResult> CheckAsync(DatabaseSelection selection, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(selection.Location))
            return PermissionCheckResult.Error(PermissionOutcome.Failed, "No database source was selected.");

        if (selection.Provider != DatabaseProvider.Access)
        {
            if (string.IsNullOrWhiteSpace(selection.DatabaseName))
                return PermissionCheckResult.Error(PermissionOutcome.Failed, "No database was selected.");

            if (selection.Credentials is null)
                return PermissionCheckResult.Error(PermissionOutcome.InvalidCredentials, "No sign-in details were provided.");
        }

        var checker = _checkers.FirstOrDefault(c => c.Provider == selection.Provider);
        if (checker is null)
            return PermissionCheckResult.Error(PermissionOutcome.Failed,
                $"Checking permissions is not supported for {selection.Provider}.");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_timeout);

        try
        {
            var work = Task.Run(() => checker.CheckAsync(selection, cts.Token));
            _ = work.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);

            return await work.WaitAsync(cts.Token);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return PermissionCheckResult.Error(PermissionOutcome.TimedOut,
                $"The check did not finish within {_timeout.TotalSeconds:0.#} seconds.");
        }
        catch (Exception ex)
        {
            return PermissionCheckResult.Error(PermissionOutcome.Failed, "Could not check permissions: " + ex.Message);
        }
    }
}
