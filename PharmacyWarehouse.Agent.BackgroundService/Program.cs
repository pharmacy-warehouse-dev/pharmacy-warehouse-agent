using PharmacyWarehouse.Agent.Infrastructure;

namespace PharmacyWarehouse.Agent.BackgroundService
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = Host.CreateApplicationBuilder(args);
            builder.Services.AddAgentDiscovery();
            builder.Services.AddHostedService<Worker>();

            var host = builder.Build();
            host.Run();
        }
    }
}