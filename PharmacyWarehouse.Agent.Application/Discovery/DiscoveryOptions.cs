using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Application.Discovery;

public sealed class DiscoveryOptions
{
    /// <summary>Hard limit for the whole scan. Should be >= the largest provider timeout.</summary>
    public TimeSpan OverallTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>Used for any provider that has no specific entry below.</summary>
    public TimeSpan DefaultProviderTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Initial values, to be tuned after real-world testing.</summary>
    public IReadOnlyDictionary<DatabaseProvider, TimeSpan> ProviderTimeouts { get; init; } =
        new Dictionary<DatabaseProvider, TimeSpan>
        {
            [DatabaseProvider.SqlServer] = TimeSpan.FromSeconds(10),
            [DatabaseProvider.MySql] = TimeSpan.FromSeconds(10),
            [DatabaseProvider.Access] = TimeSpan.FromSeconds(20)
        };

    public TimeSpan GetProviderTimeout(DatabaseProvider provider) =>
        ProviderTimeouts.TryGetValue(provider, out var t) ? t : DefaultProviderTimeout;
}
