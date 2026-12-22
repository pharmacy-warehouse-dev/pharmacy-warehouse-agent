using System.Text;
using System.Text.RegularExpressions;
using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

/// <summary>
/// Decides ReadOnly / ReadWrite from a list of yes/no facts. One rule for every provider:
/// cannot read -> None; read + add + change + delete + the database itself is writable -> ReadWrite; otherwise ReadOnly.
/// </summary>
public static class AccessLevelRule
{
    public static AccessLevel Decide(bool canRead, bool canInsert, bool canUpdate, bool canDelete, bool storeIsWritable) =>
        !canRead ? AccessLevel.None :
        canInsert && canUpdate && canDelete && storeIsWritable ? AccessLevel.ReadWrite :
        AccessLevel.ReadOnly;

    public static string Explain(AccessLevel level, string source) => level switch
    {
        AccessLevel.ReadWrite => "The Agent can read and write in this database.",
        AccessLevel.ReadOnly => $"The Agent can read but cannot fully write: {source} Ask the database administrator for write access if the Agent must update stock.",
        _ => $"The Agent cannot read this database: {source}"
    };
}

// ---------------------------------------------------------------- SQL Server

/// <summary>The yes/no answers SQL Server gives for the current login in the current database.</summary>
public sealed record SqlServerPermissionRow(
    bool CanSelect, bool CanInsert, bool CanUpdate, bool CanDelete, string? Updateability);

public static class SqlServerAccessEvaluator
{
    public static PermissionCheckResult Evaluate(SqlServerPermissionRow row)
    {
        var writable = !string.Equals(row.Updateability, "READ_ONLY", StringComparison.OrdinalIgnoreCase);

        var facts = new List<PermissionFact>
        {
            new("Read data (SELECT)", row.CanSelect),
            new("Add rows (INSERT)", row.CanInsert),
            new("Change rows (UPDATE)", row.CanUpdate),
            new("Delete rows (DELETE)", row.CanDelete),
            new("Database is not set to READ_ONLY", writable)
        };

        var level = AccessLevelRule.Decide(row.CanSelect, row.CanInsert, row.CanUpdate, row.CanDelete, writable);

        var source = !row.CanSelect ? "this login has no SELECT permission."
            : !writable ? "the database itself is set to READ_ONLY."
            : "this login is missing INSERT, UPDATE or DELETE permission.";

        return PermissionCheckResult.Checked(level, facts, AccessLevelRule.Explain(level, source));
    }
}

// ---------------------------------------------------------------- MySQL

public static class MySqlGrantParser
{
    private static readonly Regex GrantLine = new(
        @"^\s*GRANT\s+(?<privs>.+?)\s+ON\s+(?<target>.+?)\s+TO\s",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.Compiled);

    private static readonly Regex Target = new(
        @"^(?<db>\*|`(?:[^`]|``)*`)\.(?<obj>\*|`(?:[^`]|``)*`)$",
        RegexOptions.Compiled);

