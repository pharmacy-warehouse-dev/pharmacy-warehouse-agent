using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Globalization;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

public static class MyIniParser
{
    /// <summary>Reads "port" from the [mysqld] section. Last value wins (same as MySQL). Null if absent.</summary>
    public static int? ReadMysqldPort(string iniText)
    {
        var inMysqld = false;
        int? port = null;

        foreach (var raw in iniText.Split('\n'))
        {
            var line = StripComment(raw).Trim();
            if (line.Length == 0) continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                inMysqld = line.Equals("[mysqld]", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inMysqld) continue;

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();

            if (key.Equals("port", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var p) &&
                p is > 0 and <= 65535)
            {
                port = p;
            }
        }

        return port;
    }

    private static string StripComment(string line)
    {
        var i = line.IndexOfAny(new[] { '#', ';' });
        return i >= 0 ? line[..i] : line;
    }
}