using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using MySqlConnector;
using PharmacyWarehouse.Agent.Application.Discovery;
using PharmacyWarehouse.Agent.Application.Schema;
using PharmacyWarehouse.Agent.Infrastructure.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Schema;

public sealed class MySqlSchemaReader : ISchemaReader
{
    public DatabaseProvider Provider => DatabaseProvider.MySql;

    private const string ColumnsSql = """
        SELECT c.TABLE_NAME, c.COLUMN_NAME, c.ORDINAL_POSITION, c.DATA_TYPE, c.COLUMN_TYPE,
               c.IS_NULLABLE, c.CHARACTER_MAXIMUM_LENGTH, c.NUMERIC_PRECISION,
               c.NUMERIC_SCALE, c.EXTRA
        FROM information_schema.COLUMNS c
        JOIN information_schema.TABLES t
          ON t.TABLE_SCHEMA = c.TABLE_SCHEMA AND t.TABLE_NAME = c.TABLE_NAME
        WHERE c.TABLE_SCHEMA = DATABASE()
          AND t.TABLE_TYPE IN ('BASE TABLE', 'SYSTEM VERSIONED')
        ORDER BY c.TABLE_NAME, c.ORDINAL_POSITION;
        """;

    private const string KeysSql = """
        SELECT k.TABLE_NAME, k.CONSTRAINT_NAME, tc.CONSTRAINT_TYPE, k.COLUMN_NAME
        FROM information_schema.TABLE_CONSTRAINTS tc
        JOIN information_schema.KEY_COLUMN_USAGE k
          ON k.CONSTRAINT_SCHEMA = tc.CONSTRAINT_SCHEMA
         AND k.TABLE_NAME = tc.TABLE_NAME
         AND k.CONSTRAINT_NAME = tc.CONSTRAINT_NAME
        WHERE tc.TABLE_SCHEMA = DATABASE()
          AND tc.CONSTRAINT_TYPE IN ('PRIMARY KEY', 'UNIQUE')
          AND k.REFERENCED_TABLE_NAME IS NULL
        ORDER BY k.TABLE_NAME, k.CONSTRAINT_NAME, k.ORDINAL_POSITION;
        """;

    private const string ForeignKeysSql = """
        SELECT TABLE_NAME, CONSTRAINT_NAME, COLUMN_NAME,
               NULLIF(REFERENCED_TABLE_SCHEMA, DATABASE()),
               REFERENCED_TABLE_NAME, REFERENCED_COLUMN_NAME
        FROM information_schema.KEY_COLUMN_USAGE
        WHERE TABLE_SCHEMA = DATABASE() AND REFERENCED_TABLE_NAME IS NOT NULL
        ORDER BY TABLE_NAME, CONSTRAINT_NAME, ORDINAL_POSITION;
        """;

    public async Task<DatabaseSchema> ReadAsync(DatabaseSelection selection, CancellationToken ct)
    {
        if (!MySqlLocation.TryParse(selection.Location, out var host, out var port))
            throw new InvalidOperationException("Invalid MySQL address.");

        var builder = new MySqlConnectionStringBuilder
        {
            Server = host,
            Port = port,
            UserID = selection.Credentials?.Username ?? "",
            Password = selection.Credentials?.Password ?? "",
            Database = selection.DatabaseName!,
            ConnectionTimeout = 8,
            Pooling = false,
            SslMode = MySqlSslMode.Preferred
        };

        await using var connection = new MySqlConnection(builder.ConnectionString);
        await connection.OpenAsync(ct);

        var columns = await QueryAsync(connection, ColumnsSql, r =>
        {
            var type = r.GetString(3).ToLowerInvariant();
            var fullType = r.GetString(4).ToLowerInvariant();
            var isDecimal = type is "decimal" or "numeric";
            return (
                Table: r.GetString(0),
                Column: new ColumnSchema(
                    r.GetString(1),
                    Convert.ToInt32(r.GetValue(2)),
                    MapKind(type, fullType),
                    type,
                    r.GetString(5) == "YES",
                    Length(r, 6),
                    isDecimal ? Convert.ToInt32(r.GetValue(7)) : null,
                    isDecimal ? Convert.ToInt32(r.GetValue(8)) : null,
                    r.GetString(9).Contains("auto_increment", StringComparison.OrdinalIgnoreCase)));
        }, ct);

        var keyRows = await QueryAsync(connection, KeysSql, r => (
            Table: r.GetString(0),
            Name: r.GetString(1),
            IsPrimary: r.GetString(2) == "PRIMARY KEY",
            Column: r.GetString(3)), ct);

        var fkRows = await QueryAsync(connection, ForeignKeysSql, r => (
            Table: r.GetString(0),
            Name: r.GetString(1),
            Column: r.GetString(2),
            RefSchema: r.IsDBNull(3) ? null : r.GetString(3),
            RefTable: r.GetString(4),
            RefColumn: r.GetString(5)), ct);

        var keys = keyRows
            .GroupBy(x => (x.Table, x.Name, x.IsPrimary))
            .ToLookup(g => g.Key.Table, g => (g.Key.IsPrimary,
                Key: new KeySchema(g.Key.Name, g.Select(x => x.Column).ToList())));

        var foreignKeys = fkRows
            .GroupBy(x => (x.Table, x.Name, x.RefSchema, x.RefTable))
            .ToLookup(g => g.Key.Table, g => new ForeignKeySchema(
                g.Key.Name,
                g.Select(x => x.Column).ToList(),
                g.Key.RefSchema,
                g.Key.RefTable,
                g.Select(x => x.RefColumn).ToList()));

        var tables = columns
            .GroupBy(x => x.Table)
            .Select(g => new TableSchema(
                null,
                g.Key,
                g.Select(x => x.Column).ToList(),
                keys[g.Key].Where(k => k.IsPrimary).Select(k => k.Key).FirstOrDefault(),
                foreignKeys[g.Key].ToList(),
                keys[g.Key].Where(k => !k.IsPrimary).Select(k => k.Key).ToList()))
            .ToList();

        return new DatabaseSchema(1, "MySql", selection.DatabaseName!, tables);
    }

    private static async Task<List<T>> QueryAsync<T>(
        MySqlConnection connection, string sql, Func<MySqlDataReader, T> map, CancellationToken ct)
    {
        await using var command = new MySqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(ct);

        var rows = new List<T>();
        while (await reader.ReadAsync(ct))
            rows.Add(map(reader));
        return rows;
    }

    // longtext is larger than int: treat it as unlimited.
    private static int? Length(MySqlDataReader r, int index)
    {
        if (r.IsDBNull(index)) return null;
        var length = Convert.ToInt64(r.GetValue(index));
        return length > int.MaxValue ? null : (int)length;
    }

    private static DataKind MapKind(string type, string fullType) => type switch
    {
        "tinyint" when fullType.StartsWith("tinyint(1)") => DataKind.Boolean,
        "bit" when fullType == "bit(1)" => DataKind.Boolean,
        "tinyint" or "smallint" or "mediumint" or "int" or "bigint" or "year" => DataKind.Integer,
        "decimal" or "numeric" => DataKind.Decimal,
        "float" or "double" => DataKind.FloatingPoint,
        "char" or "varchar" or "tinytext" or "text" or "mediumtext" or "longtext"
            or "enum" or "set" or "json" => DataKind.Text,
        "date" => DataKind.Date,
        "time" => DataKind.Time,
        "datetime" or "timestamp" => DataKind.DateTime,
        "binary" or "varbinary" or "tinyblob" or "blob" or "mediumblob" or "longblob" => DataKind.Binary,
        _ => DataKind.Unknown
    };
}

