using Microsoft.Data.SqlClient;
using MySqlConnector;
using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

/// <summary>Asks SQL Server what the login may do. Only SELECT statements on system functions: no data is touched.</summary>
public sealed class SqlServerPermissionChecker : IPermissionChecker
{
    public DatabaseProvider Provider => DatabaseProvider.SqlServer;

    // HAS_PERMS_BY_NAME answers "would this statement be allowed?" without running it. It already counts roles, sysadmin, deny, etc.
    private const string Query = """
        SELECT
            ISNULL(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'SELECT'), 0),
            ISNULL(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'INSERT'), 0),
            ISNULL(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'UPDATE'), 0),
            ISNULL(HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'DELETE'), 0),
            CAST(DATABASEPROPERTYEX(DB_NAME(), 'Updateability') AS nvarchar(20));
        """;

    public async Task<PermissionCheckResult> CheckAsync(DatabaseSelection selection, CancellationToken ct)
    {
        var credentials = selection.Credentials!;
        var database = selection.DatabaseName!;

        try
        {
            var connectionString = SqlServerDatabaseLister.BuildConnectionString(selection.Location, database, credentials);

            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(ct);

            await using var command = connection.CreateCommand();
            command.CommandText = Query;
            command.CommandTimeout = 10;

            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                return PermissionCheckResult.Error(PermissionOutcome.Failed, "SQL Server returned no permission information.");

            var row = new SqlServerPermissionRow(
                Convert.ToInt32(reader.GetValue(0)) == 1,
                Convert.ToInt32(reader.GetValue(1)) == 1,
                Convert.ToInt32(reader.GetValue(2)) == 1,
                Convert.ToInt32(reader.GetValue(3)) == 1,
                reader.IsDBNull(4) ? null : reader.GetString(4));

            return SqlServerAccessEvaluator.Evaluate(row);
        }
        catch (SqlException ex)
        {
            return PermissionErrorMapper.FromSqlServer(ex.Number, credentials.Mode, selection.Location, database, ex.Message);
        }
    }
}

/// <summary>Asks MySQL for the login's own grants (SHOW GRANTS). Read-only statements only.</summary>
public sealed class MySqlPermissionChecker : IPermissionChecker
{
    public DatabaseProvider Provider => DatabaseProvider.MySql;

    public async Task<PermissionCheckResult> CheckAsync(DatabaseSelection selection, CancellationToken ct)
    {
        var credentials = selection.Credentials!;
        var database = selection.DatabaseName!;

        if (!MySqlLocation.TryParse(selection.Location, out var host, out var port))
            return PermissionCheckResult.Error(PermissionOutcome.Failed, $"'{selection.Location}' is not a valid MySQL address.");

        if (credentials.Mode != AuthenticationMode.UsernamePassword)
            return PermissionCheckResult.Error(PermissionOutcome.InvalidCredentials, "MySQL needs a username and password.");

        try
        {
            var builder = new MySqlConnectionStringBuilder
            {
                Server = host,
                Port = port,
                UserID = credentials.Username ?? "",
                Password = credentials.Password ?? "",
                Database = database,   // an unknown or forbidden database is reported by MySQL right here
                ConnectionTimeout = 8,
                Pooling = false,
                SslMode = MySqlSslMode.Preferred
            };

            await using var connection = new MySqlConnection(builder.ConnectionString);
            await connection.OpenAsync(ct);

            var grants = new List<string>();
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = "SHOW GRANTS FOR CURRENT_USER();";
                command.CommandTimeout = 10;

                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    grants.Add(reader.GetString(0));
            }

            var serverReadOnly = await ReadServerReadOnlyAsync(connection, ct);

            return MySqlGrantParser.Evaluate(grants, database, serverReadOnly);
        }
        catch (MySqlException ex)
        {
            return PermissionErrorMapper.FromMySql((int)ex.ErrorCode, selection.Location, database, ex.Message);
        }
    }

    /// <summary>Best effort: if the variable can't be read, assume the server is writable.</summary>
    private static async Task<bool> ReadServerReadOnlyAsync(MySqlConnection connection, CancellationToken ct)
    {
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT @@global.read_only;";
            command.CommandTimeout = 5;

            var value = await command.ExecuteScalarAsync(ct);
            return value is not null && Convert.ToInt64(value) != 0;
        }
        catch (MySqlException)
        {
            return false;
        }
    }
}
