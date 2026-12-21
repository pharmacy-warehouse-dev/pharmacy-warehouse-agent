using Microsoft.Data.SqlClient;
using MySqlConnector;
using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

public sealed class SqlServerDatabaseLister : IDatabaseLister
{
    public DatabaseProvider Provider => DatabaseProvider.SqlServer;

    // database_id 1-4 are master, tempdb, model, msdb. state 0 = ONLINE. HAS_DBACCESS hides databases this login cannot open.
    private const string Query =
        "SELECT name FROM sys.databases WHERE database_id > 4 AND state = 0 AND HAS_DBACCESS(name) = 1 ORDER BY name;";

    public async Task<DatabaseListResult> ListAsync(ListDatabasesRequest request, CancellationToken ct)
    {
        try
        {
            await using var connection = new SqlConnection(BuildConnectionString(request));
            await connection.OpenAsync(ct);

            await using var command = connection.CreateCommand();
            command.CommandText = Query;
            command.CommandTimeout = 10;

            var names = new List<string>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                names.Add(reader.GetString(0));

            return DatabaseListResult.Success(names);
        }
        catch (SqlException ex)
        {
            return SqlServerErrorMapper.Map(ex.Number, request.Credentials.Mode, request.Location, ex.Message);
        }
    }

    public static string BuildConnectionString(ListDatabasesRequest request) =>
        BuildConnectionString(request.Location, "master", request.Credentials);

    public static string BuildConnectionString(string location, string database, DatabaseCredentials credentials)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = location,
            InitialCatalog = database,   // for listing: master, never the login's default database
            ConnectTimeout = 8,
            ApplicationName = "PharmacyWarehouse.Agent",
            Pooling = false,             // don't keep password-bearing connections alive in a pool
            Encrypt = SqlConnectionEncryptOption.Optional,
            TrustServerCertificate = true // local server, usually a self-signed certificate
        };

        if (credentials.Mode == AuthenticationMode.WindowsAuthentication)
        {
            builder.IntegratedSecurity = true;
        }
        else
        {
            builder.UserID = credentials.Username ?? "";
            builder.Password = credentials.Password ?? "";
        }

        return builder.ConnectionString;
    }
}

public sealed class MySqlDatabaseLister : IDatabaseLister
{
    public DatabaseProvider Provider => DatabaseProvider.MySql;

    // information_schema only shows schemas this user can access; the system ones are hidden on purpose.
    private const string Query =
        "SELECT SCHEMA_NAME FROM information_schema.SCHEMATA " +
        "WHERE SCHEMA_NAME NOT IN ('information_schema','mysql','performance_schema','sys') " +
        "ORDER BY SCHEMA_NAME;";

    public async Task<DatabaseListResult> ListAsync(ListDatabasesRequest request, CancellationToken ct)
    {
        if (!MySqlLocation.TryParse(request.Location, out var host, out var port))
            return DatabaseListResult.Error(ListOutcome.Failed, $"'{request.Location}' is not a valid MySQL address.");

        if (request.Credentials.Mode != AuthenticationMode.UsernamePassword)
            return DatabaseListResult.Error(ListOutcome.Failed, "MySQL needs a username and password.");

        try
        {
            var builder = new MySqlConnectionStringBuilder
            {
                Server = host,
                Port = port,
                UserID = request.Credentials.Username ?? "",
                Password = request.Credentials.Password ?? "",
                ConnectionTimeout = 8,
                Pooling = false,
                SslMode = MySqlSslMode.Preferred
            };

            await using var connection = new MySqlConnection(builder.ConnectionString);
            await connection.OpenAsync(ct);

            await using var command = connection.CreateCommand();
            command.CommandText = Query;
            command.CommandTimeout = 10;

            var names = new List<string>();
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                names.Add(reader.GetString(0));

            return DatabaseListResult.Success(names);
        }
        catch (MySqlException ex)
        {
            return MySqlErrorMapper.Map((int)ex.ErrorCode, request.Location, ex.Message);
        }
    }
}
