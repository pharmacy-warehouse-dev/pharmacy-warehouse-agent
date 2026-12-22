using Microsoft.Extensions.DependencyInjection;
using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Application.Discovery;
using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;
using PharmacyWarehouse.Agent.Infrastructure.Discovery;
using PharmacyWarehouse.Agent.Infrastructure.Persistence;
using PharmacyWarehouse.Agent.Infrastructure.Security;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace PharmacyWarehouse.Agent.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddAgentDiscovery(
        this IServiceCollection services)
    {
        // SQL Server
        services.AddSingleton<ISqlServerInstanceSource,
            WindowsSqlServerInstanceSource>();

        services.AddSingleton<IServerDiscoverer,
            SqlServerDiscoverer>();

        // MySQL
        services.AddSingleton<IMySqlServiceSource,
            WindowsMySqlServiceSource>();

        services.AddSingleton<IConfigFileReader,
            FileConfigReader>();

        services.AddSingleton<IServerDiscoverer,
            MySqlDiscoverer>();

        // Access
        services.AddSingleton<IServerDiscoverer,
            AccessDiscoverer>();

        // Database listing
        services.AddSingleton<IDatabaseLister,
            SqlServerDatabaseLister>();

        services.AddSingleton<IDatabaseLister,
            MySqlDatabaseLister>();

        // Discovery services
        services.AddSingleton<DiscoveryOptions>();
        services.AddSingleton<DiscoveryService>();
        services.AddSingleton<DatabaseListingService>();

        // Permission checkers
        services.AddSingleton<IPermissionChecker, SqlServerPermissionChecker>();
        services.AddSingleton<IPermissionChecker, MySqlPermissionChecker>();
        services.AddSingleton<IPermissionChecker, AccessPermissionChecker>();

        // Permission service
        services.AddSingleton<PermissionCheckService>();

        // Secret protection
        services.AddSingleton<ISecretProtector, DpapiSecretProtector>();

        // SQLite mailbox
        services.AddSingleton<IDiscoveryMailbox,
            SqliteDiscoveryMailbox>();

        // Request processing
        services.AddSingleton<DiscoveryRequestProcessor>();
        services.AddSingleton<DiscoveryPollingLoop>();

        return services;
    }
}