    /// <param name="grants">Output of SHOW GRANTS FOR CURRENT_USER(), one string per line.</param>
    /// <param name="serverReadOnly">The server variable read_only. Accounts with SUPER or CONNECTION_ADMIN can still write.</param>
    public static PermissionCheckResult Evaluate(IEnumerable<string> grants, string database, bool serverReadOnly)
    {
        var applicable = new HashSet<string>(StringComparer.OrdinalIgnoreCase); // for this database (global + database level)
        var global = new HashSet<string>(StringComparer.OrdinalIgnoreCase);     // global only (SUPER etc.)
        var sawRoleGrant = false;

        foreach (var line in grants)
        {
            var m = GrantLine.Match(line);
            if (!m.Success) { sawRoleGrant = true; continue; } // "GRANT `role`@`%` TO `user`@`%`" has no ON

            var t = Target.Match(m.Groups["target"].Value.Trim());
            if (!t.Success) continue;

            var db = t.Groups["db"].Value;
            var obj = t.Groups["obj"].Value;
            if (obj != "*") continue; // table, column or routine level: not enough to call the whole database writable

            var privileges = SplitPrivileges(m.Groups["privs"].Value);

            if (db == "*")
            {
                global.UnionWith(privileges);
                applicable.UnionWith(privileges);
            }
            else if (DatabasePatternMatches(db[1..^1].Replace("``", "`"), database))
            {
                applicable.UnionWith(privileges);
            }
        }

        var all = applicable.Contains("ALL PRIVILEGES") || applicable.Contains("ALL");
        bool Has(string p) => all || applicable.Contains(p);

        var canSelect = Has("SELECT");
        var canInsert = Has("INSERT");
        var canUpdate = Has("UPDATE");
        var canDelete = Has("DELETE");

        var exempt = global.Contains("ALL PRIVILEGES") || global.Contains("ALL")
                     || global.Contains("SUPER") || global.Contains("CONNECTION_ADMIN");
        var serverWritable = !serverReadOnly || exempt;

        var facts = new List<PermissionFact>
        {
            new("Read data (SELECT)", canSelect),
            new("Add rows (INSERT)", canInsert),
            new("Change rows (UPDATE)", canUpdate),
            new("Delete rows (DELETE)", canDelete),
            new("Server is not in read_only mode", serverWritable)
        };

        var level = AccessLevelRule.Decide(canSelect, canInsert, canUpdate, canDelete, serverWritable);

        var source = !canSelect ? "this login has no SELECT permission on the whole database."
            : !serverWritable ? "the MySQL server is running in read_only mode."
            : "this login is missing INSERT, UPDATE or DELETE permission on the whole database.";

        var message = AccessLevelRule.Explain(level, source);
        if (level != AccessLevel.ReadWrite && sawRoleGrant)
            message += " Note: permissions that come from MySQL roles may not be visible to this check.";

        return PermissionCheckResult.Checked(level, facts, message);
    }

    /// <summary>"SELECT, INSERT (a, b), UPDATE" -> SELECT, UPDATE. Column-level entries are dropped.</summary>
    private static List<string> SplitPrivileges(string text)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var depth = 0;

        void Flush()
        {
            var item = current.ToString().Trim();
            current.Clear();
            if (item.Length > 0 && !item.Contains('(')) result.Add(item.ToUpperInvariant());
        }

        foreach (var ch in text)
        {
            if (ch == '(') depth++;
            else if (ch == ')') depth--;

            if (ch == ',' && depth == 0) Flush();
            else current.Append(ch);
        }
        Flush();

