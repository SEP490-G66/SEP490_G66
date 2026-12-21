using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // ReassignDoctor: the reason is required, logged and kept (BE-Q2)
    [Trait("Tab", "OZ-APPT-17")]
    public class ReassignDoctorReasonTests : AppointmentActionTestBase
    {
        private const int NewDoctorId = 9;

        public ReassignDoctorReasonTests()
        {
            var room = new Room { Id = 2, RoomName = "Phong kham 2", RoomType = RoomTypeConstants.GeneralTreatment };
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Today, Today, NewDoctorId)).ReturnsAsync(new List<StaffSchedule>
            {
                new() { Id = 2, StaffProfileId = NewDoctorId, ScheduleDate = Today, ShiftStart = TimeOnly.MinValue, ShiftEnd = TimeOnly.MaxValue,
                    Room = room, RoomId = room.Id, StaffProfile = new StaffProfile { Id = NewDoctorId, FullName = "BS. Tran Van C" } }
            });
        }

        // the reason goes into the audit log
        // OZ-APPT-17 ReassignDoctor UTC075
        // [UTC075] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CHECKED_IN, not examined
        //   Doctor 9 has a shift today
        // Input: Id=500
        //   DoctorId=9
        //   Reason=" Bac si ban dau nghi dot xuat "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ReassignDoctorAsync_ShouldLogReason()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today);

            await _service.ReassignDoctorAsync(Id, new ReassignDoctorRequest { DoctorId = NewDoctorId, Reason = " Bac si ban dau nghi dot xuat " });

            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentDoctorReassigned, AuditConstants.AppointmentEntity, Id.ToString(),
                It.IsAny<object?>(), It.IsAny<object?>(), "Bac si ban dau nghi dot xuat"), Times.Once);
        }
    }

    // SetPriority: the reason is saved while above normal (BE-Q8)
    [Trait("Tab", "OZ-APPT-15")]
    public class PriorityReasonTests : AppointmentActionTestBase
    {
        // raising the priority keeps the reason
        // OZ-APPT-15 SetPriority UTC067
        // [UTC067] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CHECKED_IN, priority Normal
        // Input: Id=500
        //   Priority=1 (High)
        //   Reason="  Nguoi cao tuoi "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task SetPriorityAsync_ShouldSaveReason()
        {
            var appointment = Existing(AppointmentConstants.CheckedInStatus, Today);

            await _service.SetPriorityAsync(Id, new SetPriorityRequest { Priority = PriorityConstants.High, Reason = "  Nguoi cao tuoi " });

            appointment.PriorityReason.Should().Be("Nguoi cao tuoi");
        }
    }

    // GetQueue: the priority reason is for staff only (BE-Q8)
    [Trait("Tab", "OZ-Q-01")]
    public class QueuePriorityReasonTests
    {
        private readonly Mock<IQueueRepository> _queueRepo = new();
        private readonly QueueService _service;

        public QueuePriorityReasonTests()
        {
            var roomRepo = new Mock<IRoomRepository>();
            roomRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) => new Room { Id = id, RoomName = "Room", SlotCount = 2, Status = RoomConstants.ActiveStatus });
            roomRepo.Setup(r => r.CountOccupiedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);
            _service = new QueueService(_queueRepo.Object, roomRepo.Object, new Mock<ILogger<QueueService>>().Object);
            _queueRepo.Setup(r => r.GetActiveEntriesAsync(It.IsAny<string?>(), It.IsAny<int?>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>
                {
                    new()
                    {
                        Id = 1, AppointmentId = 1, QueueType = QueueConstants.ImagingType, QueueNumber = 1, Status = QueueConstants.Waiting, Priority = PriorityConstants.Urgent,
                        Appointment = new Appointment { Id = 1, Priority = PriorityConstants.Urgent, PriorityReason = "Phu nu mang thai", Patient = new Patient { FullName = "Nguyen Thi B" } }
                    }
                });
        }

        // staff see why the patient goes first
        // OZ-Q-01 GetQueue UTC004
        // [UTC004] Type: Normal
        // Pre-conditions: Can connect with server
        //   One patient is waiting for the X-ray room
        //   This patient goes first (urgent) and has a reason
        // Input: QueueType="Imaging"
        //   RoomId=null
        //   IncludePatientDetails=true
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetQueueEntriesAsync_ShouldShowReason_ForStaff()
        {
            var result = await _service.GetQueueEntriesAsync(QueueConstants.ImagingType, null, includePatientDetails: true);

            result[0].PriorityReason.Should().Be("Phu nu mang thai");
        }

        // the public board shows only that someone is prioritized, never why
        // OZ-Q-01 GetQueue UTC005
        // [UTC005] Type: Normal
        // Pre-conditions: Can connect with server
        //   One patient is waiting for the X-ray room
        //   This patient goes first (urgent) and has a reason
        // Input: QueueType="Imaging"
        //   RoomId=null
        //   IncludePatientDetails=false
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetQueueEntriesAsync_ShouldHideReason_ForPublicBoard()
        {
            var result = await _service.GetQueueEntriesAsync(QueueConstants.ImagingType, null, includePatientDetails: false);

            result[0].Priority.Should().Be(PriorityConstants.Urgent);
            result[0].PriorityReason.Should().BeNull();
        }
    }
}
