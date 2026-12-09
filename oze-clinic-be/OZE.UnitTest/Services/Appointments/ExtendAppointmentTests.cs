using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // BR-SCH-10 Extend a visit in progress (spec TC10, TC11, TC12, TC22). The visit is booked at 00:00-00:30 so the time
    // held has always passed when the test runs; the shift covers the whole day.
    [Trait("Tab", "OZ-APPT-30")]
    public class ExtendAppointmentTests : AppointmentActionTestBase
    {
        private const string DoctorUser = "doctor-user";

        public ExtendAppointmentTests()
        {
            SetupDoctorShift(Today, TimeOnly.MinValue, TimeOnly.MaxValue);
            _appointmentRepoMock.Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUser)).ReturnsAsync(DoctorId);
            _appointmentRepoMock.Setup(r => r.GetActiveAppointmentsInRangeAsync(Today, Today, It.IsAny<IReadOnlyCollection<int>>()))
                .ReturnsAsync(new List<Appointment>());
            _appointmentRepoMock.Setup(r => r.ExecuteSerializableAsync(It.IsAny<Func<Task<(TimeOnly, TimeOnly, Appointment)>>>()))
                .Returns<Func<Task<(TimeOnly, TimeOnly, Appointment)>>>(action => action());
        }

        private Appointment Visit() => Existing(AppointmentConstants.InServiceStatus, Today, TimeOnly.MinValue);

        // The end the service should hold: from now plus the minutes asked for, rounded up to 30-minute slots from 00:00
        private static TimeOnly ExpectedEnd(int extra)
        {
            var now = TimeOnly.FromDateTime(ClinicClock.Now);
            var finish = now.Hour * 60 + now.Minute + extra;
            var held = (finish + 29) / 30 * 30;
            return new TimeOnly(held / 60 % 24, held % 60);
        }

        // Pins the clinic time to 10:00 today: near midnight now + the added minutes would pass the end of the day
        private static IDisposable FixedMorning() => ClinicClock.Use(Today.ToDateTime(new TimeOnly(10, 0)));

        private static ExtendAppointmentRequest Request(int extra = 10, string reason = "Cao voi phat sinh") => new() { ExtraMinutes = extra, Reason = reason };

        // UTCID01 (N): TC10 - the visit still ends in time: nothing to extend
        [Fact]
        public async Task CheckExtensionAsync_ShouldNotNeedExtension_WhenVisitEndsInTime()
        {
            using var clock = FixedMorning();
            var visit = Visit();
            visit.TimeSlotEnd = TimeOnly.MaxValue;

            var result = await _service.CheckExtensionAsync(Id, 1, DoctorUser);

            result.Needed.Should().BeFalse();
            result.CanExtend.Should().BeFalse();
        }

        // UTCID02 (N): TC11 - the added time is free: the end moves to the next slot boundary and the change is logged
        [Fact]
        public async Task ExtendAppointmentAsync_ShouldHoldLonger_WhenAddedTimeIsFree()
        {
            using var clock = FixedMorning();
            var visit = Visit();

            await _service.ExtendAppointmentAsync(Id, Request(), DoctorUser);

            visit.TimeSlotEnd.Should().Be(ExpectedEnd(10));
            visit.TimeSlotStart.Should().Be(TimeOnly.MinValue);
            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentExtended, AuditConstants.AppointmentEntity, Id.ToString(),
                It.IsAny<object?>(), It.IsAny<object?>(), "Cao voi phat sinh"), Times.Once);
        }

        // UTCID03 (A): TC12 - the doctor's next booking is in the added time: refused, the visit keeps its end
        [Fact]
        public async Task ExtendAppointmentAsync_ShouldThrow_WhenNextBookingIsInTheWay()
        {
            using var clock = FixedMorning();
            var visit = Visit();
            var next = new Appointment
            {
                Id = Id + 1, DoctorId = DoctorId, AppointmentDate = Today, Status = AppointmentConstants.CheckedInStatus,
                TimeSlotStart = new TimeOnly(0, 30), TimeSlotEnd = TimeOnly.MaxValue, Patient = new Patient { FullName = "Tran Van Binh" }
            };
            _appointmentRepoMock.Setup(r => r.GetActiveAppointmentsInRangeAsync(Today, Today, It.IsAny<IReadOnlyCollection<int>>()))
                .ReturnsAsync(new List<Appointment> { next });

            var check = await _service.CheckExtensionAsync(Id, 10, DoctorUser);
            var act = () => _service.ExtendAppointmentAsync(Id, Request(), DoctorUser);

            check.CanExtend.Should().BeFalse();
            check.ConflictPatientName.Should().Be("Tran Van Binh");
            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ExtendNotAvailable);
            visit.TimeSlotEnd.Should().Be(new TimeOnly(0, 30));
        }

        // UTCID04 (A): TC22 - another doctor cannot extend the visit
        [Fact]
        public async Task ExtendAppointmentAsync_ShouldThrow_WhenNotTheVisitDoctor()
        {
            Visit();
            _appointmentRepoMock.Setup(r => r.GetStaffProfileIdByUserIdAsync("other-doctor")).ReturnsAsync(DoctorId + 1);

            var act = () => _service.ExtendAppointmentAsync(Id, Request(), "other-doctor");

            await act.Should().ThrowAsync<ForbiddenException>();
        }

        // UTCID05 (A): only a visit being examined can be extended
        [Fact]
        public async Task ExtendAppointmentAsync_ShouldThrow_WhenNotInService()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today, TimeOnly.MinValue);

            var act = () => _service.ExtendAppointmentAsync(Id, Request(), DoctorUser);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ExtendOnlyInService);
        }

        // UTCID06 (A): a reason is required
        [Fact]
        public async Task ExtendAppointmentAsync_ShouldThrow_WhenReasonIsEmpty()
        {
            Visit();

            var act = () => _service.ExtendAppointmentAsync(Id, Request(reason: "  "), DoctorUser);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ExtendReasonRequired);
        }
    }
}
