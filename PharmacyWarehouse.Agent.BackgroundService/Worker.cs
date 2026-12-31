using PharmacyWarehouse.Agent.Application.Discovery.Mailbox;
using PharmacyWarehouse.Agent.Application.Heartbeat;
using PharmacyWarehouse.Agent.Application.Schema;

namespace PharmacyWarehouse.Agent.BackgroundService
{
    public class Worker : Microsoft.Extensions.Hosting.BackgroundService
    {
        private readonly ILogger<Worker> _logger;
        private readonly DiscoveryPollingLoop _discoveryLoop;
        private readonly SchemaSyncService _schemaSync;

        private readonly HeartbeatService _heartbeat;

        public Worker(
            ILogger<Worker> logger,
            DiscoveryPollingLoop discoveryLoop,
            SchemaSyncService schemaSync,
            HeartbeatService heartbeat)
        {
            _logger = logger;
            _discoveryLoop = discoveryLoop;
            _schemaSync = schemaSync;
            _heartbeat = heartbeat;
        }

        protected override async Task ExecuteAsync(
            CancellationToken stoppingToken)
        {
            _logger.LogInformation("Agent Worker started.");

            await Task.WhenAll(
                _discoveryLoop.RunAsync(stoppingToken),
                RunSchemaSyncAsync(stoppingToken),
                RunHeartbeatAsync(stoppingToken));

            _logger.LogInformation("Agent Worker stopped.");
        }

        private async Task RunHeartbeatAsync(CancellationToken ct)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
            string? lastProblem = null;

            // The first heartbeat goes out at once, then one every minute.
            do
            {
                _logger.LogInformation("Heartbeat attempt started.");
                try
                {
                    var result = await _heartbeat.SendOnceAsync(ct);
                    _logger.LogInformation(
                       "Heartbeat result: Succeeded={Succeeded}, StatusCode={StatusCode}, Message={Message}",
                       result.Succeeded,
                       result.StatusCode,
                       result.Message);

                    var problem = result.Succeeded ? null : $"{result.StatusCode}: {result.Message}";

                    // Log changes only, not the same line every minute.
                    if (problem != lastProblem)
                    {
                        if (problem is null) _logger.LogInformation("Heartbeat restored.");
                        else _logger.LogWarning("Heartbeat failed. {Problem}", problem);
                        lastProblem = problem;
                    }
                }
                catch (Exception ex) when (!ct.IsCancellationRequested)
                {
                    _logger.LogError(ex, "Heartbeat failed.");
                }
            }
            while (await timer.WaitForNextTickAsync(ct));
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