using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using OZE.UnitTest.Services.Appointments;
using Xunit;

namespace OZE.UnitTest.Services.Queue
{
    // CallNext
    [Trait("Tab", "OZ-Q-02")]
    public class CallNextTests : AppointmentQueueTestBase
    {
        // an enqueued patient gets a number and is called next
        // OZ-Q-02 CallNext UTC006
        // [UTC006] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 100 is checked in to room 1
        //   It gets queue number 5
        // Input: QueueType="Examination"
        //   RoomId=1
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task QueueService_ShouldEnqueueAndCallNext()
        {
            // Arrange
            var queueRepoMock = new Mock<IQueueRepository>();
            var roomRepo = new Mock<IRoomRepository>();
            roomRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) => new Room { Id = id, RoomName = "Room", SlotCount = 2, Status = RoomConstants.ActiveStatus });
            roomRepo.Setup(r => r.CountOccupiedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);
            var loggerMock = new Mock<ILogger<QueueService>>();
            var queueService = new QueueService(queueRepoMock.Object, roomRepo.Object, loggerMock.Object);

            // The repository gives the number together with saving
            queueRepoMock
                .Setup(r => r.AddWithNextNumberAsync(It.IsAny<QueueEntry>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((QueueEntry e, DateOnly _, CancellationToken _) =>
                {
                    e.QueueNumber = 5;
                    return e;
                });

            queueRepoMock
                .Setup(r => r.TryMarkCalledAsync(It.IsAny<long>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            queueRepoMock
                .Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.CheckInLateMinutes, It.IsAny<CancellationToken>()))
                .ReturnsAsync("15");

            // Act: Enqueue
            var entry = await queueService.EnqueueAsync(100, "Examination", roomId: 1, assignedStaffId: DoctorId);

            // Assert
            entry.QueueNumber.Should().Be(5);
            entry.Status.Should().Be("WAITING");

            // Arrange: CallNext
            queueRepoMock
                .Setup(r => r.GetActiveEntriesAsync("Examination", 1, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry> { entry });

            // Act: CallNext
            var called = await queueService.CallNextAsync("Examination", roomId: 1);

            // Assert
            called.Should().NotBeNull();
            called!.Status.Should().Be("CALLED");
            called.CalledAt.Should().NotBeNull();
        }

        // a booked patient on time is called before a walk-in who checked in earlier (same order as the waiting list)
        // OZ-Q-02 CallNext UTC007
        // [UTC007] Type: Normal
        // Pre-conditions: Can connect with server
        //   Two patients are waiting:
        //   No. 1 came without booking, checked in at 8:00
        //   No. 2 booked 8:30, checked in at 8:20 (on time)
        // Input: QueueType="Examination"
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CallNextAsync_ShouldCallBookedPatientBeforeEarlierWalkIn()
        {
            var walkIn = Entry(1, queueNumber: 1, WalkInAppointment(101, checkInAt: At(8, 0)));
            var booked = Entry(2, queueNumber: 2, BookedAppointment(102, slot: new TimeOnly(8, 30), checkInAt: At(8, 20)));
            var service = CreateQueueService(walkIn, booked);

            var called = await service.CallNextAsync(QueueConstants.ExaminationType);

            called!.AppointmentId.Should().Be(102);
        }

        // an urgent patient who missed a call is still called before normal patients
        // OZ-Q-02 CallNext UTC008
        // [UTC008] Type: Normal
        // Pre-conditions: Can connect with server
        //   Two patients are waiting:
        //   No. 1 is a normal patient
        //   No. 2 is urgent and missed one call
        // Input: QueueType="Examination"
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CallNextAsync_ShouldKeepUrgentPatientFirst_AfterMissedCall()
        {
            var normal = Entry(1, queueNumber: 1, BookedAppointment(101, slot: new TimeOnly(8, 0), checkInAt: At(7, 55)));
            var urgent = Entry(2, queueNumber: 2, BookedAppointment(102, slot: new TimeOnly(8, 0), checkInAt: At(7, 58), priority: PriorityConstants.Urgent), skipCount: 1);
            var service = CreateQueueService(normal, urgent);

            var called = await service.CallNextAsync(QueueConstants.ExaminationType);

            called!.AppointmentId.Should().Be(102);
        }

        // a patient back from the X-ray keeps the normal order (no jump ahead of patients booked earlier)
        // OZ-Q-02 CallNext UTC009
        // [UTC009] Type: Normal
        // Pre-conditions: Can connect with server
        //   Two patients are waiting:
        //   No. 1 booked 8:00 and came on time
        //   No. 7 has come back from the X-ray room
        // Input: QueueType="Examination"
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CallNextAsync_ShouldKeepNormalOrderForPatientBackFromXRay()
        {
            var booked = Entry(1, queueNumber: 1, BookedAppointment(101, slot: new TimeOnly(8, 0), checkInAt: At(7, 55)));
            var backFromXRay = BookedAppointment(102, slot: new TimeOnly(8, 30), checkInAt: At(8, 25));
            backFromXRay.Examination = new Examination { Id = 900 };
            var service = CreateQueueService(booked, Entry(2, queueNumber: 7, backFromXRay));

            var called = await service.CallNextAsync(QueueConstants.ExaminationType);

            called!.AppointmentId.Should().Be(101);
        }

        // a booked patient who checks in after the allowed delay (15 minutes) goes after booked patients on time
        // OZ-Q-02 CallNext UTC010
        // [UTC010] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Two patients are waiting:
        //   No. 1 booked 8:00, checked in at 8:16 (16 minutes late)
        //   No. 2 booked 8:30, checked in at 8:20 (on time)
        // Input: QueueType="Examination"
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CallNextAsync_ShouldCallOnTimePatientBeforeLatePatient()
        {
            var late = Entry(1, queueNumber: 1, BookedAppointment(101, slot: new TimeOnly(8, 0), checkInAt: At(8, 16)));
            var onTime = Entry(2, queueNumber: 2, BookedAppointment(102, slot: new TimeOnly(8, 30), checkInAt: At(8, 20)));
            var service = CreateQueueService(late, onTime);

            var called = await service.CallNextAsync(QueueConstants.ExaminationType);

            called!.AppointmentId.Should().Be(102);
        }

        // a patient sent to the X-ray is skipped while still in the imaging room, the next patient is called
        // OZ-Q-02 CallNext UTC011
        // [UTC011] Type: Normal
        // Pre-conditions: Can connect with server
        //   Two patients are waiting:
        //   No. 1 went for an X-ray and is still in the X-ray room
        //   No. 2 booked 8:30 and came on time
        // Input: QueueType="Examination"
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CallNextAsync_ShouldSkipPatientStillAtImaging()
        {
            var atXRay = BookedAppointment(101, slot: new TimeOnly(8, 0), checkInAt: At(7, 55));
            atXRay.Examination = new Examination { Id = 900 };
            var booked = Entry(2, queueNumber: 2, BookedAppointment(102, slot: new TimeOnly(8, 30), checkInAt: At(8, 25)));
            var service = CreateQueueService(new[] { Entry(1, queueNumber: 1, atXRay), booked }, atImaging: new long[] { 101 });

            var called = await service.CallNextAsync(QueueConstants.ExaminationType);

            called!.AppointmentId.Should().Be(102);
        }

        // the only waiting patient is still in the imaging room, so nobody is called
        // OZ-Q-02 CallNext UTC012
        // [UTC012] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Only No. 1 is waiting
        //   No. 1 is still in the X-ray room
        // Input: QueueType="Examination"
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CallNextAsync_ShouldReturnNull_WhenOnlyPatientIsAtImaging()
        {
            var atXRay = BookedAppointment(101, slot: new TimeOnly(8, 0), checkInAt: At(7, 55));
            atXRay.Examination = new Examination { Id = 900 };
            var service = CreateQueueService(new[] { Entry(1, queueNumber: 1, atXRay) }, atImaging: new long[] { 101 });

            var called = await service.CallNextAsync(QueueConstants.ExaminationType);

            called.Should().BeNull();
        }

        // once the imaging entry is closed, the patient back from the X-ray is called first again
        // OZ-Q-02 CallNext UTC013
        // [UTC013] Type: Normal
        // Pre-conditions: Can connect with server
        //   Two patients are waiting:
        //   No. 1 has finished the X-ray and is back
        //   No. 2 booked 8:30 and came on time
        // Input: QueueType="Examination"
        //   RoomId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CallNextAsync_ShouldCallPatientBackFromXRay_WhenImagingIsDone()
        {
            var backFromXRay = BookedAppointment(101, slot: new TimeOnly(8, 0), checkInAt: At(7, 55));
            backFromXRay.Examination = new Examination { Id = 900 };
            var booked = Entry(2, queueNumber: 2, BookedAppointment(102, slot: new TimeOnly(8, 30), checkInAt: At(8, 25)));
            var service = CreateQueueService(new[] { Entry(1, queueNumber: 1, backFromXRay), booked }, atImaging: Array.Empty<long>());

            var called = await service.CallNextAsync(QueueConstants.ExaminationType);

            called!.AppointmentId.Should().Be(101);
        }

        // ===== Shared test data =====

        private static readonly DateOnly ClinicToday = DateOnly.FromDateTime(ClinicClock.Today);

        // A check-in time today, in clinic time (UTC+7)
        private static DateTimeOffset At(int hour, int minute) =>
            new(ClinicToday.ToDateTime(new TimeOnly(hour, minute)), TimeSpan.FromHours(7));

        private static Appointment BookedAppointment(long id, TimeOnly slot, DateTimeOffset checkInAt, int priority = 0) => new()
        {
            Id = id,
            AppointmentType = AppointmentConstants.BookedType,
            AppointmentDate = ClinicToday,
            TimeSlotStart = slot,
            CheckInAt = checkInAt,
            Priority = priority,
            Status = AppointmentConstants.CheckedInStatus
        };

        private static Appointment WalkInAppointment(long id, DateTimeOffset checkInAt) => new()
        {
            Id = id,
            AppointmentType = AppointmentConstants.WalkInType,
            AppointmentDate = ClinicToday,
            CheckInAt = checkInAt,
            Status = AppointmentConstants.CheckedInStatus
        };

        private static QueueEntry Entry(long id, int queueNumber, Appointment appointment, int skipCount = 0) => new()
        {
            Id = id,
            AppointmentId = appointment.Id,
            Appointment = appointment,
            QueueType = QueueConstants.ExaminationType,
            QueueNumber = queueNumber,
            Priority = appointment.Priority,
            SkipCount = skipCount,
            Status = QueueConstants.Waiting
        };

        // The repository returns the entries in its own order (missed calls, priority, queue number), like the real one
        private static QueueService CreateQueueService(params QueueEntry[] entries) =>
            CreateQueueService(entries, atImaging: Array.Empty<long>());

        // atImaging: appointments that still have an open entry in today's imaging queue; their examination entry is PAUSED
        private static QueueService CreateQueueService(QueueEntry[] entries, long[] atImaging)
        {
            foreach (var entry in entries.Where(e => atImaging.Contains(e.AppointmentId)))
            {
                entry.Status = QueueConstants.Paused;
            }
            var queueRepoMock = new Mock<IQueueRepository>();
            queueRepoMock
                .Setup(r => r.GetActiveEntriesAsync(QueueConstants.ExaminationType, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(entries.OrderBy(e => e.SkipCount).ThenByDescending(e => e.Priority).ThenBy(e => e.QueueNumber).ToList());
            queueRepoMock
                .Setup(r => r.GetActiveEntriesAsync(QueueConstants.ImagingType, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(atImaging.Select(id => new QueueEntry
                {
                    Id = 1000 + id,
                    AppointmentId = id,
                    QueueType = QueueConstants.ImagingType,
                    Status = QueueConstants.Waiting
                }).ToList());
            queueRepoMock
                .Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.CheckInLateMinutes, It.IsAny<CancellationToken>()))
                .ReturnsAsync("15");
            queueRepoMock
                .Setup(r => r.TryMarkCalledAsync(It.IsAny<long>(), It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            var roomRepo = new Mock<IRoomRepository>();
            roomRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) => new Room { Id = id, RoomName = "Room", SlotCount = 2, Status = RoomConstants.ActiveStatus });
            roomRepo.Setup(r => r.CountOccupiedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);
            return new QueueService(queueRepoMock.Object, roomRepo.Object, Mock.Of<ILogger<QueueService>>());
        }
    }
}
