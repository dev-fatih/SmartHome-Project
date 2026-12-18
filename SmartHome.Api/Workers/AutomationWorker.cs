using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartHome.Api.Realtime;
using SmartHome.Core.Services;

namespace SmartHome.Api.Workers
{
    public sealed class AutomationWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly RealtimeBroadcaster _broadcaster;
        private readonly ILogger<AutomationWorker> _logger;

        public AutomationWorker(
            IServiceScopeFactory scopeFactory,
            RealtimeBroadcaster broadcaster,
            ILogger<AutomationWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _broadcaster = broadcaster;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            int tickCount = 0;
            using (var timer = new PeriodicTimer(TimeSpan.FromSeconds(10)))
            {
                while (!stoppingToken.IsCancellationRequested)
                {
                    try
                    {
                        using (IServiceScope scope = _scopeFactory.CreateScope())
                        {
                            SmartHomeService service = scope.ServiceProvider.GetRequiredService<SmartHomeService>();
                            int fired = await service.EvaluateDueAutomationsAsync(DateTime.UtcNow, stoppingToken);
                            if (fired > 0)
                            {
                                _logger.LogInformation("Executed {Count} scheduled automation(s).", fired);
                                await _broadcaster.BroadcastStateChangedAsync("automation_triggered", null, stoppingToken);
                            }

                            // Periodically keep ActivityLogs bounded (~every 15 minutes)
                            if (++tickCount % 90 == 0)
                            {
                                await service.PruneOldActivityLogsAsync(stoppingToken);
                            }
                        }
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        break;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error evaluating scheduled automations.");
                    }

                    await timer.WaitForNextTickAsync(stoppingToken);
                }
            }
        }
    }
}
