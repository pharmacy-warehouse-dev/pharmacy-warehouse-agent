using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

public sealed record MySqlServiceInfo(string ServiceName, string ImagePath, CandidateState State);

public interface IMySqlServiceSource
{
    /// <summary>Windows services that MAY be MySQL/MariaDB (decided later by parsing the ImagePath).</summary>
    IReadOnlyList<MySqlServiceInfo> GetServices(CancellationToken ct);
}