using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.ComponentModel;
using System.Runtime.Versioning;
using System.ServiceProcess;
using Microsoft.Win32;
using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

[SupportedOSPlatform("windows")]
public sealed class WindowsSqlServerInstanceSource : ISqlServerInstanceSource
{
    private const string InstanceNamesKey = @"SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL";
    private const int ErrorServiceDoesNotExist = 1060;

    public IReadOnlyList<SqlInstanceInfo> GetInstalledInstances(CancellationToken ct)
    {
        // 32-bit and 64-bit SQL Server instances register in different registry views.
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            ct.ThrowIfCancellationRequested();

            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var key = hklm.OpenSubKey(InstanceNamesKey);
            if (key is null) continue; // SQL Server not installed in this view: not an error

            foreach (var name in key.GetValueNames())
                if (!string.IsNullOrWhiteSpace(name)) names.Add(name);
        }

        var result = new List<SqlInstanceInfo>();
        foreach (var name in names)
        {
            ct.ThrowIfCancellationRequested();

            var state = GetServiceState(SqlInstanceNaming.ToServiceName(name));
            if (state is null) continue; // registry entry without a service: stale, skip it

            result.Add(new SqlInstanceInfo(name, state.Value));
        }
        return result;
    }

    private static CandidateState? GetServiceState(string serviceName)
    {
        try
        {
            using var service = new ServiceController(serviceName);
            return service.Status == ServiceControllerStatus.Running
                ? CandidateState.Running
                : CandidateState.Stopped;
        }
        catch (InvalidOperationException ex) when (ex.InnerException is Win32Exception { NativeErrorCode: ErrorServiceDoesNotExist })
        {
            return null; // the service genuinely doesn't exist; any other error should surface as a real failure
        }
    }
}
