using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using System;
using System.Collections.Generic;

namespace OZE.UnitTest.Services.WorkShifts
{
    // Shared mocks, setup and test data for WorkShift tests. Holds no tests itself.
    public abstract class WorkShiftTestBase
    {
        protected readonly Mock<IWorkShiftRepository> _workShiftRepositoryMock;
        protected readonly Mock<IStaffRepository> _staffRepositoryMock;
        protected readonly Mock<IRoomRepository> _roomRepositoryMock;
        protected readonly Mock<IRoomUnitRepository> _roomUnitRepositoryMock;
        protected readonly Mock<IAuditLogService> _auditLogServiceMock;
        protected readonly WorkShiftService _service;

        protected const string ValidStaffUserId = "staff-user-1";
        protected const int ValidStaffProfileId = 10;
        protected const int ValidRoomId = 5;
        protected const string ValidRoomName = "Phong Kham 101";

        protected WorkShiftTestBase()
        {
            _workShiftRepositoryMock = new Mock<IWorkShiftRepository>();
            _staffRepositoryMock = new Mock<IStaffRepository>();
            _roomRepositoryMock = new Mock<IRoomRepository>();
            _roomUnitRepositoryMock = new Mock<IRoomUnitRepository>();
            _auditLogServiceMock = new Mock<IAuditLogService>();

            _roomUnitRepositoryMock
                .Setup(r => r.CountActiveAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(0);

            _service = new WorkShiftService(
                _workShiftRepositoryMock.Object,
                _staffRepositoryMock.Object,
                _roomRepositoryMock.Object,
                _roomUnitRepositoryMock.Object,
                notifications: null,
                auditLogService: _auditLogServiceMock.Object);
        }

        protected static DateOnly TodayDate => DateOnly.FromDateTime(ClinicClock.Today);
        protected static DateOnly TomorrowDate => TodayDate.AddDays(1);
        protected static DateOnly YesterdayDate => TodayDate.AddDays(-1);

        protected static DateOnly StartOfCurrentWeek
        {
            get
            {
                var today = DateOnly.FromDateTime(ClinicClock.Today);
                var daysSinceWeekStart = ((int)today.DayOfWeek - (int)WorkShiftConstants.WeekStartDay + WorkShiftConstants.DaysInWeek) % WorkShiftConstants.DaysInWeek;
                return today.AddDays(-daysSinceWeekStart);
            }
        }

        // Clinic.SlotDurationMinutes as the repository returns it (null = not set)
        protected void SetupSlotMinutes(string? value) =>
            _workShiftRepositoryMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.SlotDurationMinutes)).ReturnsAsync(value);

        protected StaffProfile CreateSampleStaff(bool isActive = true)
        {
            return new StaffProfile
            {
                Id = ValidStaffProfileId,
                UserId = ValidStaffUserId,
                FullName = "Bs. Nguyen Van A",
                PhoneNumber = "0912345678",
                IsActive = isActive,
                CreatedAt = DateTimeOffset.UtcNow
            };
        }

        protected Room CreateSampleRoom(bool isActive = true)
        {
            return new Room
            {
                Id = ValidRoomId,
                RoomName = ValidRoomName,
                RoomType = "GeneralTreatment",
                Status = isActive ? RoomConstants.ActiveStatus : "Inactive",
                CreatedAt = DateTimeOffset.UtcNow
            };
        }

        protected StaffSchedule CreateSampleSchedule(long id = 1, DateOnly? date = null, Room? room = null, StaffProfile? staff = null)
        {
            var staffProfile = staff ?? CreateSampleStaff();
            var scheduleDate = date ?? TomorrowDate;
            var assignedRoom = room ?? CreateSampleRoom();
            return new StaffSchedule
            {
                Id = id,
                StaffProfileId = staffProfile.Id,
                StaffProfile = staffProfile,
                RoomId = assignedRoom?.Id,
                Room = assignedRoom,
                ScheduleDate = scheduleDate,
                ShiftStart = new TimeOnly(8, 0),
                ShiftEnd = new TimeOnly(12, 0),
                Assignment = "Kham rang tong quat",
                Notes = "Ghi chu ca truc",
                IsPresent = true,
                AbsenceReason = null,
                ActualStartTime = new TimeOnly(7, 55),
                ActualEndTime = new TimeOnly(12, 5),
                CreatedAt = DateTimeOffset.UtcNow
            };
        }

        protected CreateWorkShiftRequest CreateValidRequest()
        {
            return new CreateWorkShiftRequest
            {
                StaffUserId = ValidStaffUserId,
                ScheduleDate = TomorrowDate,
                ShiftStart = new TimeOnly(8, 0),
                ShiftEnd = new TimeOnly(12, 0),
                RoomId = ValidRoomId,
                Assignment = "Kham rang tong quat",
                Note = "Truc ca sang"
            };
        }

        protected void SetupValidStaffAndRoom()
        {
            _staffRepositoryMock
                .Setup(r => r.GetByUserIdAsync(ValidStaffUserId))
                .ReturnsAsync(CreateSampleStaff(isActive: true));

            _roomRepositoryMock
                .Setup(r => r.GetByIdAsync(ValidRoomId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(CreateSampleRoom(isActive: true));

            _workShiftRepositoryMock
                .Setup(r => r.HasOverlapAsync(It.IsAny<int>(), It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), It.IsAny<long?>()))
                .ReturnsAsync(false);

            _workShiftRepositoryMock
                .Setup(r => r.CountRoomOverlapsAsync(It.IsAny<int>(), It.IsAny<DateOnly>(), It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), It.IsAny<long?>()))
                .ReturnsAsync(0);

            _workShiftRepositoryMock
                .Setup(r => r.AddAsync(It.IsAny<StaffSchedule>()))
                .Returns(Task.CompletedTask);

            _workShiftRepositoryMock
                .Setup(r => r.AddRangeAsync(It.IsAny<IEnumerable<StaffSchedule>>()))
                .Returns(Task.CompletedTask);

            _workShiftRepositoryMock
                .Setup(r => r.SaveChangesAsync())
                .Returns(Task.CompletedTask);

            _auditLogServiceMock
                .Setup(a => a.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<string?>()))
                .Returns(Task.CompletedTask);
        }

        protected BulkWorkShiftRequest CreateValidBulkRequest(DateOnly? from = null, DateOnly? to = null)
        {
            var fromDate = from ?? TomorrowDate;
            var toDate = to ?? fromDate.AddDays(6);
            return new BulkWorkShiftRequest
            {
                StaffUserIds = new List<string> { ValidStaffUserId },
                FromDate = fromDate,
                ToDate = toDate,
                DaysOfWeek = new List<int> { (int)fromDate.DayOfWeek },
                Slots = new List<BulkWorkShiftSlot>
                {
                    new() { ShiftStart = new TimeOnly(8, 0), ShiftEnd = new TimeOnly(12, 0) }
                },
                RoomId = ValidRoomId,
                Assignment = "Kham rang tong quat",
                Note = "Bulk note"
            };
        }
    }
}
