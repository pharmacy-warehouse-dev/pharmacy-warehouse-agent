using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.Versioning;
using System.ServiceProcess;
using Microsoft.Win32;
using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

[SupportedOSPlatform("windows")]
public sealed class WindowsMySqlServiceSource : IMySqlServiceSource
{
    private const string ServicesKey = @"SYSTEM\CurrentControlSet\Services\";

    public IReadOnlyList<MySqlServiceInfo> GetServices(CancellationToken ct)
    {
        var result = new List<MySqlServiceInfo>();
        var services = ServiceController.GetServices();

        try
        {
            foreach (var service in services)
            {
                ct.ThrowIfCancellationRequested();

                var imagePath = ReadImagePath(service.ServiceName);
                if (imagePath is null) continue;

                // Cheap pre-filter BEFORE asking the service for its status: querying the
                // status of an unrelated service can fail, and that must not break MySQL discovery.
                if (!imagePath.Contains("mysqld", StringComparison.OrdinalIgnoreCase) &&
                    !imagePath.Contains("mariadbd", StringComparison.OrdinalIgnoreCase))
                    continue;

                var state = service.Status == ServiceControllerStatus.Running
                    ? CandidateState.Running
                    : CandidateState.Stopped;

                result.Add(new MySqlServiceInfo(service.ServiceName, imagePath, state));
            }
        }
        finally
        {
            foreach (var s in services) s.Dispose();
        }

        return result;
    }

    private static string? ReadImagePath(string serviceName)
    {
        using var key = Registry.LocalMachine.OpenSubKey(ServicesKey + serviceName);
        return key?.GetValue("ImagePath") as string;
    }
}