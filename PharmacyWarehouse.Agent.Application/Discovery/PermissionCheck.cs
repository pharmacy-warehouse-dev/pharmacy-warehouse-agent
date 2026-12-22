namespace PharmacyWarehouse.Agent.Application.Discovery;

public enum AccessLevel
{
    /// <summary>Cannot even read. The Agent cannot use this database with this login.</summary>
    None,
    ReadOnly,
    /// <summary>Can read AND add, change and delete rows.</summary>
    ReadWrite
}

public enum PermissionOutcome
{
    /// <summary>The check ran. Look at Level for the answer (it can still be None).</summary>
    Checked,
    InvalidCredentials,
    /// <summary>Logged in, but not allowed to open this database (or it doesn't exist).</summary>
    AccessDenied,
    ServerUnreachable,
    DatabaseNotFound,
    FileNotFound,
    TimedOut,
    Failed
}

/// <summary>One line the UI can show, like "Read data: yes".</summary>
public sealed record PermissionFact(string Name, bool Granted);

public sealed record PermissionCheckResult(
    PermissionOutcome Outcome,
    AccessLevel Level,
    IReadOnlyList<PermissionFact> Facts,
    string? Message)
{
    public bool WasChecked => Outcome == PermissionOutcome.Checked;

    public static PermissionCheckResult Checked(AccessLevel level, IReadOnlyList<PermissionFact> facts, string? message = null) =>
        new(PermissionOutcome.Checked, level, facts, message);

    public static PermissionCheckResult Error(PermissionOutcome outcome, string message) =>
        new(outcome, AccessLevel.None, Array.Empty<PermissionFact>(), message);
}

/// <summary>
/// Strategy: one per provider. It must ONLY ask the database/file system what is allowed.
/// It must never insert, update or delete anything in the warehouse data.
/// Contract: known problems (wrong password, no such database) are returned as a result; unexpected ones may throw.
/// </summary>
public interface IPermissionChecker
{
    DatabaseProvider Provider { get; }

    Task<PermissionCheckResult> CheckAsync(DatabaseSelection selection, CancellationToken ct);
}

/// <summary>The final answer of the whole discovery step: what the user chose + what the Agent is allowed to do there.</summary>
public sealed record VerifiedSelection(DatabaseSelection Selection, AccessLevel Level, DateTimeOffset VerifiedAt);

/// <summary>Where the final choice is saved (the Worker reads it later). Credentials must be encrypted at rest.</summary>
public interface IDatabaseSelectionStore
{
    Task SaveAsync(VerifiedSelection selection, CancellationToken ct);

    Task<VerifiedSelection?> GetAsync(CancellationToken ct);
}
