using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OZE.Application.Interfaces;

namespace OZE.Application.BackgroundServices
{
    /// <summary>
    /// Every few minutes: once Clinic.EndOfDayTime has passed, the visits of the day still open (and those of earlier
    /// days, if the server was off) are closed: no-show, or cancelled with the reason. See AppointmentService.CloseAtEndOfDayAsync.
    /// </summary>
    public class EndOfDayBackgroundService : BackgroundService
    {
        private const int CheckIntervalMinutes = 5;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<EndOfDayBackgroundService> _logger;

        public EndOfDayBackgroundService(IServiceScopeFactory scopeFactory, ILogger<EndOfDayBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Brief initial delay so the application can finish startup completely
            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var count = await CloseAsync(stoppingToken);
                    if (count > 0)
                    {
                        _logger.LogInformation("Visits closed at the end of the day: {Count}.", count);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unexpected error in EndOfDayBackgroundService.");
                }

                await Task.Delay(TimeSpan.FromMinutes(CheckIntervalMinutes), stoppingToken);
            }
        }

        private async Task<int> CloseAsync(CancellationToken cancellationToken)
        {
            List<long> ids;
            using (var scope = _scopeFactory.CreateScope())
            {
                ids = await scope.ServiceProvider.GetRequiredService<IAppointmentService>().GetVisitsToCloseAsync(cancellationToken);
            }

            var closed = 0;
            foreach (var id in ids)
            {
                // One scope per visit: a visit that fails does not stop the others
                using var scope = _scopeFactory.CreateScope();
                try
                {
                    if (await scope.ServiceProvider.GetRequiredService<IAppointmentService>().CloseAtEndOfDayAsync(id, cancellationToken))
                    {
                        closed++;
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "End-of-day close failed for appointment {AppointmentId}", id);
                }
            }
            return closed;
        }
    }
}
