using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;
using PharmacyWarehouse.Agent.Application.Schema;

namespace PharmacyWarehouse.Agent.BackgroundService
{
    public class Worker : Microsoft.Extensions.Hosting.BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly DiscoveryPollingLoop _discoveryLoop;
        private readonly SchemaSyncService _schemaSync;

        public Worker(
            ILogger<Worker> logger,
            DiscoveryPollingLoop discoveryLoop,
            SchemaSyncService schemaSync)
        {
            _logger = logger;
            _discoveryLoop = discoveryLoop;
            _schemaSync = schemaSync;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            _logger.LogInformation("Agent Worker started.");

            await Task.WhenAll(
                _discoveryLoop.RunAsync(stoppingToken),
                RunSchemaSyncAsync(stoppingToken));

            _logger.LogInformation("Agent Worker stopped.");
        }

        private async Task RunSchemaSyncAsync(CancellationToken ct)
        {
            using var timer = new PeriodicTimer(
                TimeSpan.FromSeconds(5));

            while (await timer.WaitForNextTickAsync(ct))
            {
                try
                {
                    await _schemaSync.RunOnceAsync(ct);
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Schema sync failed.");
                }
            }
        }
    }
}