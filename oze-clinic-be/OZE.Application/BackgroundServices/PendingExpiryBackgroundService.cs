using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;

namespace OZE.Application.BackgroundServices
{
    /// <summary>
    /// Every few minutes: an online booking still PENDING less than ConfirmCutoffHours before its time is cancelled
    /// ("Quá hạn xác nhận"), its slot is freed and the patient is told.
    /// </summary>
    public class PendingExpiryBackgroundService : BackgroundService
    {
        private const int CheckIntervalMinutes = 5;

        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<PendingExpiryBackgroundService> _logger;

        public PendingExpiryBackgroundService(IServiceScopeFactory scopeFactory, ILogger<PendingExpiryBackgroundService> logger)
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
                    var count = await ExpireAsync(stoppingToken);
                    if (count > 0)
                    {
                        _logger.LogInformation("Unconfirmed appointments cancelled: {Count}.", count);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unexpected error in PendingExpiryBackgroundService.");
                }

                await Task.Delay(TimeSpan.FromMinutes(CheckIntervalMinutes), stoppingToken);
            }
        }

        private async Task<int> ExpireAsync(CancellationToken cancellationToken)
        {
            using var scope = _scopeFactory.CreateScope();
            var appointments = scope.ServiceProvider.GetRequiredService<IAppointmentRepository>();
            var audit = scope.ServiceProvider.GetRequiredService<IAuditLogService>();
            var notifications = scope.ServiceProvider.GetService<INotificationService>();

            var cutoffHours = AppointmentService.ConfirmCutoffHoursOf(
                await appointments.GetConfigValueAsync(ConfigKeyConstants.BookingConfirmCutoffHours));
            var cutoff = ClinicClock.Now.AddHours(cutoffHours);
            var expired = await appointments.CancelUnconfirmedAsync(cutoff, AppointmentConstants.ExpiredReason, cancellationToken);
            foreach (var appointment in expired)
            {
                await audit.LogAsync(AuditConstants.AppointmentAutoExpired, AuditConstants.AppointmentEntity, appointment.Id.ToString(),
                    new { Status = AppointmentConstants.PendingStatus }, new { appointment.Status }, appointment.CancellationReason);

                if (notifications == null)
                {
                    continue;
                }
                try
                {
                    var message = string.Format(NotificationConstants.Text.AppointmentExpiredMessage,
                        appointment.TimeSlotStart?.ToString("HH:mm") ?? string.Empty, appointment.AppointmentDate.ToString("dd/MM/yyyy"), cutoffHours);
                    await notifications.NotifyPatientAsync(appointment.PatientId,
                        new NotificationContent(NotificationConstants.Text.AppointmentExpiredTitle, message,
                            NotificationConstants.Reference.Appointment, appointment.Id.ToString()),
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    // The cancellation is saved; a failed notice must not undo it
                    _logger.LogError(ex, "Expired-appointment notice failed for appointment {AppointmentId}", appointment.Id);
                }
            }
            return expired.Count;
        }
    }
}
