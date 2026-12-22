using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

public sealed record SqlInstanceInfo(string InstanceName, CandidateState State);

public interface ISqlServerInstanceSource
{
    /// <summary>Installed instances on this machine. Empty list if SQL Server isn't installed.</summary>
    IReadOnlyList<SqlInstanceInfo> GetInstalledInstances(CancellationToken ct);
}