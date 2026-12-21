using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // GetMyAppointments
    [Trait("Tab", "OZ-APPT-07")]
    public class GetMyAppointmentsTests : AppointmentFollowUpTestBase
    {

        // patient id 999 belongs to the account (a family member it manages): that patient's list
        // OZ-APPT-07 GetMyAppointments UTC031
        // [UTC031] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Patient 999 is a family member managed by this account
        // Input: PatientId=999
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetMyAppointmentsAsync_ShouldUseAccessiblePatientId()
        {
            var dependent = new Patient { Id = 999, FullName = "Nguyen Minh An", ManagedByUserId = "user-patient-15" };
            _appointmentRepoMock.Setup(r => r.GetAccessiblePatientAsync("user-patient-15", 999)).ReturnsAsync(dependent);
            _appointmentRepoMock.Setup(r => r.GetAppointmentsAsync(It.IsAny<AppointmentQueryParameters>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<Appointment>(new List<Appointment>(), 0, 1, 10));

            await _service.GetMyAppointmentsAsync(new AppointmentQueryParameters { PatientId = 999 }, "user-patient-15");

            _appointmentRepoMock.Verify(r => r.GetAppointmentsAsync(It.Is<AppointmentQueryParameters>(q => q.PatientId == 999), It.IsAny<CancellationToken>()), Times.Once);
        }

        // the account has no patient record
        // OZ-APPT-07 GetMyAppointments UTC032
        // [UTC032] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-without-profile"
        //   Account has no patient record
        // Input: PatientId=null
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "No patient profile is linked to this account"
        [Fact]
        public async Task GetMyAppointmentsAsync_ShouldThrow_WhenNoPatientProfile()
        {
            var act = () => _service.GetMyAppointmentsAsync(new AppointmentQueryParameters(), "user-without-profile");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientProfileNotFound);
        }
    }

    // GetAppointmentById
    [Trait("Tab", "OZ-APPT-08")]
    public class GetAppointmentByIdTests : AppointmentFollowUpTestBase
    {
        private void Exists() => _appointmentRepoMock.Setup(r => r.GetByIdWithDetailsAsync(500, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Appointment { Id = 500, PatientId = _patient.Id, Patient = _patient, Status = AppointmentConstants.PendingStatus });

        // staff can open any appointment
        // OZ-APPT-08 GetAppointmentById UTC033
        // [UTC033] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 exists
        // Input: Id=500
        //   OwnerUserId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAppointmentByIdAsync_ShouldReturnAppointment_ForStaff()
        {
            Exists();

            var result = await _service.GetAppointmentByIdAsync(500, null);

            result.Id.Should().Be(500);
            result.PatientName.Should().Be(_patient.FullName);
        }

        // a patient opens their own appointment
        // OZ-APPT-08 GetAppointmentById UTC034
        // [UTC034] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 of patient 15 exists
        // Input: Id=500
        //   OwnerUserId="user-patient-15"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAppointmentByIdAsync_ShouldReturnAppointment_ForOwnerPatient()
        {
            Exists();

            var result = await _service.GetAppointmentByIdAsync(500, _patient.UserId);

            result.Id.Should().Be(500);
        }

        // the appointment does not exist
        // OZ-APPT-08 GetAppointmentById UTC035
        // [UTC035] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 999 does not exist
        // Input: Id=999
        //   OwnerUserId=null
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Appointment not found in system"
        [Fact]
        public async Task GetAppointmentByIdAsync_ShouldThrow_WhenNotFound()
        {
            var act = () => _service.GetAppointmentByIdAsync(999, null);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.AppointmentNotFound);
        }
    }

    // GetWaitingList (more cases next to GetWaitingListTests)
    [Trait("Tab", "OZ-APPT-09")]
    public class GetWaitingListDoctorTests : AppointmentQueueTestBase
    {
        // a doctor gets the list of their own patients
        // OZ-APPT-09 GetWaitingList UTC037
        // [UTC037] Type: Normal
        // Pre-conditions: Can connect with server
        //   Doctor account linked to doctor 10
        // Input: DoctorId=77
        //   DoctorUserId="doc-user-10"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWaitingListAsync_ShouldUseOwnDoctorId_ForDoctor()
        {
            _appointmentRepoMock.Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId)).ReturnsAsync(DoctorId);
            _appointmentRepoMock.Setup(r => r.GetWaitingAppointmentsAsync(It.IsAny<DateOnly>(), DoctorId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Appointment>());

            var result = await _service.GetWaitingListAsync(77, DoctorUserId);

            result.Should().BeEmpty();
            _appointmentRepoMock.Verify(r => r.GetWaitingAppointmentsAsync(It.IsAny<DateOnly>(), DoctorId, It.IsAny<CancellationToken>()), Times.Once);
        }

        // the doctor account has no staff profile
        // OZ-APPT-09 GetWaitingList UTC038
        // [UTC038] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Doctor account has no doctor profile
        // Input: DoctorId=null
        //   DoctorUserId="unknown-doctor"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "No doctor profile is linked to this account"
        [Fact]
        public async Task GetWaitingListAsync_ShouldThrow_WhenDoctorProfileNotFound()
        {
            _appointmentRepoMock.Setup(r => r.GetStaffProfileIdByUserIdAsync("unknown-doctor")).ReturnsAsync((int?)null);

            var act = () => _service.GetWaitingListAsync(null, "unknown-doctor");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.DoctorProfileNotFound);
        }
    }

    // GetNeedsAttention
    [Trait("Tab", "OZ-APPT-10")]
    public class GetNeedsAttentionTests : AppointmentFollowUpTestBase
    {
        private static DateOnly Today => DateOnly.FromDateTime(ClinicClock.Today);

        private Appointment At(long id, int hour, int minute, string status) => new()
        {
            Id = id,
            PatientId = _patient.Id,
            Patient = _patient,
            DoctorId = DoctorId,
            Doctor = new StaffProfile { Id = DoctorId, FullName = "BS. Le Thu Ha" },
            AppointmentType = AppointmentConstants.BookedType,
            AppointmentDate = Today,
            TimeSlotStart = new TimeOnly(hour, minute),
            Status = status
        };

        // no doctor has ended a shift today
        // OZ-APPT-10 GetNeedsAttention UTC039
        // [UTC039] Type: Boundary
        // Pre-conditions: Can connect with server
        //   No doctor ended a shift today
        // Input: N/A
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetNeedsAttentionAsync_ShouldReturnEmpty_WhenNoShiftEnded()
        {
            _appointmentRepoMock.Setup(r => r.GetEndedShiftsAsync(Today)).ReturnsAsync(new List<StaffSchedule>());

            var result = await _service.GetNeedsAttentionAsync();

            result.Should().BeEmpty();
        }

        // the doctor ended at 10:00 -> a patient waiting is WAITING, a booking at 11:00 is UPCOMING, 09:30 is left out
        // OZ-APPT-10 GetNeedsAttention UTC040
        // [UTC040] Type: Normal
        // Pre-conditions: Can connect with server
        //   Doctor ended the shift early at 10:00
        //   3 patients not yet seen
        // Input: N/A
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetNeedsAttentionAsync_ShouldGroupWaitingAndUpcomingPatients()
        {
            _appointmentRepoMock.Setup(r => r.GetEndedShiftsAsync(Today)).ReturnsAsync(new List<StaffSchedule>
            {
                new() { Id = 1, StaffProfileId = DoctorId, ScheduleDate = Today, ShiftStart = new TimeOnly(8, 0), ShiftEnd = new TimeOnly(12, 0), ActualEndTime = new TimeOnly(10, 0) }
            });
            _appointmentRepoMock.Setup(r => r.GetAppointmentsOfDoctorsAsync(Today, It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<IReadOnlyCollection<string>>()))
                .ReturnsAsync(new List<Appointment>
                {
                    At(1, 9, 0, AppointmentConstants.CheckedInStatus),
                    At(2, 11, 0, AppointmentConstants.ConfirmedStatus),
                    At(3, 9, 30, AppointmentConstants.ConfirmedStatus)
                });

            var result = await _service.GetNeedsAttentionAsync();

            result.Select(x => (x.AppointmentId, x.Group)).Should().Equal(
                (1L, AppointmentConstants.AttentionWaiting), (2L, AppointmentConstants.AttentionUpcoming));
            result[0].PatientPhoneNumber.Should().Be(_patient.PhoneNumber);
        }
    }

    // ConfirmAppointment
    [Trait("Tab", "OZ-APPT-11")]
    public class ConfirmAppointmentTests : AppointmentFollowUpTestBase
    {
        private Appointment Exists(string status)
        {
            var appointment = new Appointment
            {
                Id = 500, PatientId = _patient.Id, Patient = _patient, DoctorId = DoctorId, Status = status,
                AppointmentDate = DateOnly.FromDateTime(ClinicClock.Today).AddDays(2), TimeSlotStart = new TimeOnly(9, 0)
            };
            _appointmentRepoMock.Setup(r => r.GetByIdWithDetailsAsync(500, It.IsAny<CancellationToken>())).ReturnsAsync(appointment);
            return appointment;
        }

        // a PENDING booking becomes CONFIRMED and the change is logged
        // OZ-APPT-11 ConfirmAppointment UTC041
        // [UTC041] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is PENDING
        // Input: Id=500
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ConfirmAppointmentAsync_ShouldConfirmPendingAppointment()
        {
            var appointment = Exists(AppointmentConstants.PendingStatus);

            var result = await _service.ConfirmAppointmentAsync(500);

            result.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
            appointment.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentConfirmed, AuditConstants.AppointmentEntity, "500",
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
        }

        // only a PENDING booking can be confirmed
        // OZ-APPT-11 ConfirmAppointment UTC042
        // [UTC042] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CONFIRMED
        // Input: Id=500
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only an appointment that is waiting for confirmation can be confirmed"
        [Fact]
        public async Task ConfirmAppointmentAsync_ShouldThrow_WhenNotPending()
        {
            Exists(AppointmentConstants.ConfirmedStatus);

            var act = () => _service.ConfirmAppointmentAsync(500);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.OnlyPendingCanBeConfirmed);
        }

        // the appointment does not exist
        // OZ-APPT-11 ConfirmAppointment UTC043
        // [UTC043] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 999 does not exist
        // Input: Id=999
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Appointment not found in system"
        [Fact]
        public async Task ConfirmAppointmentAsync_ShouldThrow_WhenNotFound()
        {
            var act = () => _service.ConfirmAppointmentAsync(999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.AppointmentNotFound);
        }
    }
}
