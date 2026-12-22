using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Application.Discovery;

/// <summary>
/// Strategy: one implementation per provider.
/// Contract:
///  - Found nothing  -> return an empty list (NOT an exception).
///  - Real failure   -> throw. DiscoveryService catches it and records it for this provider only.
///  - Must respect the CancellationToken.
/// </summary>
public interface IServerDiscoverer
{
    DatabaseProvider Provider { get; }

    Task<IReadOnlyList<DiscoveryCandidate>> DiscoverAsync(CancellationToken ct);
}
