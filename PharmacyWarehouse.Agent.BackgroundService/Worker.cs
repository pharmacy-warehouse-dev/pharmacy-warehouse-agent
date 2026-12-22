using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;

namespace PharmacyWarehouse.Agent.BackgroundService
{
    public class Worker : Microsoft.Extensions.Hosting.BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly DiscoveryPollingLoop _discoveryLoop;

        public Worker(
            ILogger<Worker> logger,
            DiscoveryPollingLoop discoveryLoop)
        {
            _logger = logger;
            _discoveryLoop = discoveryLoop;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            _logger.LogInformation("Agent Worker started.");

            await _discoveryLoop.RunAsync(stoppingToken);

            _logger.LogInformation("Agent Worker stopped.");
        }
    }
}