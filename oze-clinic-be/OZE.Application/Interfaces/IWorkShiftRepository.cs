using OZE.Domain.Entities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace OZE.Application.Interfaces
{
    public interface IWorkShiftRepository
    {
        Task<bool> HasOverlapAsync(int staffProfileId, DateOnly scheduleDate, TimeOnly shiftStart, TimeOnly shiftEnd, long? excludeShiftId = null);
        // How many other shifts use the same room at a time that overlaps
        Task<int> CountRoomOverlapsAsync(int roomId, DateOnly scheduleDate, TimeOnly shiftStart, TimeOnly shiftEnd, long? excludeShiftId = null);
        // How many other receptionist shifts at the desk (no room) overlap that time
        Task<int> CountReceptionOverlapsAsync(DateOnly scheduleDate, TimeOnly shiftStart, TimeOnly shiftEnd, long? excludeShiftId = null);
        // Whether the staff profile's account has the receptionist role
        Task<bool> IsReceptionistAsync(int staffProfileId);
        // A system setting (Clinic.SlotDurationMinutes: shift starts must fall on a slot boundary)
        Task<string?> GetConfigValueAsync(string configKey);
        Task AddAsync(StaffSchedule schedule);
        Task AddRangeAsync(IEnumerable<StaffSchedule> schedules);
        Task SaveChangesAsync();
        Task<List<StaffSchedule>> GetAllAsync(DateOnly fromDate, DateOnly toDate, string? staffUserId, int? roomId);
        Task<StaffSchedule?> GetByIdAsync(long id);
        Task<bool> HasBookedAppointmentsAsync(int staffProfileId, DateOnly scheduleDate, TimeOnly shiftStart, TimeOnly shiftEnd);
        // How many other doctors hold a seat of the room during the shift: their shift has been started, not ended, and its
        // time overlaps this one. A shift whose time is over (the doctor forgot to end it) and the doctor's own other
        // shifts hold no seat
        Task<int> CountRunningShiftsInRoomAsync(StaffSchedule shift, TimeOnly now);
        // Shifts of active doctors on that day, with staff profile and room
        Task<List<StaffSchedule>> GetDoctorShiftsOnDateAsync(DateOnly date);
        // Doctor (StaffProfile id) -> patients checked in on that day and not examined yet
        Task<Dictionary<int, int>> CountWaitingByDoctorAsync(DateOnly date, CancellationToken cancellationToken = default);
        void Update(StaffSchedule schedule);
        void Remove(StaffSchedule schedule);
    }
}
