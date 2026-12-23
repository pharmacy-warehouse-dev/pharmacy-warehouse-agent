using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Data;
using System.Data.OleDb;
using System.Runtime.Versioning;
using PharmacyWarehouse.Agent.Application.Discovery;
using PharmacyWarehouse.Agent.Application.Schema;

namespace PharmacyWarehouse.Agent.Infrastructure.Schema;

[SupportedOSPlatform("windows")]
public sealed class AccessSchemaReader : ISchemaReader
{
    public DatabaseProvider Provider => DatabaseProvider.Access;

    // OleDb has no real async, so run it on a worker thread.
    public Task<DatabaseSchema> ReadAsync(DatabaseSelection selection, CancellationToken ct)
        => Task.Run(() => Read(selection, ct), ct);

    private static DatabaseSchema Read(DatabaseSelection selection, CancellationToken ct)
    {
        var builder = new OleDbConnectionStringBuilder
        {
            Provider = "Microsoft.ACE.OLEDB.12.0",
            DataSource = selection.Location
        };
        builder["Mode"] = "Read";
        if (selection.Credentials?.Password is { Length: > 0 } password)
            builder["Jet OLEDB:Database Password"] = password;

        using var connection = new OleDbConnection(builder.ConnectionString);
        connection.Open();

        // "TABLE" leaves out system tables, saved queries and linked tables.
        var tableNames = Rows(connection, OleDbSchemaGuid.Tables, [null, null, null, "TABLE"])
            .Select(r => Text(r, "TABLE_NAME"))
            .Order(StringComparer.Ordinal)
            .ToList();

        var columns = Rows(connection, OleDbSchemaGuid.Columns).ToLookup(r => Text(r, "TABLE_NAME"));
        var primaryKeys = Rows(connection, OleDbSchemaGuid.Primary_Keys).ToLookup(r => Text(r, "TABLE_NAME"));
        var indexes = Rows(connection, OleDbSchemaGuid.Indexes).ToLookup(r => Text(r, "TABLE_NAME"));
        var relations = Rows(connection, OleDbSchemaGuid.Foreign_Keys).ToLookup(r => Text(r, "FK_TABLE_NAME"));

        var tables = new List<TableSchema>();
        foreach (var table in tableNames)
        {
            ct.ThrowIfCancellationRequested();
            var autoNumbers = AutoNumberColumns(connection, table);

            var primaryKey = primaryKeys[table]
                .OrderBy(r => Number(r, "ORDINAL"))
                .GroupBy(r => Text(r, "PK_NAME"))
                .Select(g => new KeySchema(g.Key, g.Select(r => Text(r, "COLUMN_NAME")).ToList()))
                .FirstOrDefault();

            var unique = indexes[table]
                .Where(r => (bool)r["UNIQUE"] && !(bool)r["PRIMARY_KEY"])
                .OrderBy(r => Text(r, "INDEX_NAME"), StringComparer.Ordinal)
                .ThenBy(r => Number(r, "ORDINAL_POSITION"))
                .GroupBy(r => Text(r, "INDEX_NAME"))
                .Select(g => new KeySchema(g.Key, g.Select(r => Text(r, "COLUMN_NAME")).ToList()))
                .ToList();

            var foreignKeys = relations[table]
                .OrderBy(r => Text(r, "FK_NAME"), StringComparer.Ordinal)
                .ThenBy(r => Number(r, "ORDINAL"))
                .GroupBy(r => (Name: Text(r, "FK_NAME"), Target: Text(r, "PK_TABLE_NAME")))
                .Select(g => new ForeignKeySchema(
                    g.Key.Name,
                    g.Select(r => Text(r, "FK_COLUMN_NAME")).ToList(),
                    null,
                    g.Key.Target,
                    g.Select(r => Text(r, "PK_COLUMN_NAME")).ToList()))
                .ToList();

            var tableColumns = columns[table]
                .OrderBy(r => Number(r, "ORDINAL_POSITION"))
                .Select(r => Column(r, autoNumbers))
                .ToList();

            tables.Add(new TableSchema(null, table, tableColumns, primaryKey, foreignKeys, unique));
        }

        // File name only: the full path can contain a Windows user name.
        return new DatabaseSchema(1, "Access", Path.GetFileName(selection.Location), tables);
    }

    private static ColumnSchema Column(DataRow r, HashSet<string> autoNumbers)
    {
        var name = Text(r, "COLUMN_NAME");
        var type = (OleDbType)Number(r, "DATA_TYPE");
        var length = r["CHARACTER_MAXIMUM_LENGTH"] is DBNull ? 0 : Number(r, "CHARACTER_MAXIMUM_LENGTH");

        var (kind, native) = type switch
        {
            OleDbType.Boolean => (DataKind.Boolean, "Yes/No"),
            OleDbType.UnsignedTinyInt => (DataKind.Integer, "Byte"),
            OleDbType.SmallInt => (DataKind.Integer, "Integer"),
            OleDbType.Integer => (DataKind.Integer, "Long Integer"),
            OleDbType.Single => (DataKind.FloatingPoint, "Single"),
            OleDbType.Double => (DataKind.FloatingPoint, "Double"),
            OleDbType.Currency => (DataKind.Decimal, "Currency"),
            OleDbType.Numeric => (DataKind.Decimal, "Decimal"),
            OleDbType.Date => (DataKind.DateTime, "Date/Time"),
            OleDbType.Guid => (DataKind.Guid, "Replication ID"),
            OleDbType.WChar => (DataKind.Text, length == 0 ? "Long Text" : "Short Text"),
            OleDbType.Binary => (DataKind.Binary, length == 0 ? "OLE Object" : "Binary"),
            _ => (DataKind.Unknown, type.ToString())
        };

        var isDecimal = type == OleDbType.Numeric;
        return new ColumnSchema(
            name,
            (int)Number(r, "ORDINAL_POSITION"),
            kind,
            native,
            (bool)r["IS_NULLABLE"],
            length is > 0 and <= int.MaxValue ? (int)length : null,
            isDecimal ? (int)Number(r, "NUMERIC_PRECISION") : null,
            isDecimal ? (int)Number(r, "NUMERIC_SCALE") : null,
            autoNumbers.Contains(name));
    }

    // Reads the column definitions only, no rows.
    private static HashSet<string> AutoNumberColumns(OleDbConnection connection, string table)
    {
        using var command = new OleDbCommand($"SELECT * FROM [{table}]", connection);
        using var reader = command.ExecuteReader(CommandBehavior.SchemaOnly | CommandBehavior.KeyInfo);
        var schema = reader.GetSchemaTable()!;

        return schema.Rows.Cast<DataRow>()
            .Where(r => r["IsAutoIncrement"] is true)
            .Select(r => Text(r, "ColumnName"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<DataRow> Rows(
        OleDbConnection connection, Guid schema, object?[]? restrictions = null)
        => connection.GetOleDbSchemaTable(schema, restrictions)!.Rows.Cast<DataRow>().ToList();

    private static string Text(DataRow row, string column) => (string)row[column];

    private static long Number(DataRow row, string column) => Convert.ToInt64(row[column]);
}

