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
    // Shared setup for the booking tests: config, a free doctor shift, a new phone number
    public abstract class BookingFlowTestBase : AppointmentFollowUpTestBase
    {
        protected const string Phone = "0912345678";
        protected static DateOnly Today => DateOnly.FromDateTime(ClinicClock.Today);
        protected static DateOnly Tomorrow => Today.AddDays(1);

        protected BookingFlowTestBase()
        {
            _registrationRepoMock.Setup(r => r.FindUserByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync((ApplicationUser?)null);
            _registrationRepoMock.Setup(r => r.FindUnlinkedPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient>());
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient>());
            _appointmentRepoMock.Setup(r => r.AddPatientAsync(It.IsAny<Patient>())).Returns(Task.CompletedTask);
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => a.Id = 500).Returns(Task.CompletedTask);
            _appointmentRepoMock.Setup(r => r.SaveChangesAsync()).Returns(Task.CompletedTask);
            _appointmentRepoMock
                .Setup(r => r.ExecuteSerializableAsync(It.IsAny<Func<Task<(Appointment, Patient)>>>()))
                .Returns<Func<Task<(Appointment, Patient)>>>(action => action());
            SetupDoctorShift(Tomorrow, new TimeOnly(8, 0), new TimeOnly(10, 0));
        }

        protected static T Booking<T>(T request, DateOnly? date = null, TimeOnly? slot = null) where T : BookingRequest
        {
            request.Date = date ?? Tomorrow;
            request.SlotStart = slot ?? new TimeOnly(8, 0);
            request.DoctorId = DoctorId;
            request.Note ??= "Kham dinh ky";
            return request;
        }
    }

    // GetAvailableSlots
    [Trait("Tab", "OZ-APPT-02")]
    public class GetAvailableSlotsTests : BookingFlowTestBase
    {
        private static AvailableSlotRequest Query(DateOnly date) => new() { Date = date, DoctorId = DoctorId };

        // a free 08:00-10:00 shift gives four 30-minute slots
        // OZ-APPT-02 GetAvailableSlots UTC004
        // [UTC004] Type: Normal
        // Pre-conditions: Can connect with server
        //   Doctor 5 has a shift 08:00-10:00, nothing booked
        // Input: Date=03/11/2026
        //   DoctorId=5
        //   ServiceId=empty
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldSplitShiftIntoSlots()
        {
            var result = await _service.GetAvailableSlotsAsync(Query(Tomorrow));

            result.Select(x => x.SlotStart).Should().Equal(new TimeOnly(8, 0), new TimeOnly(8, 30), new TimeOnly(9, 0), new TimeOnly(9, 30));
            result.Should().OnlyContain(x => x.DoctorId == DoctorId);
        }

        // a booked time is left out
        // OZ-APPT-02 GetAvailableSlots UTC005
        // [UTC005] Type: Normal
        // Pre-conditions: Can connect with server
        //   Doctor 5 has a shift 08:00-10:00
        //   08:30 is booked
        // Input: Date=03/11/2026
        //   DoctorId=5
        //   ServiceId=empty
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldSkipBookedSlot()
        {
            _appointmentRepoMock.Setup(r => r.GetActiveAppointmentsInRangeAsync(Tomorrow, Tomorrow, It.IsAny<IReadOnlyCollection<int>>()))
                .ReturnsAsync(new List<Appointment> { new() { DoctorId = DoctorId, TimeSlotStart = new TimeOnly(8, 30), TimeSlotEnd = new TimeOnly(9, 0) } });

            var result = await _service.GetAvailableSlotsAsync(Query(Tomorrow));

            result.Select(x => x.SlotStart).Should().Equal(new TimeOnly(8, 0), new TimeOnly(9, 0), new TimeOnly(9, 30));
        }

        // the last day that can be booked (today + 30 days)
        // OZ-APPT-02 GetAvailableSlots UTC006
        // [UTC006] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Doctor 5 has a shift on the last bookable day (today + 30)
        // Input: Date=02/12/2026
        //   DoctorId=5
        //   ServiceId=empty
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldAllowLastBookableDay()
        {
            var lastDay = Today.AddDays(30);
            SetupDoctorShift(lastDay, new TimeOnly(8, 0), new TimeOnly(9, 0));

            var result = await _service.GetAvailableSlotsAsync(Query(lastDay));

            result.Should().HaveCount(2);
        }

        // a day in the past
        // OZ-APPT-02 GetAvailableSlots UTC007
        // [UTC007] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Date is in the past
        // Input: Date=01/11/2026
        //   DoctorId=5
        //   ServiceId=empty
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Appointment date cannot be in the past"
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldThrow_WhenDateInPast()
        {
            var act = () => _service.GetAvailableSlotsAsync(Query(Today.AddDays(-1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PastDate);
        }

        // BR-SCH-02 / TC02 - an exam visit holds one 30-minute slot, whatever its services' estimate (45 minutes here)
        // OZ-APPT-02 GetAvailableSlots UTC008
        // [UTC008] Type: Normal
        // Pre-conditions: Can connect with server
        //   Doctor 5 has a shift 08:00-10:00
        //   General exam takes 45 minutes
        // Input: Date=03/11/2026
        //   DoctorId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldHoldOneSlot_WhenExamServicesAreLonger()
        {
            _generalExamService.EstimatedMinutes = 45;

            var result = await _service.GetAvailableSlotsAsync(Query(Tomorrow));

            result.Select(x => x.SlotStart).Should().Equal(new TimeOnly(8, 0), new TimeOnly(8, 30), new TimeOnly(9, 0), new TimeOnly(9, 30));
            result.Should().OnlyContain(x => x.SlotEnd == x.SlotStart.AddMinutes(30));
        }
    }

    // BookAsGuest
    [Trait("Tab", "OZ-APPT-03")]
    public class BookAsGuestTests : BookingFlowTestBase
    {
        private static GuestBookingRequest Guest(string phone = Phone, string? email = null, TimeOnly? slot = null) =>
            Booking(new GuestBookingRequest { FullName = " Nguyen Van A ", PhoneNumber = phone, Email = email, Gender = "Male", DateOfBirth = new DateOnly(1990, 1, 1) }, slot: slot);

        // a new phone gets a new patient record and a PENDING booking
        // OZ-APPT-03 BookAsGuest UTC009
        // [UTC009] Type: Normal
        // Pre-conditions: Can connect with server
        //   Doctor 5 has a shift, 08:00 is free
        //   Phone is new
        // Input: FullName=" Nguyen Van A "
        //   PhoneNumber="0912345678"
        //   Email="a@oze.vn"
        //   SlotStart=08:00
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task BookAsGuestAsync_ShouldCreatePatientAndPendingAppointment()
        {
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookAsGuestAsync(Guest(email: "a@oze.vn"));

            result.Id.Should().Be(500);
            saved!.Status.Should().Be(AppointmentConstants.PendingStatus);
            saved.Patient.FullName.Should().Be("Nguyen Van A");
            saved.TimeSlotStart.Should().Be(new TimeOnly(8, 0));
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Once);
        }

        // the phone number is not valid
        // OZ-APPT-03 BookAsGuest UTC010
        // [UTC010] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Doctor 5 has a shift, 08:00 is free
        // Input: FullName=" Nguyen Van A "
        //   PhoneNumber="abc123"
        //   Email=null
        //   SlotStart=08:00
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Phone number is invalid. Please check again."
        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenPhoneInvalid()
        {
            var act = () => _service.BookAsGuestAsync(Guest(phone: "abc123"));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AuthMessage.InvalidPhone);
        }

#if !REPORT_TESTS
        // a guest must give the date of birth (the 3-year minimum is checked on it) and the gender
        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenDateOfBirthOrGenderMissing()
        {
            var noBirth = Guest(); noBirth.DateOfBirth = null;
            var noGender = Guest(); noGender.Gender = null;

            (await FluentActions.Invoking(() => _service.BookAsGuestAsync(noBirth)).Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.AuthMessage.DateOfBirthRequired);
            (await FluentActions.Invoking(() => _service.BookAsGuestAsync(noGender)).Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.AuthMessage.GenderRequired);
        }
#endif

        // the email is not valid
        // OZ-APPT-03 BookAsGuest UTC011
        // [UTC011] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Doctor 5 has a shift, 08:00 is free
        // Input: FullName=" Nguyen Van A "
        //   PhoneNumber="0912345678"
        //   Email="not-an-email"
        //   SlotStart=08:00
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Email is invalid. Please check again."
        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenEmailInvalid()
        {
            var act = () => _service.BookAsGuestAsync(Guest(email: "not-an-email"));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AuthMessage.EmailInvalid);
        }

        // the saved booking ends on the slot boundary, while the service line keeps its own 20 minutes
        // OZ-APPT-03 BookAsGuest UTC012
        // [UTC012] Type: Normal
        // Pre-conditions: Can connect with server
        //   Phone is new
        //   General exam takes 20 minutes
        // Input: FullName=" Nguyen Van A "
        //   PhoneNumber="0912345678"
        //   Date=03/11/2026
        //   SlotStart=08:00
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task BookAsGuestAsync_ShouldSaveRoundedEnd_AndKeepServiceMinutes()
        {
            _generalExamService.EstimatedMinutes = 20;
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookAsGuestAsync(Guest());

            saved!.TimeSlotStart.Should().Be(new TimeOnly(8, 0));
            saved.TimeSlotEnd.Should().Be(new TimeOnly(8, 30));
            saved.ServiceItems.Should().ContainSingle().Which.DurationMinutes.Should().Be(20);
        }
    }

    // BookAsPatient
    [Trait("Tab", "OZ-APPT-04")]
    public class BookAsPatientTests : BookingFlowTestBase
    {
        private const string UserId = "user-patient-15";

        public BookAsPatientTests()
        {
            _appointmentRepoMock.Setup(r => r.GetAccessiblePatientAsync(UserId, null)).ReturnsAsync(_patient);
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, null)).ReturnsAsync(false);
        }

        // the signed-in patient books a free slot; it waits for the receptionist's call
        // OZ-APPT-04 BookAsPatient UTC013
        // [UTC013] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Doctor 5 has a shift, 08:00 is free
        // Input: Date=03/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        //   Note=" Dau rang "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task BookAsPatientAsync_ShouldCreatePendingAppointmentForPatient()
        {
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookAsPatientAsync(Booking(new BookingRequest { Note = " Dau rang " }), UserId);

            result.Id.Should().Be(500);
            saved!.Patient.Should().BeSameAs(_patient);
            saved.Status.Should().Be(AppointmentConstants.PendingStatus);
            saved.Notes.Should().Be("Dau rang");
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Never);
        }

