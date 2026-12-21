using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Common.Constants;

namespace OZE.Application.Services
{
    /// <summary>
    /// BR-073: a doctor's shift that is over and was never started is marked absent. A doctor who starts late is not
    /// absent (the shift shows how many minutes late it was started). Today's and yesterday's shifts are checked, so a
    /// shift that ended while the server was off is still marked.
    /// </summary>
    public class ShiftAbsenceService : IShiftAbsenceService
    {
        private readonly IWorkShiftRepository _workShifts;
        private readonly IAuditLogService _audit;

        public ShiftAbsenceService(IWorkShiftRepository workShifts, IAuditLogService audit)
        {
            _workShifts = workShifts;
            _audit = audit;
        }

        public async Task<int> MarkMissedShiftsAsync(CancellationToken cancellationToken = default)
        {
            var now = ClinicClock.Now;
            var today = DateOnly.FromDateTime(now);
            var time = TimeOnly.FromDateTime(now).ToTimeSpan();

            var marked = 0;
            foreach (var date in new[] { today.AddDays(-1), today })
            {
                // Not marked yet (a leave without a substitute is already marked), never started, and over
                var missed = (await _workShifts.GetDoctorShiftsOnDateAsync(date))
                    .Where(shift => shift.IsPresent == null
                        && shift.ActualStartTime == null
                        && (date < today || time >= shift.ShiftEnd.ToTimeSpan()))
                    .ToList();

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
                }
            }
            return marked;
        }
    }
}
