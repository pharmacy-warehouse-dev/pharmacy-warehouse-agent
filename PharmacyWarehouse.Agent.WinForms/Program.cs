using Microsoft.Extensions.Configuration;
using PharmacyWarehouse.Agent.Application.Auth;
using PharmacyWarehouse.Agent.Infrastructure.Backend;
using PharmacyWarehouse.Agent.Infrastructure.Discovery;
using PharmacyWarehouse.Agent.Infrastructure.Persistence;
using PharmacyWarehouse.Agent.Infrastructure.Security;
using PharmacyWarehouse.Setup.WinForms.Forms;
using PharmacyWarehouse.Agent.Infrastructure.Schema;

namespace PharmacyWarehouse.Setup.WinForms;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();

        try
        {
            // 1. SQLite file: create if missing, otherwise do nothing.
            SqliteDatabaseInitializer.EnsureCreated();

            // 2. Configuration.
            var config = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false)
                .Build();

            var baseUrl = config["Backend:BaseUrl"]
                          ?? throw new InvalidOperationException("Backend:BaseUrl is missing in appsettings.json.");
            if (!baseUrl.EndsWith('/')) baseUrl += "/";

            var warehouseType = config["Backend:WarehouseAccountType"];
            if (string.IsNullOrWhiteSpace(warehouseType))
                throw new InvalidOperationException("Backend:WarehouseAccountType is missing in appsettings.json.");

            var policy = new LoginPolicy(warehouseType, config["Backend:RequiredApprovalStatus"]);

            // 3. Wiring (small enough that no DI container is needed yet).
            var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(30) };
            var secrets = new DpapiSecretProtector();
            var loginService = new LoginService(
                new AuthApi(http),
                new SqliteSessionStore(secrets),
                policy);

            // Database Discovery talks to the Agent service through the mailbox in agent.db.
            var discoveryClient = DiscoveryComposition.CreateClient(secrets);
            var selectionStore = DiscoveryComposition.CreateSelectionStore(secrets);
            var syncStore = new SqliteSchemaSyncStore($"Data Source={AgentPaths.DatabaseFile}");
            
            Application.Run(new LoginForm(loginService, discoveryClient, selectionStore,syncStore));
        }
        catch (Exception ex)
        {
            MessageBox.Show("The Agent setup could not start:\n\n" + ex.Message,
                "Startup error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
