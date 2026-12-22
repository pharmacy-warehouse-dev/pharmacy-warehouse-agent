using System.Globalization;
using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

/// <summary>Turns SQL Server error numbers into messages a pharmacy employee can act on. Pure, so it is easy to test.</summary>
public static class SqlServerErrorMapper
{
    public static DatabaseListResult Map(int errorNumber, AuthenticationMode mode, string location, string serverMessage)
    {
        switch (errorNumber)
        {
            case 18456: // login failed (wrong password, disabled login, no login for this account)
            case 18452: // login from an untrusted domain
                var hint = mode == AuthenticationMode.WindowsAuthentication
                    ? " Windows Authentication uses the Agent service account (usually SYSTEM), which normally has no SQL Server login. Use a SQL Server username and password instead."
                    : " Check the username and password.";
                return DatabaseListResult.Error(ListOutcome.InvalidCredentials, "SQL Server rejected the login." + hint);

            case -2: // client timeout
                return DatabaseListResult.Error(ListOutcome.TimedOut, $"SQL Server at {location} did not answer in time.");

            case 2: case 26: case 40: case 52: case 53: case 233: case 258: case 1225: case 10060: case 10061:
                return DatabaseListResult.Error(ListOutcome.ServerUnreachable,
                    $"Cannot reach SQL Server at {location}. Make sure the SQL Server service is running and TCP/IP is enabled.");

            default:
                return DatabaseListResult.Error(ListOutcome.Failed, "SQL Server error: " + serverMessage);
        }
    }
}

/// <summary>Turns MySQL error codes into messages a pharmacy employee can act on.</summary>
public static class MySqlErrorMapper
{
    public static DatabaseListResult Map(int errorCode, string location, string serverMessage)
    {
        switch (errorCode)
        {
            case 1045: // access denied for user
                return DatabaseListResult.Error(ListOutcome.InvalidCredentials,
                    "MySQL rejected the login. Check the username and password.");

            case 2002: case 2003: case 2013: // can't connect / lost connection
                return DatabaseListResult.Error(ListOutcome.ServerUnreachable,
                    $"Cannot reach MySQL at {location}. Make sure the MySQL service is running.");

            default:
                return DatabaseListResult.Error(ListOutcome.Failed, "MySQL error: " + serverMessage);
        }
    }
}

public static class MySqlLocation
{
    /// <summary>"localhost:3307" -> (localhost, 3307). "localhost" -> (localhost, 3306).</summary>
    public static bool TryParse(string location, out string host, out uint port)
    {
        host = "";
        port = 3306;

        var text = (location ?? "").Trim();
        if (text.Length == 0) return false;

        var colon = text.LastIndexOf(':');
        if (colon < 0)
        {
            host = text;
            return true;
        }

        if (colon == 0 || colon == text.Length - 1) return false;
        if (!uint.TryParse(text[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out port) || port is 0 or > 65535)
            return false;

        host = text[..colon];
        return true;
    }
}
