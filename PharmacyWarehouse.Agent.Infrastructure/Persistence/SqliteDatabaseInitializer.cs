using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace PharmacyWarehouse.Agent.Infrastructure.Persistence;

/// <summary>
/// If agent.db exists: do nothing.
/// If not: build it in a temp file, then move it into place, so a crash can never
/// leave a half-built file that would later be treated as "exists".
/// </summary>
public static class SqliteDatabaseInitializer
{
    public static void EnsureCreated()
    {
        if (File.Exists(AgentPaths.DatabaseFile)) return;

        Directory.CreateDirectory(AgentPaths.StateDirectory);

        var temp = AgentPaths.DatabaseFile + ".creating";
        if (File.Exists(temp)) File.Delete(temp);

        using (var conn = new SqliteConnection($"Data Source={temp}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE AgentSettings (
                    Id INTEGER PRIMARY KEY CHECK (Id = 1),
                    Email TEXT NULL,
                    UserId TEXT NULL,
                    EncryptedBackendToken TEXT NULL,
                    BackendTokenExpiresAt TEXT NULL,
                    EncryptedRefreshToken TEXT NULL,
                    UpdatedAt TEXT NOT NULL
                );
                """;
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools(); // release the file handle before moving

        try
        {
            File.Move(temp, AgentPaths.DatabaseFile);
        }
        catch (IOException) when (File.Exists(AgentPaths.DatabaseFile))
        {
            // Another process created it first. That's fine: "exists" means nothing to do.
            File.Delete(temp);
        }
    }

    public static SqliteConnection Open()
    {
        var conn = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = AgentPaths.DatabaseFile,
            Mode = SqliteOpenMode.ReadWrite
        }.ToString());
        conn.Open();
        return conn;
    }
}