        return result;
    }

    /// <summary>In MySQL grants, _ and % are wildcards unless escaped with a backslash.</summary>
    public static bool DatabasePatternMatches(string pattern, string database)
    {
        var regex = new StringBuilder("^");
        for (var i = 0; i < pattern.Length; i++)
        {
            var c = pattern[i];
            if (c == '\\' && i + 1 < pattern.Length && pattern[i + 1] is '_' or '%' or '\\')
            {
                regex.Append(Regex.Escape(pattern[++i].ToString()));
            }
            else if (c == '_') regex.Append('.');
            else if (c == '%') regex.Append(".*");
            else regex.Append(Regex.Escape(c.ToString()));
        }
        regex.Append('$');

        return Regex.IsMatch(database, regex.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}

// ---------------------------------------------------------------- errors

public static class PermissionErrorMapper
{
    public static PermissionCheckResult FromListError(DatabaseListResult list)
    {
        var outcome = list.Outcome switch
        {
            ListOutcome.InvalidCredentials => PermissionOutcome.InvalidCredentials,
            ListOutcome.ServerUnreachable => PermissionOutcome.ServerUnreachable,
            ListOutcome.TimedOut => PermissionOutcome.TimedOut,
            _ => PermissionOutcome.Failed
        };
        return PermissionCheckResult.Error(outcome, list.Message ?? "The check failed.");
    }

    public static PermissionCheckResult FromSqlServer(int number, AuthenticationMode mode, string location, string database, string serverMessage)
    {
        // 4060: cannot open the database requested by the login. 916: no user for this login in that database.
        if (number is 4060 or 916)
            return PermissionCheckResult.Error(PermissionOutcome.AccessDenied,
                $"This login cannot open the database '{database}'. It may not exist, or the login has not been given access to it.");

        return FromListError(SqlServerErrorMapper.Map(number, mode, location, serverMessage));
    }

    public static PermissionCheckResult FromMySql(int code, string location, string database, string serverMessage)
    {
        // 1044: access denied for user to database. 1049: unknown database.
        if (code == 1044)
            return PermissionCheckResult.Error(PermissionOutcome.AccessDenied,
                $"This login is not allowed to use the database '{database}'.");

        if (code == 1049)
            return PermissionCheckResult.Error(PermissionOutcome.DatabaseNotFound,
                $"The database '{database}' does not exist on this server any more.");

        return FromListError(MySqlErrorMapper.Map(code, location, serverMessage));
    }
}

// ---------------------------------------------------------------- Access (file based)

/// <summary>
/// Access has no server and no login to ask. What decides ReadOnly/ReadWrite is the file system,
/// seen by the account the Agent service runs under (usually SYSTEM), because this runs inside the Worker.
/// Nothing in the file is changed: the file is opened (never truncated) and closed, and a tiny temp file
/// is created and removed in the same folder to prove the Access lock file (.laccdb) can be created.
/// It does NOT open the file with the Access driver, so a password-protected database is not detected here.
/// </summary>
public sealed class AccessPermissionChecker : IPermissionChecker
{
    public DatabaseProvider Provider => DatabaseProvider.Access;

    public Task<PermissionCheckResult> CheckAsync(DatabaseSelection selection, CancellationToken ct) =>
        Task.FromResult(Check(selection.Location, ct));

    public static PermissionCheckResult Check(string path, CancellationToken ct)
    {
        if (!File.Exists(path))
            return PermissionCheckResult.Error(PermissionOutcome.FileNotFound,
                "The file was not found. It may have been moved or deleted, or the Agent service cannot see that folder.");

        ct.ThrowIfCancellationRequested();

        // 1. Can we read it, and is it really an Access file?
        byte[] header;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            header = new byte[32];
            var read = stream.Read(header, 0, header.Length);
            Array.Resize(ref header, read);
        }
        catch (UnauthorizedAccessException)
        {
            return PermissionCheckResult.Error(PermissionOutcome.AccessDenied,
                "The Agent service account is not allowed to read this file. " +
                "If it is inside a user's folder (Documents, Desktop), give the Agent service account (SYSTEM by default) Read access to it, or move the file to a shared folder.");
        }
        catch (IOException)
        {
            return PermissionCheckResult.Error(PermissionOutcome.Failed,
                "The file is opened exclusively by another program, so the Agent cannot share it. Close it there or switch it to shared mode.");
        }

        if (!LooksLikeAccessFile(header))
            return PermissionCheckResult.Error(PermissionOutcome.Failed, "This file is not a valid Access database (.accdb / .mdb).");

        ct.ThrowIfCancellationRequested();

        // 2. Can we write to it?
        var notMarkedReadOnly = !File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly);
        var canOpenForWrite = notMarkedReadOnly && CanOpenForWrite(path);
        var canCreateInFolder = CanCreateFileInFolder(path);

        var facts = new List<PermissionFact>
        {
            new("Read the file", true),
            new("File is not marked read-only", notMarkedReadOnly),
            new("Open the file for writing", canOpenForWrite),
            new("Create files in its folder (needed for the Access lock file)", canCreateInFolder)
        };

        var canWrite = canOpenForWrite && canCreateInFolder;
        var level = AccessLevelRule.Decide(true, canWrite, canWrite, canWrite, canWrite);

        var source = !notMarkedReadOnly ? "the file is marked read-only."
            : !canOpenForWrite ? "the Agent service account has no write permission on the file."
            : "the Agent service account cannot create files in the folder, which Access needs for its lock file.";

        return PermissionCheckResult.Checked(level, facts, AccessLevelRule.Explain(level, source));
    }

    /// <summary>Access files start with a few bytes, then "Standard Jet DB" (.mdb) or "Standard ACE DB" (.accdb).</summary>
    public static bool LooksLikeAccessFile(byte[] header)
    {
        if (header.Length < 19) return false;

        var text = Encoding.ASCII.GetString(header, 4, 15);
        return text is "Standard Jet DB" or "Standard ACE DB";
    }

    private static bool CanOpenForWrite(string path)
    {
        try
        {
            // FileMode.Open never truncates or creates. We only ask the OS "may I?", then let go without writing a byte.
            using var _ = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static bool CanCreateFileInFolder(string path)
    {
        var folder = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(folder)) return false;

        try
        {
            var temp = Path.Combine(folder, ".pw-write-check-" + Guid.NewGuid().ToString("N") + ".tmp");
            using var _ = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 1, FileOptions.DeleteOnClose);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }
}
