using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.WorkShifts
{
    // BR-073: a doctor's shift not started 15 minutes after it was due is marked absent and its booked patients are told
    [Trait("Tab", "Staff-Schedule")]
    public class ShiftAbsenceTests
    {
        private readonly Mock<IWorkShiftRepository> _shifts = new();
        private readonly Mock<IAppointmentRepository> _appointments = new();
        private readonly Mock<IAuditLogService> _audit = new();
        private readonly Mock<INotificationService> _notifications = new();

        private static readonly DateOnly Today = DateOnly.FromDateTime(ClinicClock.Now);
        private static TimeOnly NowTime => TimeOnly.FromDateTime(ClinicClock.Now);

        // Shift times around now; null when they would wrap past midnight (the test then has nothing to check)
        private static (TimeOnly Start, TimeOnly End)? Around(int startedMinutesAgo, int endsInMinutes = 120)
        {
            var now = NowTime;
            var start = now.AddMinutes(-startedMinutesAgo);
            var end = now.AddMinutes(endsInMinutes);
            return start <= now && end > now ? (start, end) : null;
        }

        private StaffSchedule Shift(TimeOnly start, TimeOnly end, bool? present = null, TimeOnly? started = null)
        {
            var shift = new StaffSchedule
            {
                Id = 7,
                StaffProfileId = 3,
                ScheduleDate = Today,
                ShiftStart = start,
                ShiftEnd = end,
                IsPresent = present,
                ActualStartTime = started,
                StaffProfile = new StaffProfile { Id = 3, FullName = "Trần Văn Nam" }
            };
            _shifts.Setup(r => r.GetDoctorShiftsOnDateAsync(Today)).ReturnsAsync(new List<StaffSchedule> { shift });
            _shifts.Setup(r => r.GetByIdAsync(7)).ReturnsAsync(shift);
            return shift;
        }

        private static Appointment Booking(long id, int patientId, TimeOnly? at, string status) => new()
        {
            Id = id,
            PatientId = patientId,
            DoctorId = 3,
            AppointmentDate = Today,
            TimeSlotStart = at,
            Status = status
        };

        private ShiftAbsenceService Service() =>
            new(_shifts.Object, _appointments.Object, _audit.Object, _notifications.Object);

        [Fact]
        public async Task NotStarted_After15Minutes_IsMarkedAbsent_AndBookedPatientsAreTold()
        {
            if (Around(20) is not { } times) return;
            var shift = Shift(times.Start, times.End);
            _appointments.Setup(r => r.GetDoctorAppointmentsAsync(3, Today, Today)).ReturnsAsync(new List<Appointment>
            {
                Booking(1, 101, times.Start, AppointmentConstants.ConfirmedStatus),
                Booking(2, 102, times.Start, AppointmentConstants.CheckedInStatus),
                Booking(3, 103, times.Start, AppointmentConstants.CompletedStatus),
                Booking(4, 104, times.End, AppointmentConstants.ConfirmedStatus)
            });

            var marked = await Service().MarkMissedShiftsAsync();

            marked.Should().Be(1);
            shift.IsPresent.Should().BeFalse();
            shift.AbsenceReason.Should().Be(WorkShiftConstants.AutoAbsenceReason);
            _shifts.Verify(r => r.SaveChangesAsync(), Times.Once);
            _notifications.Verify(n => n.NotifyPatientAsync(101, It.Is<NotificationContent>(c =>
                c.Title == NotificationConstants.Text.ShiftAbsentForPatientTitle && c.Message.Contains("BS. Trần Văn Nam")), It.IsAny<CancellationToken>()), Times.Once);
            _notifications.Verify(n => n.NotifyPatientAsync(102, It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Once);
            _notifications.Verify(n => n.NotifyPatientAsync(103, It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
            _notifications.Verify(n => n.NotifyPatientAsync(104, It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task WithinTheGraceTime_IsLeftAlone()
        {
            if (Around(10) is not { } times) return;
            var shift = Shift(times.Start, times.End);

            (await Service().MarkMissedShiftsAsync()).Should().Be(0);

            shift.IsPresent.Should().BeNull();
            _notifications.Verify(n => n.NotifyPatientAsync(It.IsAny<int>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task StartedOrAlreadyMarked_IsLeftAlone_SoPatientsAreToldOnce()
        {
            if (Around(30) is not { } times) return;
            Shift(times.Start, times.End, present: true, started: times.Start);
            (await Service().MarkMissedShiftsAsync()).Should().Be(0);

            Shift(times.Start, times.End, present: false);
            (await Service().MarkMissedShiftsAsync()).Should().Be(0);

            _shifts.Verify(r => r.SaveChangesAsync(), Times.Never);
            _notifications.Verify(n => n.NotifyPatientAsync(It.IsAny<int>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ShiftAlreadyOver_IsLeftToTheEndOfTheDay()
        {
            var now = NowTime;
            var start = now.AddMinutes(-120);
            var end = now.AddMinutes(-5);
            if (start > now || end > now) return;
            var shift = Shift(start, end);

            (await Service().MarkMissedShiftsAsync()).Should().Be(0);

            shift.IsPresent.Should().BeNull();
        }
    }
}
