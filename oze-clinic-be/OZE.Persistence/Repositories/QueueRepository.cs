using OZE.Application.Helpers;
using Microsoft.EntityFrameworkCore;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using OZE.Persistence.DbContexts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OZE.Persistence.Repositories
{
    public class QueueRepository : IQueueRepository
    {
        private readonly AppIdentityDbContext _context;

        public QueueRepository(AppIdentityDbContext context)
        {
            _context = context;
        }

        public async Task<QueueEntry> AddWithNextNumberAsync(QueueEntry entry, DateOnly date, CancellationToken cancellationToken = default)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

            // The lock is held until the commit, so the next caller sees the number taken here
            var resource = $"{QueueConstants.NumberLockPrefix}{entry.QueueType}:{date:yyyyMMdd}";
            await _context.Database.ExecuteSqlInterpolatedAsync($@"
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = {QueueConstants.NumberLockTimeoutMilliseconds};
                IF @result < 0 THROW 50001, 'Could not get the queue number lock.', 1;", cancellationToken);

            var (start, end) = DayWindow(date);
            var maxNumber = await _context.QueueEntries
                .Where(x => x.QueueType == entry.QueueType && x.CreatedAt >= start && x.CreatedAt < end)
                .Select(x => (int?)x.QueueNumber)
                .MaxAsync(cancellationToken);
            entry.QueueNumber = (maxNumber ?? 0) + 1;

            await _context.QueueEntries.AddAsync(entry, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return entry;
        }

        public async Task<QueueEntry?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
        {
            return await _context.QueueEntries
                .Include(x => x.Appointment)
                    .ThenInclude(x => x.Patient)
                .Include(x => x.Appointment)
                    .ThenInclude(x => x.Examination)
                .Include(x => x.Room)
                .Include(x => x.AssignedStaff)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        }

        public async Task<QueueEntry?> GetActiveByAppointmentAndTypeAsync(long appointmentId, string queueType, CancellationToken cancellationToken = default)
        {
            return await _context.QueueEntries
                .Where(x => x.AppointmentId == appointmentId && x.QueueType == queueType)
                .Where(x => QueueConstants.ActiveStatuses.Contains(x.Status))
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task<HashSet<long>> GetAppointmentsWithImagingTakenAsync(IReadOnlyCollection<long> appointmentIds, CancellationToken cancellationToken = default)
        {
            if (appointmentIds.Count == 0)
            {
                return new HashSet<long>();
            }

            var ids = await _context.ImagingRequests
                .AsNoTracking()
                .Where(r => r.RequestStatus == ImagingRequestConstants.Completed && appointmentIds.Contains(r.Examination.AppointmentId))
                .Select(r => r.Examination.AppointmentId)
                .Distinct()
                .ToListAsync(cancellationToken);
            return ids.ToHashSet();
        }


        public async Task<List<QueueEntry>> GetActiveEntriesAsync(string? queueType, int? roomId, int? assignedStaffId, CancellationToken cancellationToken = default)
        {
            var (today, tomorrow) = DayWindow(DateOnly.FromDateTime(ClinicClock.Today));

            var query = _context.QueueEntries
                .AsNoTracking()
                .Include(x => x.Appointment)
                    .ThenInclude(x => x.Patient)
                .Include(x => x.Appointment)
                    .ThenInclude(x => x.Examination)
                .Include(x => x.Room)
                .Include(x => x.AssignedStaff)
                .Where(x => x.CreatedAt >= today && x.CreatedAt < tomorrow)
                .Where(x => QueueConstants.ActiveStatuses.Contains(x.Status));

            if (!string.IsNullOrWhiteSpace(queueType))
            {
                query = query.Where(x => x.QueueType == queueType);
            }

            if (roomId.HasValue)
            {
                // Patients are queued before a room is chosen, so a room also serves the ones nobody has assigned yet
                query = query.Where(x => x.RoomId == roomId.Value || x.RoomId == null);
            }

            if (assignedStaffId.HasValue)
            {
                query = query.Where(x => x.AssignedStaffId == assignedStaffId.Value);
            }

            return await query
                .OrderByDescending(x => x.Priority)
                .ThenBy(x => x.SkipCount)
                .ThenBy(x => x.QueueNumber)
                .ToListAsync(cancellationToken);
        }

        public Task<List<QueueEntry>> GetCompletedTodayAsync(string queueType, int assignedStaffId, CancellationToken cancellationToken = default)
        {
            var (today, tomorrow) = DayWindow(DateOnly.FromDateTime(ClinicClock.Today));
            return _context.QueueEntries
                .AsNoTracking()
                .Include(x => x.Appointment)
                    .ThenInclude(x => x.Patient)
                .Where(x => x.CreatedAt >= today && x.CreatedAt < tomorrow)
                .Where(x => x.QueueType == queueType && x.AssignedStaffId == assignedStaffId && x.Status == QueueConstants.Completed)
                .OrderByDescending(x => x.CompletedAt)
                .ToListAsync(cancellationToken);
        }

        public Task<List<MinorSurgeryProcedure>> GetMinorSurgeryProceduresAsync(IReadOnlyCollection<long> queueEntryIds, CancellationToken cancellationToken = default)
        {
            return _context.MinorSurgeryProcedures
                .AsNoTracking()
                .Where(x => queueEntryIds.Contains(x.QueueEntryId))
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        public Task<List<AppointmentServiceItem>> GetServiceItemsAsync(IReadOnlyCollection<long> appointmentIds, CancellationToken cancellationToken = default)
        {
            return _context.AppointmentServiceItems
                .AsNoTracking()
                .Include(x => x.Service)
                .Include(x => x.Variant)
                .Where(x => appointmentIds.Contains(x.AppointmentId))
                .OrderBy(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .ToListAsync(cancellationToken);
        }

        public async Task<bool> TryMarkCalledAsync(long id, int? roomId, int? staffId, DateTimeOffset calledAt, CancellationToken cancellationToken = default)
        {
            // One statement that only succeeds while the entry can still be called, so two callers cannot both get it
            var rows = await _context.QueueEntries
                .Where(x => x.Id == id && (x.Status == QueueConstants.Waiting || x.Status == QueueConstants.Skipped))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, QueueConstants.Called)
                    .SetProperty(x => x.CalledAt, calledAt)
                    .SetProperty(x => x.RoomId, x => roomId ?? x.RoomId)
                    .SetProperty(x => x.AssignedStaffId, x => staffId ?? x.AssignedStaffId), cancellationToken);
            return rows == 1;
        }

        public async Task<bool> TryUpdatePriorityAsync(long id, int priority, string? reason, CancellationToken cancellationToken = default)
        {
            // Only while the patient is still waiting in line: a patient called a moment ago keeps the turn
            var rows = await _context.QueueEntries
                .Where(x => x.Id == id && (x.Status == QueueConstants.Waiting || x.Status == QueueConstants.Skipped))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Priority, priority)
                    .SetProperty(x => x.PriorityReason, reason), cancellationToken);
            return rows == 1;
        }

        public async Task UpdateAppointmentPriorityAsync(long appointmentId, int priority, string? reason, DateTimeOffset at, CancellationToken cancellationToken = default)
        {
            await _context.Appointments
                .Where(x => x.Id == appointmentId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Priority, priority)
                    .SetProperty(x => x.PriorityReason, reason)
                    .SetProperty(x => x.UpdatedAt, at), cancellationToken);
        }

        public async Task<bool> TryMarkAttendedAsync(long id, DateTimeOffset? clockAt = null, CancellationToken cancellationToken = default)
        {
            var query = _context.QueueEntries.Where(x => x.Id == id && x.Status == QueueConstants.Called);
            var rows = clockAt == null
                ? await query.ExecuteUpdateAsync(setters => setters.SetProperty(x => x.Status, QueueConstants.Attended), cancellationToken)
                : await query.ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, QueueConstants.Attended)
                    // The clock runs from "Có mặt", again when the patient is back from imaging; the first start stays
                    .SetProperty(x => x.RunningSince, x => x.RunningSince ?? clockAt)
                    .SetProperty(x => x.StartedAt, x => x.StartedAt ?? clockAt), cancellationToken);
            return rows == 1;
        }

        public async Task<bool> TryMoveBackAsync(long id, bool noShow, DateTimeOffset at, CancellationToken cancellationToken = default)
        {
            // Only succeeds while the patient is still called, so it cannot undo a patient who has just come in
            var rows = await _context.QueueEntries
                .Where(x => x.Id == id && x.Status == QueueConstants.Called)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, noShow ? QueueConstants.NoShow : QueueConstants.Skipped)
                    .SetProperty(x => x.CalledAt, (DateTimeOffset?)null)
                    .SetProperty(x => x.CompletedAt, x => noShow ? at : x.CompletedAt)
                    .SetProperty(x => x.SkipCount, x => x.SkipCount + 1), cancellationToken);
            return rows == 1;
        }

        public async Task SetCalledAheadOfAsync(IReadOnlyCollection<long> ids, string numbers, CancellationToken cancellationToken = default)
        {
            await _context.QueueEntries
                .Where(x => ids.Contains(x.Id))
                .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CalledAheadOf, numbers), cancellationToken);
        }

        public async Task<bool> TryMarkStartedAsync(long id, DateTimeOffset startedAt, CancellationToken cancellationToken = default)
        {
            var rows = await _context.QueueEntries
                .Where(x => x.Id == id && (x.Status == QueueConstants.Waiting || x.Status == QueueConstants.Skipped
                    || x.Status == QueueConstants.Called || x.Status == QueueConstants.Attended))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, QueueConstants.InProgress)
                    // Keeps a clock already running from "Có mặt"; starts it when the patient was never marked present
                    .SetProperty(x => x.RunningSince, x => x.RunningSince ?? startedAt)
                    .SetProperty(x => x.StartedAt, x => x.StartedAt ?? startedAt), cancellationToken);
            return rows == 1;
        }

        public async Task<bool> TryMarkAppointmentNoShowAsync(long appointmentId, DateTimeOffset at, CancellationToken cancellationToken = default)
        {
            var rows = await _context.Appointments
                .Where(x => x.Id == appointmentId && x.Status == AppointmentConstants.CheckedInStatus && x.Examination == null)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, AppointmentConstants.NoShowStatus)
                    .SetProperty(x => x.UpdatedAt, at), cancellationToken);
            return rows == 1;
        }

        public async Task<bool> IsOffDutyAsync(int staffId, DateOnly date, CancellationToken cancellationToken = default)
        {
            // On duty only between "start shift" and "end shift" of a shift of that day
            return !await _context.StaffSchedules
                .AsNoTracking()
                .AnyAsync(x => x.StaffProfileId == staffId && x.ScheduleDate == date
                    && x.ActualStartTime != null && x.ActualEndTime == null, cancellationToken);
        }

        public async Task<Room?> GetShiftRoomAsync(int staffId, DateOnly date, CancellationToken cancellationToken = default)
        {
            // The shift being worked now comes first, then the earliest shift of the day that has a room
            var shifts = await _context.StaffSchedules
                .AsNoTracking()
                .Include(x => x.Room)
                .Where(x => x.StaffProfileId == staffId && x.ScheduleDate == date && x.RoomId != null)
                .ToListAsync(cancellationToken);
            return shifts
                .OrderByDescending(x => x.ActualStartTime != null && x.ActualEndTime == null)
                .ThenBy(x => x.ShiftStart)
                .Select(x => x.Room)
                .FirstOrDefault(x => x != null);
        }

        public async Task<Room?> GetOnlyRoomOfTypeAsync(string roomType, CancellationToken cancellationToken = default)
        {
            var rooms = await _context.Rooms
                .AsNoTracking()
                .Where(x => x.RoomType == roomType && x.Status == RoomConstants.ActiveStatus)
                .Take(2)
                .ToListAsync(cancellationToken);
            return rooms.Count == 1 ? rooms[0] : null;
        }

        public async Task<int?> GetStaffProfileIdByUserIdAsync(string userId, CancellationToken cancellationToken = default)
        {
            return await _context.StaffProfiles
                .AsNoTracking()
                .Where(x => x.UserId == userId)
                .Select(x => (int?)x.Id)
                .FirstOrDefaultAsync(cancellationToken);
        }

        public async Task UpdateAsync(QueueEntry entry, CancellationToken cancellationToken = default)
        {
            _context.QueueEntries.Update(entry);
            await _context.SaveChangesAsync(cancellationToken);
        }

        public void Detach(QueueEntry entry)
        {
            _context.Entry(entry).State = EntityState.Detached;
        }

        // A day of the clinic runs on the server's local time, like check-in does
        public Task<string?> GetConfigValueAsync(string configKey, CancellationToken cancellationToken = default) =>
            _context.SystemConfigurations.ValueOfAsync(configKey, cancellationToken);

        private static (DateTimeOffset Start, DateTimeOffset End) DayWindow(DateOnly date)
        {
            var start = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue));
            return (start, start.AddDays(1));
        }
    }
}
