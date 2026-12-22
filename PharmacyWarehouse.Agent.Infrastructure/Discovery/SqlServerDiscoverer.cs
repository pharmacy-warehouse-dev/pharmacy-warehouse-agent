using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

using PharmacyWarehouse.Agent.Application.Discovery;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

public sealed class SqlServerDiscoverer : IServerDiscoverer
{
    private readonly ISqlServerInstanceSource _source;

    public SqlServerDiscoverer(ISqlServerInstanceSource source) => _source = source;

    public DatabaseProvider Provider => DatabaseProvider.SqlServer;

    public Task<IReadOnlyList<DiscoveryCandidate>> DiscoverAsync(CancellationToken ct)
    {
        var instances = _source.GetInstalledInstances(ct);

        IReadOnlyList<DiscoveryCandidate> candidates = instances
            .Select(i =>
            {
                var location = SqlInstanceNaming.ToLocation(i.InstanceName);
                return new DiscoveryCandidate(
                    DatabaseProvider.SqlServer,
                    DisplayName: location,
                    Location: location,
                    State: i.State,
                    Credentials: CredentialRequirement.Unknown); // can't know without connecting
            })
            .ToList();

        return Task.FromResult(candidates);
    }
}
