using Microsoft.EntityFrameworkCore;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OZE.Persistence.Repositories
{
    
    public class WorkShiftRepository : IWorkShiftRepository
    {
        private readonly AppIdentityDbContext context;
        public WorkShiftRepository(AppIdentityDbContext _context)
        {
            context = _context;
        }
        public Task<string?> GetConfigValueAsync(string configKey) =>
            context.SystemConfigurations.ValueOfAsync(configKey);

        public async Task AddAsync(StaffSchedule schedule)
        {
            await context.StaffSchedules.AddAsync(schedule);
        }

        public async Task AddRangeAsync(IEnumerable<StaffSchedule> schedules)
        {
            await context.StaffSchedules.AddRangeAsync(schedules);
        }

        public async Task<List<StaffSchedule>> GetAllAsync(DateOnly fromDate, DateOnly toDate, string? staffUserId, int? roomId)
        {
            var shifts = context.StaffSchedules
                .AsNoTracking()
                .Include(x => x.StaffProfile)
                .Include(x => x.Room)
                .Where(x => x.ScheduleDate >= fromDate && x.ScheduleDate <= toDate);

            if (!string.IsNullOrWhiteSpace(staffUserId))
            {
                shifts = shifts.Where(x => x.StaffProfile.UserId == staffUserId);
            }

            if (roomId.HasValue)
            {
                shifts = shifts.Where(x => x.RoomId == roomId);
            }

            return await shifts
                .OrderBy(x => x.ScheduleDate)
                .ThenBy(x => x.ShiftStart)
                .ToListAsync();
        }

        public async Task<StaffSchedule?> GetByIdAsync(long id)
        {
            return await context.StaffSchedules
                .Include(x => x.StaffProfile)
                .Include(x => x.Room)
                .FirstOrDefaultAsync(x => x.Id == id);
        }
            
        public async Task<int> CountRunningShiftsInRoomAsync(StaffSchedule shift, TimeOnly now)
        {
            return await context.StaffSchedules
                .Where(x => x.RoomId == shift.RoomId
                    && x.ScheduleDate == shift.ScheduleDate
                    && x.Id != shift.Id
                    && x.StaffProfileId != shift.StaffProfileId
                    && x.ActualStartTime != null
                    && x.ActualEndTime == null
                    && x.ShiftStart < shift.ShiftEnd
                    && x.ShiftEnd > shift.ShiftStart
                    && x.ShiftEnd > now)
                .Select(x => x.StaffProfileId)
                .Distinct()
                .CountAsync();
        }

        public async Task<int> CountRoomOverlapsAsync(int roomId, DateOnly scheduleDate, TimeOnly shiftStart, TimeOnly shiftEnd, long? excludeShiftId = null)
        {
            return await context.StaffSchedules.CountAsync(x =>
                x.RoomId == roomId
                && x.ScheduleDate == scheduleDate
                && x.Id != excludeShiftId
                && x.ShiftStart < shiftEnd
                && shiftStart < x.ShiftEnd);
        }

        public async Task<int> CountReceptionOverlapsAsync(DateOnly scheduleDate, TimeOnly shiftStart, TimeOnly shiftEnd, long? excludeShiftId = null)
        {
            return await context.StaffSchedules.CountAsync(x =>
                x.RoomId == null
                && x.ScheduleDate == scheduleDate
                && x.Id != excludeShiftId
                && x.ShiftStart < shiftEnd
                && shiftStart < x.ShiftEnd
                && context.UserRoles.Any(ur => ur.UserId == x.StaffProfile.UserId
                    && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == RoleConstants.ReceptionistRole)));
        }

        public async Task<bool> IsReceptionistAsync(int staffProfileId)
        {
            return await context.StaffProfiles.AnyAsync(s => s.Id == staffProfileId
                && context.UserRoles.Any(ur => ur.UserId == s.UserId
                    && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == RoleConstants.ReceptionistRole)));
        }

        public async Task<bool> HasOverlapAsync(int staffProfileId, DateOnly scheduleDate, TimeOnly shiftStart, TimeOnly shiftEnd, long? excludeShiftId = null)
        {
            return await context.StaffSchedules.AnyAsync(x =>
                x.StaffProfileId == staffProfileId
                && x.ScheduleDate == scheduleDate
                && x.Id != excludeShiftId
                && x.ShiftStart < shiftEnd
                && shiftStart < x.ShiftEnd);
        }

        public async Task<bool> HasBookedAppointmentsAsync(int staffProfileId, DateOnly scheduleDate, TimeOnly shiftStart, TimeOnly shiftEnd)
        {
            // An appointment belongs to the shift when its time slot overlaps the shift time
            return await context.Appointments.AnyAsync(x =>
                x.DoctorId == staffProfileId
                && x.AppointmentDate == scheduleDate
                && x.Status != AppointmentConstants.CancelledStatus
                && x.Status != AppointmentConstants.NoShowStatus
                && x.TimeSlotStart < shiftEnd
                && shiftStart < x.TimeSlotEnd);
        }

        public async Task<List<StaffSchedule>> GetDoctorShiftsOnDateAsync(DateOnly date)
        {
            return await context.StaffSchedules
                .AsNoTracking()
                .Include(x => x.StaffProfile)
                .Include(x => x.Room)
                .Where(x => x.ScheduleDate == date
                    && x.StaffProfile.IsActive
                    && context.UserRoles.Any(ur => ur.UserId == x.StaffProfile.UserId
                        && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == RoleConstants.DoctorRole)))
                .OrderBy(x => x.ShiftStart)
                .ThenBy(x => x.StaffProfile.FullName)
                .ToListAsync();
        }

        public async Task<Dictionary<int, int>> CountWaitingByDoctorAsync(DateOnly date, CancellationToken cancellationToken = default)
        {
            return await context.Appointments
                .AsNoTracking()
                .Where(x => x.AppointmentDate == date
                    && x.Status == AppointmentConstants.CheckedInStatus
                    && x.DoctorId != null
                    && x.Examination == null)
                .GroupBy(x => x.DoctorId!.Value)
                .Select(g => new { DoctorId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.DoctorId, x => x.Count, cancellationToken);
        }

        public void Remove(StaffSchedule schedule)
        {
            context.StaffSchedules.Remove(schedule);
        }

        public async Task SaveChangesAsync()
        {
            await context.SaveChangesAsync();
        }

        public void Update(StaffSchedule schedule)
        {
            context.StaffSchedules.Update(schedule);
        }
    }
}
