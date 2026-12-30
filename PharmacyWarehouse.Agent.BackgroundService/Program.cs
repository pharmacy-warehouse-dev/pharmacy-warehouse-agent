using PharmacyWarehouse.Agent.Infrastructure;
using PharmacyWarehouse.Agent.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace PharmacyWarehouse.Agent.BackgroundService;

public class Program
{
    public static void Main(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        builder.Services.AddWindowsService(o => o.ServiceName = "PharmacyWarehouseAgent");

        SqliteDatabaseInitializer.EnsureCreated();

        builder.Services.AddAgentDiscovery();

        builder.Services.AddSchemaSync(
            builder.Configuration["Backend:BaseUrl"]
            ?? throw new InvalidOperationException(
                "Backend:BaseUrl is missing."));

        builder.Services.AddHeartbeat(
            builder.Configuration["Backend:BaseUrl"]!,
            builder.Configuration["Heartbeat:ReadOnlyMode"],
            builder.Configuration["Heartbeat:ReadWriteMode"],
            typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

        builder.Services.AddHostedService<Worker>();

        var host = builder.Build();
        host.Run();
    }
}