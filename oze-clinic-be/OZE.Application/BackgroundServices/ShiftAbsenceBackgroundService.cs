using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OZE.Application.Interfaces;

namespace OZE.Application.BackgroundServices
{
    /// <summary>
    /// Every minute: a doctor's shift not started 15 minutes after it was due is marked absent and its patients are
    /// told (BR-073, ShiftAbsenceService).
    /// </summary>
    public class ShiftAbsenceBackgroundService : BackgroundService
    {
        private const int CheckIntervalMinutes = 1;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<ShiftAbsenceBackgroundService> _logger;

        public ShiftAbsenceBackgroundService(IServiceScopeFactory scopeFactory, ILogger<ShiftAbsenceBackgroundService> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            // Brief initial delay so the application can finish startup completely
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _scopeFactory.CreateScope();
                    var count = await scope.ServiceProvider.GetRequiredService<IShiftAbsenceService>().MarkMissedShiftsAsync(stoppingToken);
                    if (count > 0)
                    {
                        _logger.LogInformation("Shifts marked absent: {Count}.", count);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unexpected error in ShiftAbsenceBackgroundService.");
                }

                await Task.Delay(TimeSpan.FromMinutes(CheckIntervalMinutes), stoppingToken);
            }
        }
    }
}
