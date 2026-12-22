using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Globalization;
using System.Text;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

public sealed record MySqlCommandLine(string ExecutablePath, string? DefaultsFile, int? Port)
{
    public string ExecutableName =>
        ExecutablePath[(ExecutablePath.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
}

/// <summary>Reads a Windows service ImagePath and decides: is this a MySQL/MariaDB server?</summary>
public static class MySqlServiceCommandLine
{
    private static readonly HashSet<string> ServerExecutables =
        new(StringComparer.OrdinalIgnoreCase) { "mysqld.exe", "mysqld-nt.exe", "mariadbd.exe" };

    private const string DefaultsFileArg = "--defaults-file=";
    private const string PortArg = "--port=";

    /// <returns>null if the ImagePath is not a MySQL/MariaDB server executable.</returns>
    public static MySqlCommandLine? Parse(string? imagePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath)) return null;

        var text = imagePath.Trim();
        string exe, args;

        if (text.StartsWith('"'))
        {
            var end = text.IndexOf('"', 1);
            if (end < 0) return null;
            exe = text[1..end];
            args = text[(end + 1)..];
        }
        else
        {
            var idx = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (idx < 0) return null;
            exe = text[..(idx + 4)];
            args = text[(idx + 4)..];
        }

        var parsed = new MySqlCommandLine(exe, null, null);
        if (!ServerExecutables.Contains(parsed.ExecutableName)) return null;

        string? defaultsFile = null;
        int? port = null;

        foreach (var token in Tokenize(args))
        {
            if (token.StartsWith(DefaultsFileArg, StringComparison.OrdinalIgnoreCase))
            {
                var value = token[DefaultsFileArg.Length..];
                if (!string.IsNullOrWhiteSpace(value)) defaultsFile = value;
            }
            else if (token.StartsWith(PortArg, StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(token[PortArg.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var p) &&
                     p is > 0 and <= 65535)
            {
                port = p;
            }
        }

        return parsed with { DefaultsFile = defaultsFile, Port = port };
    }

    /// <summary>
    /// Splits on spaces, but not inside quotes, and removes the quote characters.
    /// Handles both --defaults-file="C:\a b\my.ini" and "--defaults-file=C:\a b\my.ini".
    /// </summary>
    private static List<string> Tokenize(string args)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        foreach (var ch in args)
        {
            if (ch == '"') { inQuotes = !inQuotes; continue; }

            if (char.IsWhiteSpace(ch) && !inQuotes)
            {
                if (current.Length > 0) { tokens.Add(current.ToString()); current.Clear(); }
                continue;
            }
            current.Append(ch);
        }

        if (current.Length > 0) tokens.Add(current.ToString());
        return tokens;
    }
}