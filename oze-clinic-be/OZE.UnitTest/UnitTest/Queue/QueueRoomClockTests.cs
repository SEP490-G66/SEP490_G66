using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Queue
{
    // Time in the room: runs from "Có mặt" in every room (exam, imaging, minor surgery), stops while the patient
    // is away (imaging) and when the turn ends
    [Trait("Tab", "OZ-Q-05")]
    public class QueueRoomClockTests
    {
        private const long EntryId = 40;
        private const long AppointmentId = 400;
        private readonly Mock<IQueueRepository> _queueRepo = new();
        private readonly QueueService _service;

        public QueueRoomClockTests()
        {
            _service = new QueueService(_queueRepo.Object, new Mock<IRoomRepository>().Object, new Mock<ILogger<QueueService>>().Object);
            _queueRepo.Setup(r => r.TryMarkAttendedAsync(EntryId, It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        }

        private QueueEntry Entry(string queueType, string status)
        {
            var entry = new QueueEntry
            {
                Id = EntryId,
                AppointmentId = AppointmentId,
                QueueType = queueType,
                Status = status,
                QueueNumber = 1,
                Appointment = new Appointment { Id = AppointmentId, Patient = new Patient { FullName = "Nguyen Van An", PatientCode = "BN400" } }
            };
            _queueRepo.Setup(r => r.GetByIdAsync(EntryId, It.IsAny<CancellationToken>())).ReturnsAsync(entry);
            _queueRepo.Setup(r => r.GetActiveByAppointmentAndTypeAsync(AppointmentId, queueType, It.IsAny<CancellationToken>())).ReturnsAsync(entry);
            return entry;
        }

#if !REPORT_TESTS
        [Theory]
        [InlineData(QueueConstants.ImagingType)]
        [InlineData(QueueConstants.MinorSurgeryType)]
        [InlineData(QueueConstants.ExaminationType)]
        [Trait("UTCID", "UTC01")]
        public async Task Attend_StartsTheClock_InEveryRoom(string queueType)
        {
            Entry(queueType, QueueConstants.Called);

            var response = await _service.AttendAsync(EntryId);

            response.StartedAt.Should().NotBeNull();
            response.RunningSince.Should().Be(response.StartedAt);
            _queueRepo.Verify(r => r.TryMarkAttendedAsync(EntryId, It.Is<DateTimeOffset?>(x => x != null), It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        [Trait("UTCID", "UTC02")]
        public async Task Attend_BackFromImaging_RunsTheClockAgain_KeepsTheFirstStart()
        {
            var firstStart = DateTimeOffset.UtcNow.AddMinutes(-40);
            var entry = Entry(QueueConstants.ExaminationType, QueueConstants.Called);
            entry.StartedAt = firstStart;
            entry.ElapsedSeconds = 600;

            var response = await _service.AttendAsync(EntryId);

            response.StartedAt.Should().Be(firstStart);
            response.RunningSince.Should().NotBeNull();
            response.ElapsedSeconds.Should().Be(600);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        [Trait("UTCID", "UTC03")]
        public async Task Start_AfterAttend_KeepsTheClockRunningFromAttend()
        {
            var attendedAt = DateTimeOffset.UtcNow.AddMinutes(-3);
            var entry = Entry(QueueConstants.ImagingType, QueueConstants.Attended);
            entry.StartedAt = attendedAt;
            entry.RunningSince = attendedAt;

            await _service.UpdateStatusAsync(AppointmentId, QueueConstants.ImagingType, QueueConstants.InProgress);

            entry.StartedAt.Should().Be(attendedAt);
            entry.RunningSince.Should().Be(attendedAt);
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData(QueueConstants.ImagingType)]
        [InlineData(QueueConstants.ExaminationType)]
        [Trait("UTCID", "UTC04")]
        public async Task Complete_AddsTheRunningStretch_AndStopsTheClock(string queueType)
        {
            var entry = Entry(queueType, QueueConstants.InProgress);
            entry.StartedAt = DateTimeOffset.UtcNow.AddMinutes(-30);
            entry.RunningSince = DateTimeOffset.UtcNow.AddMinutes(-10);
            entry.ElapsedSeconds = 300;

            await _service.UpdateStatusAsync(AppointmentId, queueType, QueueConstants.Completed);

            entry.RunningSince.Should().BeNull();
            entry.ElapsedSeconds.Should().BeInRange(300 + 595, 300 + 605);
            entry.CompletedAt.Should().NotBeNull();
        }
#endif

#if !REPORT_TESTS
        [Fact]
        [Trait("UTCID", "UTC05")]
        public async Task Pause_ForImaging_StopsTheExamClock()
        {
            var entry = Entry(QueueConstants.ExaminationType, QueueConstants.InProgress);
            entry.StartedAt = DateTimeOffset.UtcNow.AddMinutes(-5);
            entry.RunningSince = entry.StartedAt;

            await _service.UpdateStatusAsync(AppointmentId, QueueConstants.ExaminationType, QueueConstants.Paused);

            entry.RunningSince.Should().BeNull();
            entry.ElapsedSeconds.Should().BeInRange(295, 305);
        }
#endif
    }
}
