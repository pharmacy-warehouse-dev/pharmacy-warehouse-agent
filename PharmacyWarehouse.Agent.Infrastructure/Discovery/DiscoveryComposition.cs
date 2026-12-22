using System.Runtime.Versioning;
using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Application.Discovery;
using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;
using PharmacyWarehouse.Agent.Infrastructure.Persistence;

namespace PharmacyWarehouse.Agent.Infrastructure.Discovery;

/// <summary>
/// The wiring in one place (same style as Program.cs: plain "new", no DI container yet).
/// WinForms uses CreateClient. The Worker uses CreatePollingLoop.
/// </summary>
public static class DiscoveryComposition
{
    public static DiscoveryClient CreateClient(ISecretProtector secrets) =>
        new(new SqliteDiscoveryMailbox(secrets));

    /// <summary>Saves the final choice (credentials encrypted). The Worker reads it later with GetAsync.</summary>
    public static IDatabaseSelectionStore CreateSelectionStore(ISecretProtector secrets) =>
        new SqliteDatabaseSelectionStore(secrets);

    [SupportedOSPlatform("windows")]
    public static DiscoveryPollingLoop CreatePollingLoop(ISecretProtector secrets, Action<string>? log = null)
    {
        var discovery = new DiscoveryService(
            new IServerDiscoverer[]
            {
                new SqlServerDiscoverer(new WindowsSqlServerInstanceSource()),
                new MySqlDiscoverer(new WindowsMySqlServiceSource(), new FileConfigReader()),
                new AccessDiscoverer()
            },
            new DiscoveryOptions());

        var listing = new DatabaseListingService(
            new IDatabaseLister[] { new SqlServerDatabaseLister(), new MySqlDatabaseLister() });

        var permissions = new PermissionCheckService(new IPermissionChecker[]
        {
            new SqlServerPermissionChecker(),
            new MySqlPermissionChecker(),
            new AccessPermissionChecker()
        });

        var processor = new DiscoveryRequestProcessor(new SqliteDiscoveryMailbox(secrets), discovery, listing, permissions);

        return new DiscoveryPollingLoop(processor, log: log);
    }
}