#if !REPORT_TESTS
        // a profile without a date of birth (signed in with Google) must add it before booking
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenProfileHasNoDateOfBirth()
        {
            _patient.DateOfBirth = null;

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest { Note = "Dau rang" }), UserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.PatientMessage.DateOfBirthMissing);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }
#endif

        // the account has no patient record
        // OZ-APPT-04 BookAsPatient UTC014
        // [UTC014] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-without-profile"
        //   Account has no patient record
        // Input: Date=03/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "No patient profile is linked to this account"
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenNoPatientProfile()
        {
            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), "user-without-profile");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientProfileNotFound);
        }

        // the patient already has an appointment that is not finished
        // OZ-APPT-04 BookAsPatient UTC015
        // [UTC015] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Patient has an unfinished appointment
        // Input: Date=03/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "You already have an appointment that is not finished. Please finish or cancel it before booking a new one"
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenPatientHasUnfinishedAppointment()
        {
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, null)).ReturnsAsync(true);

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientHasUnfinishedAppointment);
        }

        // a day in the past
        // OZ-APPT-04 BookAsPatient UTC016
        // [UTC016] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Date is in the past
        // Input: Date=01/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Appointment date cannot be in the past"
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenDateInPast()
        {
            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest(), date: Today.AddDays(-1)), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PastDate);
        }

        // a service that is turned off cannot be booked
        // OZ-APPT-04 BookAsPatient UTC017
        // [UTC017] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Service 9 is inactive
        // Input: Date=03/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        //   ServiceId=9
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This service is not available for booking"
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenServiceInactive()
        {
            _appointmentRepoMock.Setup(r => r.GetServicesByIdsAsync(It.IsAny<IReadOnlyCollection<int>>()))
                .ReturnsAsync(new List<Service> { new() { Id = 9, ServiceName = "Tay trang", IsActive = false } });

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest { ServiceId = new List<int> { 9 } }), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ServiceInactive);
        }

        // signed-in account has no confirmed phone number
        // OZ-APPT-04 BookAsPatient UTC018
        // [UTC018] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Phone is not verified
        // Input: Date=03/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please verify your phone number before booking an appointment"
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenPhoneNotVerified()
        {
            _userManagerMock
                .Setup(m => m.FindByIdAsync(UserId))
                .ReturnsAsync(new ApplicationUser
                {
                    Id = UserId,
                    PhoneNumber = null,
                    PhoneNumberConfirmed = false
                });

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PhoneNotVerified);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // the patient's treatment plan is being carried out (even with no session date set), so no new visit
        // OZ-APPT-04 BookAsPatient UTC019
        // [UTC019] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Patient has an active treatment plan
        // Input: Date=03/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This patient is undergoing a treatment plan. Book the next session of the plan, or cancel the plan before booking a new appointment"
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenTreatmentPlanActive()
        {
            _appointmentRepoMock.Setup(r => r.HasActiveTreatmentPlanAsync(_patient.Id)).ReturnsAsync(true);

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientHasActiveTreatmentPlan);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // a patient who has been seen before is not confirmed at once any more: the receptionist calls every
        // online booking (the service no longer looks at past visits)
        // OZ-APPT-04 BookAsPatient UTC020
        // [UTC020] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Patient has 1 completed visit
        // Input: Date=03/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task BookAsPatientAsync_ShouldStayPending_EvenWhenPatientWasSeenBefore()
        {
            // Pre-condition: the patient has 1 completed visit
            _patient.Appointments.Add(new Appointment
            {
                Id = 400,
                PatientId = _patient.Id,
                AppointmentDate = Today.AddDays(-30),
                Status = AppointmentConstants.CompletedStatus
            });
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            saved!.Status.Should().Be(AppointmentConstants.PendingStatus);
            result.Status.Should().Be(AppointmentConstants.PendingStatus);
        }

        // the patient gets the "request received" email, not the confirmation one
        // OZ-APPT-04 BookAsPatient UTC022
        // [UTC022] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Patient has 1 completed visit and an email
        // Input: Date=03/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task BookAsPatientAsync_ShouldSendRequestEmail()
        {
            // Pre-condition: the patient has 1 completed visit
            _patient.Appointments.Add(new Appointment
            {
                Id = 400,
                PatientId = _patient.Id,
                AppointmentDate = Today.AddDays(-30),
                Status = AppointmentConstants.CompletedStatus
            });
            _patient.Email = "benhnhan@oze.vn";

            await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            _emailSenderMock.Verify(s => s.SendEmailAsync(_patient.Email, PatientEmailTemplates.SubjectAppointmentRequest, It.IsAny<string>()), Times.Once);
            _emailSenderMock.Verify(s => s.SendEmailAsync(It.IsAny<string>(), PatientEmailTemplates.SubjectAppointmentConfirmed, It.IsAny<string>()), Times.Never);
            _smsSenderMock.Verify(s => s.SendSmsAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        // a new patient waits for the receptionist's call: request email, the desk is told, the doctor is not told
        // OZ-APPT-04 BookAsPatient UTC021
        // [UTC021] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "user-patient-15"
        //   Patient has no completed visit
        // Input: Date=03/11/2026
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task BookAsPatientAsync_ShouldStayPending_WhenPatientNeverSeen()
        {
            // Pre-condition: the patient has no completed visit
            _patient.Appointments.Clear();
            _patient.Email = "benhnhan@oze.vn";
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 502; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            saved!.Status.Should().Be(AppointmentConstants.PendingStatus);
            result.Status.Should().Be(AppointmentConstants.PendingStatus);
            _emailSenderMock.Verify(s => s.SendEmailAsync(_patient.Email, PatientEmailTemplates.SubjectAppointmentRequest, It.IsAny<string>()), Times.Once);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.NewOnlineBookingTitle), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _notificationsMock.Verify(n => n.NotifyStaffAsync(It.IsAny<int?>(),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.NewAppointmentForDoctorTitle), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // CreateWalkIn
    [Trait("Tab", "OZ-APPT-05")]
    public class CreateWalkInTests : BookingFlowTestBase
    {
        public CreateWalkInTests()
        {
            SetupDoctorShift(Today, TimeOnly.MinValue, TimeOnly.MaxValue);
        }

        private static WalkInRequest WalkIn(string phone = Phone) => new()
        {
            FullName = "Tran Van B",
            PhoneNumber = phone,
            Gender = PatientConstants.Gender.Male,
            DateOfBirth = new DateOnly(1990, 1, 1),
            DoctorId = DoctorId
        };

        // Pins the clinic time to 10:00 today: after 23:30 the slot after the current one would run past midnight
        private static IDisposable FixedMorning() => ClinicClock.Use(Today.ToDateTime(new TimeOnly(10, 0)));

        // a new person is registered and checked in at once
        // OZ-APPT-05 CreateWalkIn UTC023
        // [UTC023] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-1"
        //   Phone is new
        // Input: FullName="Tran Van B"
        //   PhoneNumber="0912345678"
        //   Gender="Male"
        //   DoctorId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateWalkInAsync_ShouldThrow_WhenNewPatientMissesGenderOrDateOfBirth()
        {
            using var clock = FixedMorning();
            var noGender = WalkIn(); noGender.Gender = null;
            var noBirth = WalkIn(); noBirth.DateOfBirth = null;

            (await FluentActions.Invoking(() => _service.CreateWalkInAsync(noGender, "receptionist-1")).Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.AuthMessage.GenderRequired);
            (await FluentActions.Invoking(() => _service.CreateWalkInAsync(noBirth, "receptionist-1")).Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.AuthMessage.DateOfBirthRequired);
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Never);
        }

#if !REPORT_TESTS
        [Fact]
        public async Task CreateWalkInAsync_ShouldCreatePatientAndCheckIn()
        {
            using var clock = FixedMorning();
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            saved!.AppointmentType.Should().Be(AppointmentConstants.WalkInType);
            saved.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            result.RoomId.Should().Be(RoomId);
            // The walk-in holds the slot running now, so online booking cannot take it
            saved.TimeSlotStart.Should().NotBeNull();
            saved.TimeSlotEnd.Should().Be(saved.TimeSlotStart!.Value.AddMinutes(30));
            result.TimeSlotStart.Should().Be(saved.TimeSlotStart);
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // a guest who booked without an account today comes to the desk: that booking is checked in, no second visit
        // OZ-APPT-05 CreateWalkIn UTC047
        [Fact]
        public async Task CreateWalkInAsync_ShouldThrow_WhenGuestOfThePhoneHasBookingToday()
        {
            var guest = new Patient { Id = 77, FullName = "Khach", PhoneNumber = "0901234567", IsProvisional = true };
            _registrationRepoMock.Setup(r => r.FindProvisionalPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { guest });
            _appointmentRepoMock.Setup(r => r.GetPatientAppointmentsOnDateAsync(guest.Id, Today))
                .ReturnsAsync(new List<Appointment> { new() { Id = 5, PatientId = guest.Id, AppointmentDate = Today, Status = AppointmentConstants.PendingStatus } });

            var act = () => _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.WalkInGuestHasBookingToday);
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        // the guest's booking today was cancelled: the walk-in goes ahead
        // OZ-APPT-05 CreateWalkIn UTC048
        [Fact]
        public async Task CreateWalkInAsync_ShouldSucceed_WhenGuestBookingTodayWasCancelled()
        {
            var guest = new Patient { Id = 77, FullName = "Khach", PhoneNumber = "0901234567", IsProvisional = true };
            _registrationRepoMock.Setup(r => r.FindProvisionalPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { guest });
            _appointmentRepoMock.Setup(r => r.GetPatientAppointmentsOnDateAsync(guest.Id, Today))
                .ReturnsAsync(new List<Appointment> { new() { Id = 5, PatientId = guest.Id, AppointmentDate = Today, Status = AppointmentConstants.CancelledStatus } });

            var result = await _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            result.Should().NotBeNull();
        }
#endif

        // a phone that already has a record uses that record
        // OZ-APPT-05 CreateWalkIn UTC024
        // [UTC024] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-1"
        //   Phone belongs to patient 15
        // Input: FullName="Tran Van B"
        //   PhoneNumber="0912345678"
        //   Gender="Male"
        //   DoctorId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateWalkInAsync_ShouldReuseExistingPatient()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, null)).ReturnsAsync(false);

            var result = await _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            result.PatientId.Should().Be(_patient.Id);
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Never);
        }

        // the existing patient is already in the clinic today (a booking on another day does not block a walk-in)
        // OZ-APPT-05 CreateWalkIn UTC025
        // [UTC025] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-1"
        //   Patient 15 is already checked in today
        // Input: FullName="Tran Van B"
        //   PhoneNumber="0912345678"
        //   Gender="Male"
        //   DoctorId=5
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The patient is already being seen today"
        [Fact]
        public async Task CreateWalkInAsync_ShouldThrow_WhenPatientAlreadyInClinicToday()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            _appointmentRepoMock.Setup(r => r.GetPatientAppointmentsOnDateAsync(_patient.Id, Today))
                .ReturnsAsync(new List<Appointment> { new() { Id = 1, PatientId = _patient.Id, AppointmentDate = Today, Status = AppointmentConstants.CheckedInStatus } });

            var act = () => _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.WalkInPatientInClinic);
        }

        // a pending booking on another day is left as it is when the patient walks in
        // OZ-APPT-05 CreateWalkIn UTC026
        // [UTC026] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-1"
        //   Patient 15 has a pending appointment on another day
        // Input: FullName="Tran Van B"
        //   PhoneNumber="0912345678"
        //   Gender="Male"
        //   DoctorId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateWalkInAsync_ShouldSucceed_WhenPatientHasPendingOnAnotherDay()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            // Pre-condition: patient 15 has pending appointment 77 on another day, kept in the repository
            var otherDayPending = new Appointment
            {
                Id = 77,
                PatientId = _patient.Id,
                AppointmentDate = Tomorrow,
                Status = AppointmentConstants.PendingStatus
            };
            var patientAppointments = new List<Appointment> { otherDayPending };
            _appointmentRepoMock.Setup(r => r.GetPatientAppointmentsOnDateAsync(_patient.Id, It.IsAny<DateOnly>()))
                .ReturnsAsync((int _, DateOnly date) => patientAppointments.Where(a => a.AppointmentDate == date).ToList());
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, It.IsAny<long?>())).ReturnsAsync(true);

            var result = await _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            result.PatientId.Should().Be(_patient.Id);
            result.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            otherDayPending.Status.Should().Be(AppointmentConstants.PendingStatus);
            otherDayPending.CancelledAt.Should().BeNull();
            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentCancelled, AuditConstants.AppointmentEntity,
                It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Never);
        }

        // a pending booking today is cancelled with reason and audit when walk-in is received
        // OZ-APPT-05 CreateWalkIn UTC027
        // [UTC027] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-1"
        //   Patient 15 has a pending appointment today
        // Input: FullName="Tran Van B"
        //   PhoneNumber="0912345678"
        //   Gender="Male"
        //   DoctorId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateWalkInAsync_ShouldCancelPendingToday_WhenPatientWalksIn()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            var pendingToday = new Appointment
            {
                Id = 88,
                PatientId = _patient.Id,
                AppointmentDate = Today,
                Status = AppointmentConstants.PendingStatus
            };
            _appointmentRepoMock.Setup(r => r.GetPatientAppointmentsOnDateAsync(_patient.Id, Today))
                .ReturnsAsync(new List<Appointment> { pendingToday });

            var result = await _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            result.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            pendingToday.Status.Should().Be(AppointmentConstants.CancelledStatus);
            pendingToday.CancellationReason.Should().Be("Bệnh nhân đến trực tiếp, đã tiếp nhận vãng lai");
            pendingToday.CancelledByUserId.Should().Be("receptionist-1");
            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentCancelled, AuditConstants.AppointmentEntity, "88",
                It.IsAny<object?>(), It.IsAny<object?>(), "Bệnh nhân đến trực tiếp, đã tiếp nhận vãng lai"), Times.Once);
        }

        // a confirmed booking today must be checked in instead of a new walk-in
        // OZ-APPT-05 CreateWalkIn UTC028
        // [UTC028] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-1"
        //   Patient 15 has a confirmed appointment today
        // Input: FullName="Tran Van B"
        //   PhoneNumber="0912345678"
        //   Gender="Male"
        //   DoctorId=5
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The patient has a confirmed appointment today. Check in that appointment instead"
        [Fact]
        public async Task CreateWalkInAsync_ShouldThrow_WhenPatientHasConfirmedToday()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            _appointmentRepoMock.Setup(r => r.GetPatientAppointmentsOnDateAsync(_patient.Id, Today))
                .ReturnsAsync(new List<Appointment>
                {
                    new() { Id = 99, PatientId = _patient.Id, AppointmentDate = Today, Status = AppointmentConstants.ConfirmedStatus }
                });

            var act = () => _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.WalkInPatientHasConfirmedToday);
        }
    }

    // GetAppointments
    [Trait("Tab", "OZ-APPT-06")]
    public class GetAppointmentsTests : BookingFlowTestBase
    {
        private Appointment Item(long id) => new()
        {
            Id = id,
            PatientId = _patient.Id,
            Patient = _patient,
            DoctorId = DoctorId,
            AppointmentDate = Tomorrow,
            TimeSlotStart = new TimeOnly(8, 0),
            Status = AppointmentConstants.PendingStatus
        };

        // one page of appointments with the paging numbers
        // OZ-APPT-06 GetAppointments UTC029
        // [UTC029] Type: Normal
        // Pre-conditions: Can connect with server
        //   12 appointments match
        // Input: PageNumber=2
        //   PageSize=2
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAppointmentsAsync_ShouldMapPage()
        {
            var query = new AppointmentQueryParameters { PageNumber = 2, PageSize = 2 };
            _appointmentRepoMock.Setup(r => r.GetAppointmentsAsync(query, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<Appointment>(new List<Appointment> { Item(1), Item(2) }, 12, 2, 2));

            var result = await _service.GetAppointmentsAsync(query);

            result.Items.Select(x => x.Id).Should().Equal(1, 2);
            result.TotalCount.Should().Be(12);
            result.PageNumber.Should().Be(2);
            result.Items[0].PatientName.Should().Be(_patient.FullName);
        }

        // no appointment matches
        // OZ-APPT-06 GetAppointments UTC030
        // [UTC030] Type: Boundary
        // Pre-conditions: Can connect with server
        //   No appointment matches
        // Input: PageNumber=1
        //   PageSize=10
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAppointmentsAsync_ShouldReturnEmptyPage_WhenNothingMatches()
        {
            var query = new AppointmentQueryParameters();
            _appointmentRepoMock.Setup(r => r.GetAppointmentsAsync(query, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new PagedResult<Appointment>(new List<Appointment>(), 0, 1, 10));

            var result = await _service.GetAppointmentsAsync(query);

            result.Items.Should().BeEmpty();
            result.TotalCount.Should().Be(0);
        }
    }

    // Idempotency-Key: the same booking request sent twice is saved once
    [Trait("Tab", "OZ-APPT-04")]
    public class BookingIdempotencyTests : BookingFlowTestBase
    {
        private const string UserId = "user-patient-15";
        private const string Key = "0b6f3c1e-7a42-4d55-9a1d-3f2c8e4b9d10";

        public BookingIdempotencyTests()
        {
            _appointmentRepoMock.Setup(r => r.GetAccessiblePatientAsync(UserId, null)).ReturnsAsync(_patient);
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, null)).ReturnsAsync(false);
        }

        private void SetupEarlierBooking(string? createdBy)
        {
            _appointmentRepoMock.Setup(r => r.FindByIdempotencyKeyAsync(Key)).ReturnsAsync((700L, createdBy));
            _appointmentRepoMock.Setup(r => r.GetByIdWithDetailsAsync(700, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Appointment { Id = 700, PatientId = _patient.Id, Patient = _patient, Status = AppointmentConstants.PendingStatus, CreatedByUserId = createdBy });
        }

#if !REPORT_TESTS
        // a new key is saved with the booking
        // OZ-APPT-04 BookAsPatient UTC039
        [Fact]
        public async Task BookAsPatientAsync_ShouldSaveKey_WhenKeyIsNew()
        {
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId, Key);

            result.Id.Should().Be(500);
            saved!.IdempotencyKey.Should().Be(Key);
        }
#endif

#if !REPORT_TESTS
        // the second click of the same booking answers with the booking already made and saves nothing
        // OZ-APPT-04 BookAsPatient UTC040
        [Fact]
        public async Task BookAsPatientAsync_ShouldReturnEarlierBooking_WhenKeyWasUsed()
        {
            SetupEarlierBooking(UserId);

            var result = await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId, Key);

            result.Id.Should().Be(700);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        // two copies sent together: the unique index stops the second one, which then answers with the first one's booking
        // OZ-APPT-04 BookAsPatient UTC041
        [Fact]
        public async Task BookAsPatientAsync_ShouldReturnEarlierBooking_WhenCopySavedFirst()
        {
            _appointmentRepoMock.SetupSequence(r => r.FindByIdempotencyKeyAsync(Key))
                .ReturnsAsync(((long, string?)?)null)
                .ReturnsAsync((700L, UserId));
            _appointmentRepoMock.Setup(r => r.GetByIdWithDetailsAsync(700, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Appointment { Id = 700, PatientId = _patient.Id, Patient = _patient, Status = AppointmentConstants.PendingStatus });
            _appointmentRepoMock
                .Setup(r => r.ExecuteSerializableAsync(It.IsAny<Func<Task<(Appointment, Patient, AvailableSlotResponse)>>>()))
                .ThrowsAsync(new DuplicateRequestException(ErrorConstants.AppointmentMessage.DuplicateBookingRequest));

            var result = await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId, Key);

            result.Id.Should().Be(700);
        }
#endif

#if !REPORT_TESTS
        // a copy that waited for the first one's transaction finds the slot taken by that very booking: it gets the booking
        // OZ-APPT-04 BookAsPatient UTC045
        [Fact]
        public async Task BookAsPatientAsync_ShouldReturnEarlierBooking_WhenCopyFindsSlotTakenByItsTwin()
        {
            _appointmentRepoMock.SetupSequence(r => r.FindByIdempotencyKeyAsync(Key))
                .ReturnsAsync(((long, string?)?)null)
                .ReturnsAsync((700L, UserId));
            _appointmentRepoMock.Setup(r => r.GetByIdWithDetailsAsync(700, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Appointment { Id = 700, PatientId = _patient.Id, Patient = _patient, Status = AppointmentConstants.PendingStatus });
            _appointmentRepoMock
                .Setup(r => r.ExecuteSerializableAsync(It.IsAny<Func<Task<(Appointment, Patient, AvailableSlotResponse)>>>()))
                .ThrowsAsync(new BadRequestException(ErrorConstants.AppointmentMessage.SlotNotAvailable));

            var result = await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId, Key);

            result.Id.Should().Be(700);
        }
#endif

#if !REPORT_TESTS
        // the slot is taken by someone else's booking (no booking with this key): the refusal stands
        // OZ-APPT-04 BookAsPatient UTC046
        [Fact]
        public async Task BookAsPatientAsync_ShouldKeepRefusal_WhenSlotTakenBySomeoneElse()
        {
            _appointmentRepoMock.Setup(r => r.FindByIdempotencyKeyAsync(Key)).ReturnsAsync(((long, string?)?)null);
            _appointmentRepoMock
                .Setup(r => r.ExecuteSerializableAsync(It.IsAny<Func<Task<(Appointment, Patient, AvailableSlotResponse)>>>()))
                .ThrowsAsync(new BadRequestException(ErrorConstants.AppointmentMessage.SlotNotAvailable));

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId, Key);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.SlotNotAvailable);
        }
