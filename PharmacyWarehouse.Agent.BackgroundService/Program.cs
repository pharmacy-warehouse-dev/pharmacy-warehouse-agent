using PharmacyWarehouse.Agent.Infrastructure;
using PharmacyWarehouse.Agent.Infrastructure.Persistence;

namespace PharmacyWarehouse.Agent.BackgroundService;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        SqliteDatabaseInitializer.EnsureCreated();

        builder.Services.AddAgentDiscovery();

        builder.Services.AddSchemaSync(
            builder.Configuration["Backend:BaseUrl"]
            ?? throw new InvalidOperationException(
                "Backend:BaseUrl is missing."));

        builder.Services.AddHostedService<Worker>();

        var host = builder.Build();
        host.Run();
    }
}