using Microsoft.Extensions.Logging;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    /// <summary>
    /// BR-073: a doctor who has not started today's shift AbsentAfterMinutes after it was due to begin is marked absent,
    /// and every patient booked in that shift is told. A doctor who comes later can still start the shift.
    /// </summary>
    public class ShiftAbsenceService : IShiftAbsenceService
    {
        // Bookings still to be seen; one already being examined or done is not affected
        private static readonly string[] AffectedStatuses =
        {
            AppointmentConstants.PendingStatus,
            AppointmentConstants.ConfirmedStatus,
            AppointmentConstants.CheckedInStatus
        };

        private readonly IWorkShiftRepository _workShifts;
        private readonly IAppointmentRepository _appointments;
        private readonly IAuditLogService _audit;
        private readonly INotificationService? _notifications;
        private readonly ILogger<ShiftAbsenceService>? _logger;

        public ShiftAbsenceService(IWorkShiftRepository workShifts, IAppointmentRepository appointments, IAuditLogService audit,
            INotificationService? notifications = null, ILogger<ShiftAbsenceService>? logger = null)
        {
            _workShifts = workShifts;
            _appointments = appointments;
            _audit = audit;
            _notifications = notifications;
            _logger = logger;
        }

        public async Task<int> MarkMissedShiftsAsync(CancellationToken cancellationToken = default)
        {
            var now = ClinicClock.Now;
            var today = DateOnly.FromDateTime(now);
            var time = TimeOnly.FromDateTime(now).ToTimeSpan();
            var grace = TimeSpan.FromMinutes(WorkShiftConstants.AbsentAfterMinutes);

            // Not marked yet (a leave without a substitute is already marked), not started, past the grace time and not
            // over: a shift that is over is left to the end of the day
            var missed = (await _workShifts.GetDoctorShiftsOnDateAsync(today))
                .Where(shift => shift.IsPresent == null
                    && shift.ActualStartTime == null
                    && time >= shift.ShiftStart.ToTimeSpan() + grace
                    && time < shift.ShiftEnd.ToTimeSpan())
                .ToList();

            var marked = 0;
            foreach (var found in missed)
            {
                var shift = await _workShifts.GetByIdAsync(found.Id);
                if (shift == null || shift.IsPresent != null || shift.ActualStartTime != null)
                {
                    continue;
                }

                shift.IsPresent = false;
                shift.AbsenceReason = WorkShiftConstants.AutoAbsenceReason;
                shift.UpdatedAt = ClinicClock.UtcNow;
                _workShifts.Update(shift);
                await _workShifts.SaveChangesAsync();
                marked++;

                await _audit.LogAsync(AuditConstants.ShiftAutoAbsent, AuditConstants.StaffScheduleEntity, shift.Id.ToString(),
                    new { IsPresent = (bool?)null }, new { shift.IsPresent, shift.AbsenceReason });

                await NotifyPatientsAsync(shift, found.StaffProfile?.FullName ?? shift.StaffProfile?.FullName, cancellationToken);
            }
            return marked;
        }

        private async Task NotifyPatientsAsync(StaffSchedule shift, string? doctorName, CancellationToken cancellationToken)
        {
            if (_notifications == null)
            {
                return;
            }

            var appointments = (await _appointments.GetDoctorAppointmentsAsync(shift.StaffProfileId, shift.ScheduleDate, shift.ScheduleDate))
                .Where(appointment => AffectedStatuses.Contains(appointment.Status) && InShift(appointment, shift))
                .ToList();

            foreach (var appointment in appointments)
            {
                try
                {
                    var message = string.Format(NotificationConstants.Text.ShiftAbsentForPatientMessage,
                        DoctorTitle(doctorName), shift.ShiftStart.ToString("HH:mm"), shift.ShiftEnd.ToString("HH:mm"),
                        shift.ScheduleDate.ToString("dd/MM/yyyy"), appointment.TimeSlotStart?.ToString("HH:mm") ?? shift.ShiftStart.ToString("HH:mm"));
                    await _notifications.NotifyPatientAsync(appointment.PatientId,
                        new NotificationContent(NotificationConstants.Text.ShiftAbsentForPatientTitle, message,
                            NotificationConstants.Reference.Appointment, appointment.Id.ToString()),
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    // The absence is saved; a failed notice must not undo it or stop the others
                    _logger?.LogError(ex, "Shift absence notice failed for appointment {AppointmentId}", appointment.Id);
                }
            }
        }

        // A booking with a time belongs to the shift its time falls in; one checked in without a time (walk-in) to the
        // doctor's shift of the day
        private static bool InShift(Appointment appointment, StaffSchedule shift) =>
            appointment.TimeSlotStart is { } start
                ? start >= shift.ShiftStart && start < shift.ShiftEnd
                : appointment.Status == AppointmentConstants.CheckedInStatus;

        private static string DoctorTitle(string? fullName)
        {
            var name = fullName?.Trim();
            if (string.IsNullOrEmpty(name))
            {
                return "Bác sĩ";
            }
            return name.StartsWith("BS.", StringComparison.OrdinalIgnoreCase) ? name : $"BS. {name}";
        }
    }
}