#endif

#if !REPORT_TESTS
        // a key another account used is refused
        // OZ-APPT-04 BookAsPatient UTC042
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenKeyBelongsToAnotherAccount()
        {
            SetupEarlierBooking("someone-else");

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId, Key);

            (await act.Should().ThrowAsync<ConflictException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.IdempotencyKeyReused);
        }
#endif

#if !REPORT_TESTS
        // a key that is too short or has other characters is refused before anything is read
        // OZ-APPT-04 BookAsPatient UTC043
        [Theory]
        [InlineData("abc")]
        [InlineData("key with spaces 123")]
        public async Task BookAsPatientAsync_ShouldThrow_WhenKeyInvalid(string key)
        {
            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId, key);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.IdempotencyKeyInvalid);
            _appointmentRepoMock.Verify(r => r.FindByIdempotencyKeyAsync(It.IsAny<string>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        // a guest's second click is answered the same way (no account on either copy)
        // OZ-APPT-04 BookAsGuest UTC044
        [Fact]
        public async Task BookAsGuestAsync_ShouldReturnEarlierBooking_WhenKeyWasUsed()
        {
            SetupEarlierBooking(null);

            var result = await _service.BookAsGuestAsync(Booking(new GuestBookingRequest { FullName = "Nguyen Van A", PhoneNumber = Phone, Gender = "Male", DateOfBirth = new DateOnly(1990, 1, 1) }), Key);

            result.Id.Should().Be(700);
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Never);
        }
#endif
    }
}
