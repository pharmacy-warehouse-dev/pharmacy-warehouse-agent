using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Application.Discovery;
using PharmacyWarehouse.Agent.Application.Schema;
using PharmacyWarehouse.Agent.Infrastructure.Backend;
using PharmacyWarehouse.Agent.Infrastructure.Discovery;
using PharmacyWarehouse.Agent.Infrastructure.Persistence;
using PharmacyWarehouse.Agent.Infrastructure.Schema;

namespace PharmacyWarehouse.Agent.Infrastructure;

public static class SchemaSyncComposition
{
    // Call after AddAgentDiscovery().
    public static IServiceCollection AddSchemaSync(
        this IServiceCollection services,
        string baseUrl)
    {
        if (!baseUrl.EndsWith('/'))
            baseUrl += "/";

        services.AddSingleton<ISessionStore>(sp =>
            new SqliteSessionStore(
                sp.GetRequiredService<ISecretProtector>()));

        services.AddSingleton<IDatabaseSelectionStore>(sp =>
            new SqliteDatabaseSelectionStore(
                sp.GetRequiredService<ISecretProtector>()));

        services.AddSingleton<ISchemaSyncStore>(
            new SqliteSchemaSyncStore(
                $"Data Source={AgentPaths.DatabaseFile}"));

        // SQL Server Schema Reader
        services.AddSingleton<ISchemaReader>(
            new SqlServerSchemaReader(selection =>
                new SqlConnection(
                    SqlServerDatabaseLister.BuildConnectionString(
                        selection.Location,
                        selection.DatabaseName!,
                        selection.Credentials!))));

        // MySQL Schema Reader
        services.AddSingleton<ISchemaReader, MySqlSchemaReader>();

        // Microsoft Access Schema Reader
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<ISchemaReader, AccessSchemaReader>();
        }

        services.AddSingleton<ISchemaApi>(sp => CreateApi(
            new HttpClient
            {
                BaseAddress = new Uri(baseUrl),
                Timeout = TimeSpan.FromSeconds(30)
            },
            sp.GetRequiredService<ISessionStore>()));

        services.AddSingleton(sp =>
        {
            var permissions =
                sp.GetRequiredService<PermissionCheckService>();

            return new SchemaSyncService(
                sp.GetRequiredService<ISchemaSyncStore>(),
                sp.GetRequiredService<IDatabaseSelectionStore>(),
                sp.GetServices<ISchemaReader>(),
                sp.GetRequiredService<ISchemaApi>(),
                async (selection, ct) =>
                {
                    var result = await permissions.CheckAsync(
                        selection, ct);

                    // Retry if the permission check could not run.
                    if (!result.WasChecked)
                        throw new InvalidOperationException(
                            "Permission check did not run.");

                    return result.Level;
                },
                TimeProvider.System);
        });

        return services;
    }

    private static SchemaApi CreateApi(
        HttpClient http,
        ISessionStore sessions)
    {
        var refresher = new TokenRefresher(
            http,
            async ct => (await sessions.GetAsync(ct))?.RefreshToken,
            async (token, expiresAt, ct) =>
            {
                var session = await sessions.GetAsync(ct)
                    ?? throw new InvalidOperationException(
                        "No saved session.");

                await sessions.SaveAsync(
                    session with
                    {
                        AccessToken = token,
                        AccessTokenExpiresAt = expiresAt
                    },
                    ct);
            });

        return new SchemaApi(
            http,
            async ct => (await sessions.GetAsync(ct))?.AccessToken,
            refresher.RefreshAsync);
    }
}