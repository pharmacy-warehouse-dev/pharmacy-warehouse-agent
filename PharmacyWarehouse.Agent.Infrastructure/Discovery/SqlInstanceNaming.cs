using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

public static class SqlInstanceNaming
{
    public const string DefaultInstanceName = "MSSQLSERVER";

    public static bool IsDefault(string instanceName) =>
        instanceName.Equals(DefaultInstanceName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Default instance: MSSQLSERVER. Named instance: MSSQL$NAME.</summary>
    public static string ToServiceName(string instanceName) =>
        IsDefault(instanceName) ? DefaultInstanceName : "MSSQL$" + instanceName;

    /// <summary>The "Data Source" value a client would use on this machine.</summary>
    public static string ToLocation(string instanceName) =>
        IsDefault(instanceName) ? "localhost" : @"localhost\" + instanceName;
}
