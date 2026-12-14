using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Helpers;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Examinations
{
    // Examination time: counted from "Có mặt", paused while the patient is at imaging, resumed by "Tiếp tục khám"
    [Trait("Tab", "OZ-Q-03")]
    public class QueueExamClockTests : QueueEntryTestBase
    {
        private static readonly DateTime Day = new(2026, 12, 14);

        private static IDisposable At(int hour, int minute) => ClinicClock.Use(Day.AddHours(hour).AddMinutes(minute));

        private QueueEntry ActiveEntry(string status)
        {
            var entry = Entry(status);
            _queueRepo.Setup(r => r.GetActiveByAppointmentAndTypeAsync(entry.AppointmentId, QueueConstants.ExaminationType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(entry);
            return entry;
        }

        // UTCID01 (N): "Có mặt" starts the examination clock the first time
        [Fact]
        public async Task AttendAsync_ShouldStartClock_WhenFirstPresent()
        {
            Entry(QueueConstants.Called);
            _queueRepo.Setup(r => r.TryMarkAttendedAsync(EntryId, It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            using (At(9, 0))
            {
                var result = await _service.AttendAsync(EntryId, DoctorUserId);

                result.StartedAt.Should().Be(ClinicClock.UtcNow);
                result.RunningSince.Should().Be(ClinicClock.UtcNow);
                _queueRepo.Verify(r => r.TryMarkAttendedAsync(EntryId, ClinicClock.UtcNow, It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        // UTCID02 (N): back from imaging, "Có mặt" keeps the first start and does not run the clock yet
        [Fact]
        public async Task AttendAsync_ShouldNotRestartClock_WhenBackFromImaging()
        {
            var entry = Entry(QueueConstants.Called);
            var firstStart = new DateTimeOffset(2026, 12, 14, 2, 0, 0, TimeSpan.Zero);
            entry.StartedAt = firstStart;
            entry.ElapsedSeconds = 600;
            _queueRepo.Setup(r => r.TryMarkAttendedAsync(EntryId, It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            using (At(10, 0))
            {
                var result = await _service.AttendAsync(EntryId, DoctorUserId);

                result.StartedAt.Should().Be(firstStart);
                result.RunningSince.Should().BeNull();
                result.ElapsedSeconds.Should().Be(600);
            }
        }

        // UTCID03 (N): the time at imaging is left out; "Tiếp tục khám" continues from the pause
        [Fact]
        public async Task UpdateStatusAsync_ShouldCountOnlyTimeInRoom_WhenPatientGoesToImaging()
        {
            var entry = ActiveEntry(QueueConstants.Attended);
            DateTimeOffset start;
            using (At(9, 0))
            {
                start = ClinicClock.UtcNow;
                entry.StartedAt = start;
                entry.RunningSince = start;
            }

            using (At(9, 10))
            {
                await _service.UpdateStatusAsync(entry.AppointmentId, QueueConstants.ExaminationType, QueueConstants.Paused);
            }
            entry.ElapsedSeconds.Should().Be(600);
            entry.RunningSince.Should().BeNull();

            using (At(9, 30))
            {
                await _service.UpdateStatusAsync(entry.AppointmentId, QueueConstants.ExaminationType, QueueConstants.Waiting);
            }
            entry.ElapsedSeconds.Should().Be(600);

            using (At(9, 40))
            {
                await _service.UpdateStatusAsync(entry.AppointmentId, QueueConstants.ExaminationType, QueueConstants.InProgress);
                entry.RunningSince.Should().Be(ClinicClock.UtcNow);
            }
            entry.StartedAt.Should().Be(start);

            using (At(9, 45))
            {
                await _service.UpdateStatusAsync(entry.AppointmentId, QueueConstants.ExaminationType, QueueConstants.Completed);
                entry.CompletedAt.Should().Be(ClinicClock.UtcNow);
            }
            entry.ElapsedSeconds.Should().Be(900);
            entry.RunningSince.Should().BeNull();
        }

        // UTCID04 (N): "Bắt đầu khám" while the clock already runs changes nothing
        [Fact]
        public async Task UpdateStatusAsync_ShouldKeepClock_WhenStartedAfterPresent()
        {
            var entry = ActiveEntry(QueueConstants.Attended);
            DateTimeOffset start;
            using (At(9, 0))
            {
                start = ClinicClock.UtcNow;
                entry.StartedAt = start;
                entry.RunningSince = start;
            }

            using (At(9, 2))
            {
                await _service.UpdateStatusAsync(entry.AppointmentId, QueueConstants.ExaminationType, QueueConstants.InProgress);
            }

            entry.StartedAt.Should().Be(start);
            entry.RunningSince.Should().Be(start);
            entry.ElapsedSeconds.Should().Be(0);
        }

        // UTCID05 (N): another queue (minor surgery) does not use the examination clock on "Có mặt"
        [Fact]
        public async Task AttendAsync_ShouldNotStartClock_WhenNotExaminationQueue()
        {
            var entry = Entry(QueueConstants.Called);
            entry.QueueType = QueueConstants.MinorSurgeryType;
            _queueRepo.Setup(r => r.TryMarkAttendedAsync(EntryId, It.IsAny<DateTimeOffset?>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var result = await _service.AttendAsync(EntryId, DoctorUserId);

            result.StartedAt.Should().BeNull();
            _queueRepo.Verify(r => r.TryMarkAttendedAsync(EntryId, null, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
