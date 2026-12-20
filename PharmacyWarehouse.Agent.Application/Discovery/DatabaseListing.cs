namespace PharmacyWarehouse.Agent.Application.Discovery;

public enum AuthenticationMode
{
    UsernamePassword,
    WindowsAuthentication
}

/// <summary>What the user typed. ToString never prints the password.</summary>
public sealed record DatabaseCredentials(AuthenticationMode Mode, string? Username, string? Password)
{
    public static DatabaseCredentials UserPassword(string username, string password) =>
        new(AuthenticationMode.UsernamePassword, username, password);

    public static DatabaseCredentials Windows() =>
        new(AuthenticationMode.WindowsAuthentication, null, null);

    public override string ToString() => $"{Mode} (user: {Username ?? "-"})";
}

/// <summary>Step 2 of discovery: "I picked this server, show me its databases."</summary>
public sealed record ListDatabasesRequest(
    DatabaseProvider Provider,
    string Location,
    DatabaseCredentials Credentials);

public enum ListOutcome
{
    Succeeded,
    InvalidCredentials,
    ServerUnreachable,
    TimedOut,
    Failed
}

public sealed record DatabaseListResult(
    ListOutcome Outcome,
    IReadOnlyList<string> Databases,
    string? Message)
{
    public bool IsSuccess => Outcome == ListOutcome.Succeeded;

    public static DatabaseListResult Success(IReadOnlyList<string> databases) =>
        new(ListOutcome.Succeeded, databases, null);

    public static DatabaseListResult Error(ListOutcome outcome, string message) =>
        new(outcome, Array.Empty<string>(), message);
}

/// <summary>
/// Strategy: one per provider that has a list of databases inside a server (SQL Server, MySQL).
/// Contract: known problems (wrong password, server down) are returned as a DatabaseListResult.
/// Unexpected problems may throw; DatabaseListingService catches them.
/// Access has no lister: the file itself is the database.
/// </summary>
public interface IDatabaseLister
{
    DatabaseProvider Provider { get; }

    Task<DatabaseListResult> ListAsync(ListDatabasesRequest request, CancellationToken ct);
}

/// <summary>The user's final choice at the end of the discovery step.</summary>
public sealed record DatabaseSelection(
    DatabaseProvider Provider,
    string Location,
    string? DatabaseName,
    DatabaseCredentials? Credentials);
