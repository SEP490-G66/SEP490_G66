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

    // OZ-APPT-02 GetAvailableSlots
    [Trait("Tab", "OZ-APPT-02")]
    public class GetAvailableSlotsTests : BookingFlowTestBase
    {
        private static AvailableSlotRequest Query(DateOnly date) => new() { Date = date, DoctorId = DoctorId };

        // UTCID01 (N): a free 08:00-10:00 shift gives four 30-minute slots
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldSplitShiftIntoSlots()
        {
            var result = await _service.GetAvailableSlotsAsync(Query(Tomorrow));

            result.Select(x => x.SlotStart).Should().Equal(new TimeOnly(8, 0), new TimeOnly(8, 30), new TimeOnly(9, 0), new TimeOnly(9, 30));
            result.Should().OnlyContain(x => x.DoctorId == DoctorId);
        }

        // UTCID02 (N): a booked time is left out
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldSkipBookedSlot()
        {
            _appointmentRepoMock.Setup(r => r.GetActiveAppointmentsInRangeAsync(Tomorrow, Tomorrow, It.IsAny<IReadOnlyCollection<int>>()))
                .ReturnsAsync(new List<Appointment> { new() { DoctorId = DoctorId, TimeSlotStart = new TimeOnly(8, 30), TimeSlotEnd = new TimeOnly(9, 0) } });

            var result = await _service.GetAvailableSlotsAsync(Query(Tomorrow));

            result.Select(x => x.SlotStart).Should().Equal(new TimeOnly(8, 0), new TimeOnly(9, 0), new TimeOnly(9, 30));
        }

        // UTCID03 (B): the last day that can be booked (today + 30 days)
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldAllowLastBookableDay()
        {
            var lastDay = Today.AddDays(30);
            SetupDoctorShift(lastDay, new TimeOnly(8, 0), new TimeOnly(9, 0));

            var result = await _service.GetAvailableSlotsAsync(Query(lastDay));

            result.Should().HaveCount(2);
        }

        // UTCID04 (A): a day in the past
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldThrow_WhenDateInPast()
        {
            var act = () => _service.GetAvailableSlotsAsync(Query(Today.AddDays(-1)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PastDate);
        }

        // UTCID05 (A): more than 30 days ahead
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldThrow_WhenDateTooFarAhead()
        {
            var act = () => _service.GetAvailableSlotsAsync(Query(Today.AddDays(31)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.TooFarAhead);
        }

        // UTCID06 (N): a 20-minute service still holds a whole 30-minute slot, so every slot ends on the grid
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldHoldWholeSlot_WhenServiceIsShorter()
        {
            _generalExamService.EstimatedMinutes = 20;

            var result = await _service.GetAvailableSlotsAsync(Query(Tomorrow));

            result.Select(x => x.SlotStart).Should().Equal(new TimeOnly(8, 0), new TimeOnly(8, 30), new TimeOnly(9, 0), new TimeOnly(9, 30));
            result.Should().OnlyContain(x => x.SlotEnd == x.SlotStart.AddMinutes(30));
        }

        // UTCID07 (N): BR-SCH-02 / TC02 - an exam visit holds one 30-minute slot, whatever its services' estimate (150 minutes here)
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldHoldOneSlot_WhenExamServicesAreLonger()
        {
            _generalExamService.EstimatedMinutes = 150;

            var result = await _service.GetAvailableSlotsAsync(Query(Tomorrow));

            result.Select(x => x.SlotStart).Should().Equal(new TimeOnly(8, 0), new TimeOnly(8, 30), new TimeOnly(9, 0), new TimeOnly(9, 30));
            result.Should().OnlyContain(x => x.SlotEnd == x.SlotStart.AddMinutes(30));
        }
    }

    // OZ-APPT-03 BookAsGuest
    [Trait("Tab", "OZ-APPT-03")]
    public class BookAsGuestTests : BookingFlowTestBase
    {
        private static GuestBookingRequest Guest(string phone = Phone, string? email = null, TimeOnly? slot = null) =>
            Booking(new GuestBookingRequest { FullName = " Nguyen Van A ", PhoneNumber = phone, Email = email }, slot: slot);

        // UTCID01 (N): a new phone gets a new patient record and a PENDING booking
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

        // UTCID09 (N): the guest's gender, birth date, address and note are kept for the front desk
        [Fact]
        public async Task BookAsGuestAsync_ShouldKeepGuestDetailsAndNote()
        {
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 501; saved = a; }).Returns(Task.CompletedTask);
            var request = Guest();
            request.Gender = "female";
            request.DateOfBirth = new DateOnly(1995, 4, 12);
            request.Address = " 12 Le Loi, Hue ";
            request.Note = "Dau rang ham duoi";

            await _service.BookAsGuestAsync(request);

            saved!.Patient.Gender.Should().Be(PatientConstants.Gender.Female);
            saved.Patient.DateOfBirth.Should().Be(new DateOnly(1995, 4, 12));
            saved.Patient.Address.Should().Be("12 Le Loi, Hue");
            saved.Notes.Should().Be("Dau rang ham duoi");
        }

        // UTCID10 (N): without an account the booking gets a provisional record of its own; a record of the same phone
        // (maybe a relative) is neither reused nor changed
        [Fact]
        public async Task BookAsGuestAsync_ShouldCreateProvisionalRecord_AndLeaveWalkInRecord()
        {
            var walkIn = new Patient { Id = 77, FullName = "Nguyen Thi Me", PhoneNumber = Phone, Address = "Da Nang" };
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { walkIn });
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 501; saved = a; }).Returns(Task.CompletedTask);
            var request = Guest();
            request.Address = "Hue";

            var result = await _service.BookAsGuestAsync(request);

            saved!.Patient.Should().NotBeSameAs(walkIn);
            saved.Patient.IsProvisional.Should().BeTrue();
            saved.Patient.PatientCode.Should().StartWith("TAM-");
            result.PatientProvisional.Should().BeTrue();
            walkIn.Address.Should().Be("Da Nang");
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Once);
        }

        // UTCID12 (A): the same person (same phone, same name, accents and case aside) already has an open booking
        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenReasonMissing()
        {
            var request = Guest();
            request.Note = " ";

            var act = () => _service.BookAsGuestAsync(request);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.VisitReasonRequired);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenSamePersonHasOpenBooking()
        {
            var earlier = new Patient { Id = 78, FullName = "nguyễn  văn a", PhoneNumber = Phone, IsProvisional = true };
            _registrationRepoMock.Setup(r => r.FindProvisionalPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { earlier });
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(78, null)).ReturnsAsync(true);

            var act = () => _service.BookAsGuestAsync(Guest());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientHasUnfinishedAppointment);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID15 (A): the account holder signed out and books as a guest under their own name while their booking is open:
        // refused like a signed-in booking (one open booking per person)
        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenAccountHolderHasOpenBooking()
        {
            var holder = new Patient { Id = 80, FullName = "Nguyen Van A", PhoneNumber = Phone, UserId = "user-1" };
            _registrationRepoMock.Setup(r => r.FindUserByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>()))
                .ReturnsAsync(new ApplicationUser { Id = "user-1", PhoneNumberConfirmed = true });
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { holder });
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(80, null)).ReturnsAsync(true);

            var act = () => _service.BookAsGuestAsync(Guest());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientHasUnfinishedAppointment);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID13 (N): a relative sharing the phone (another name) with an open booking does not block
        [Fact]
        public async Task BookAsGuestAsync_ShouldBook_WhenRelativeOnSamePhoneHasOpenBooking()
        {
            var relative = new Patient { Id = 79, FullName = "Nguyen Thi Me", PhoneNumber = Phone, IsProvisional = true };
            _registrationRepoMock.Setup(r => r.FindProvisionalPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { relative });
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(79, null)).ReturnsAsync(true);

            var result = await _service.BookAsGuestAsync(Guest());

            result.PatientProvisional.Should().BeTrue();
        }

        // UTCID11 (B): a birth date after today is refused
        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenBirthDateInFuture()
        {
            var request = Guest();
            request.DateOfBirth = DateOnly.FromDateTime(ClinicClock.Today).AddDays(1);

            var act = () => _service.BookAsGuestAsync(request);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.PatientMessage.InvalidDateOfBirth);
        }

        // UTCID02 (A): the phone number is not valid
        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenPhoneInvalid()
        {
            var act = () => _service.BookAsGuestAsync(Guest(phone: "abc123"));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AuthMessage.InvalidPhone);
        }

        // UTCID03 (A): the email is not valid
        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenEmailInvalid()
        {
            var act = () => _service.BookAsGuestAsync(Guest(email: "not-an-email"));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AuthMessage.EmailInvalid);
        }

        // UTCID04 (N): a record with the same phone and the same name was seen before: still PENDING (the receptionist calls),
        // on a provisional record; the desk is told without the patient's name, the doctor is not told
        [Fact]
        public async Task BookAsGuestAsync_ShouldStayPending_EvenWhenSamePhoneAndNameWasSeenBefore()
        {
            var seen = new Patient { Id = 81, FullName = "nguyễn văn a", PhoneNumber = Phone };
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { seen });
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 510; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookAsGuestAsync(Guest(email: "a@oze.vn"));

            saved!.Status.Should().Be(AppointmentConstants.PendingStatus);
            result.Status.Should().Be(AppointmentConstants.PendingStatus);
            saved.Patient.IsProvisional.Should().BeTrue();
            saved.PatientId.Should().NotBe(81);
            _emailSenderMock.Verify(s => s.SendEmailAsync("a@oze.vn", PatientEmailTemplates.SubjectAppointmentRequest, It.IsAny<string>()), Times.Once);
            _emailSenderMock.Verify(s => s.SendEmailAsync(It.IsAny<string>(), PatientEmailTemplates.SubjectAppointmentConfirmed, It.IsAny<string>()), Times.Never);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.NewOnlineBookingTitle
                    && !c.Message.Contains("Nguyen Van A") && !c.Message.Contains("LH")
                    && c.ReferenceType == NotificationConstants.Reference.Appointment && c.ReferenceId == "510"),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _notificationsMock.Verify(n => n.NotifyStaffAsync(It.IsAny<int?>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID04b (N): a record with the same phone and name that was never seen: waits for the call
        [Fact]
        public async Task BookAsGuestAsync_ShouldStayPending_WhenSameRecordNeverSeen()
        {
            var neverSeen = new Patient { Id = 82, FullName = "Nguyen Van A", PhoneNumber = Phone };
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { neverSeen });
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 511; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookAsGuestAsync(Guest());

            saved!.Status.Should().Be(AppointmentConstants.PendingStatus);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.NewOnlineBookingTitle), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID04c (N): a relative on the same phone was seen, but not this person: waits for the call
        [Fact]
        public async Task BookAsGuestAsync_ShouldStayPending_WhenOnlyARelativeOnSamePhoneWasSeen()
        {
            var relative = new Patient { Id = 83, FullName = "Nguyen Thi Me", PhoneNumber = Phone };
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { relative });
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 512; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookAsGuestAsync(Guest());

            saved!.Status.Should().Be(AppointmentConstants.PendingStatus);
        }

        // UTCID05 (A): the chosen time is not a free slot of the doctor
        [Fact]
        public async Task BookAsGuestAsync_ShouldThrow_WhenSlotNotAvailable()
        {
            var act = () => _service.BookAsGuestAsync(Guest(slot: new TimeOnly(13, 0)));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.SlotNotAvailable);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID06 (N): a record of this phone in a treatment plan is not touched by a guest booking: the booking gets its
        // own provisional record, and the plan rule is checked when the receptionist links it at check-in
        [Fact]
        public async Task BookAsGuestAsync_ShouldNotUseRecordInTreatmentPlan()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            _appointmentRepoMock.Setup(r => r.HasActiveTreatmentPlanAsync(_patient.Id)).ReturnsAsync(true);

            var result = await _service.BookAsGuestAsync(Guest());

            result.PatientId.Should().NotBe(_patient.Id);
            result.PatientProvisional.Should().BeTrue();
        }

        // UTCID07 (N): the saved booking ends on the slot boundary, while the service line keeps its own 20 minutes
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

    // OZ-APPT-04 BookAsPatient
    [Trait("Tab", "OZ-APPT-04")]
    public class BookAsPatientTests : BookingFlowTestBase
    {
        private const string UserId = "user-patient-15";

        public BookAsPatientTests()
        {
            _appointmentRepoMock.Setup(r => r.GetAccessiblePatientAsync(UserId, null)).ReturnsAsync(_patient);
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, null)).ReturnsAsync(false);
        }

        // UTCID01 (N): the signed-in patient books a free slot; it waits for the receptionist's call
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

        // UTCID09 (N): the account holder books for one of their family members: the visit is that member's, booked by the
        // holder, and it is PENDING like any online booking (whatever visits the member had before)
        [Fact]
        public async Task BookAsPatientAsync_ShouldBookForDependent_WhenTheAccountManagesIt()
        {
            var dependent = new Patient { Id = 77, FullName = "Nguyen Minh An", ManagedByUserId = UserId };
            _appointmentRepoMock.Setup(r => r.GetAccessiblePatientAsync(UserId, 77)).ReturnsAsync(dependent);
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 501; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookAsPatientAsync(Booking(new BookingRequest { PatientId = 77 }), UserId);

            result.Id.Should().Be(501);
            saved!.Patient.Should().BeSameAs(dependent);
            saved.CreatedByUserId.Should().Be(UserId);
            saved.Status.Should().Be(AppointmentConstants.PendingStatus);
            _notificationsMock.Verify(n => n.NotifyStaffAsync(It.IsAny<int?>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID10 (A): a patient id that is neither the account's nor one of its family members
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenPatientIdIsNotTheAccountsFamily()
        {
            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest { PatientId = 999 }), UserId);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientProfileNotFound);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID02 (A): the account has no patient record
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenNoPatientProfile()
        {
            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), "user-without-profile");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientProfileNotFound);
        }

        // The reason for the visit is required on an online booking
        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task BookAsPatientAsync_ShouldThrow_WhenReasonMissing(string note)
        {
            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest { Note = note }), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.VisitReasonRequired);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID03 (A): the patient already has an appointment that is not finished
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenPatientHasUnfinishedAppointment()
        {
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, null)).ReturnsAsync(true);

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientHasUnfinishedAppointment);
        }

        // UTCID04 (A): a day in the past
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenDateInPast()
        {
            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest(), date: Today.AddDays(-1)), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PastDate);
        }

        // UTCID05 (A): a service that is turned off cannot be booked
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenServiceInactive()
        {
            _appointmentRepoMock.Setup(r => r.GetServicesByIdsAsync(It.IsAny<IReadOnlyCollection<int>>()))
                .ReturnsAsync(new List<Service> { new() { Id = 9, ServiceName = "Tay trang", IsActive = false } });

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest { ServiceId = new List<int> { 9 } }), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ServiceInactive);
        }

        // UTCID06 (A): signed-in account has no confirmed phone number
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

        // UTCID07 (A): the patient's treatment plan is being carried out (even with no session date set), so no new visit
        [Fact]
        public async Task BookAsPatientAsync_ShouldThrow_WhenTreatmentPlanActive()
        {
            _appointmentRepoMock.Setup(r => r.HasActiveTreatmentPlanAsync(_patient.Id)).ReturnsAsync(true);

            var act = () => _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientHasActiveTreatmentPlan);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID08 (N): a patient who has been seen before is not confirmed at once any more: the receptionist calls every
        // online booking (the service no longer looks at past visits)
        [Fact]
        public async Task BookAsPatientAsync_ShouldStayPending_EvenWhenPatientWasSeenBefore()
        {
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            saved!.Status.Should().Be(AppointmentConstants.PendingStatus);
            result.Status.Should().Be(AppointmentConstants.PendingStatus);
        }

        // UTCID09 (N): the patient gets the "request received" email, not the confirmation one
        [Fact]
        public async Task BookAsPatientAsync_ShouldSendRequestEmail()
        {
            _patient.Email = "benhnhan@oze.vn";

            await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            _emailSenderMock.Verify(s => s.SendEmailAsync(_patient.Email, PatientEmailTemplates.SubjectAppointmentRequest, It.IsAny<string>()), Times.Once);
            _emailSenderMock.Verify(s => s.SendEmailAsync(It.IsAny<string>(), PatientEmailTemplates.SubjectAppointmentConfirmed, It.IsAny<string>()), Times.Never);
            _smsSenderMock.Verify(s => s.SendSmsAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
        }

        // UTCID10 (N): the desk is asked to call, with a text that names nobody; the doctor is not told about the booking
        [Fact]
        public async Task BookAsPatientAsync_ShouldAskReceptionToCall_AndNotTellTheDoctor()
        {
            await _service.BookAsPatientAsync(Booking(new BookingRequest()), UserId);

            _notificationsMock.Verify(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.NewOnlineBookingTitle
                    && !c.Message.Contains(_patient.FullName) && !c.Message.Contains(_patient.PatientCode) && !c.Message.Contains("Le Thu Ha")),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _notificationsMock.Verify(n => n.NotifyStaffAsync(It.IsAny<int?>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
            _notificationsMock.Verify(n => n.NotifyPatientAsync(It.IsAny<int>(),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.AppointmentConfirmedTitle), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID11 (N): a new patient waits for the receptionist's call: request email, the desk is told, the doctor is not told
        [Fact]
        public async Task BookAsPatientAsync_ShouldStayPending_WhenPatientNeverSeen()
        {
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

        // UTCID12 (N): a booking for a family member waits for the call too
        [Fact]
        public async Task BookAsPatientAsync_ShouldStayPending_WhenFamilyMemberNeverSeen()
        {
            var dependent = new Patient { Id = 78, FullName = "Nguyen Minh Khoa", ManagedByUserId = UserId };
            _appointmentRepoMock.Setup(r => r.GetAccessiblePatientAsync(UserId, 78)).ReturnsAsync(dependent);
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 503; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookAsPatientAsync(Booking(new BookingRequest { PatientId = 78 }), UserId);

            saved!.Status.Should().Be(AppointmentConstants.PendingStatus);
        }
    }

    // OZ-APPT-05 CreateWalkIn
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
            DoctorId = DoctorId
        };

        // Pins the clinic time to 10:00 today: after 23:30 the slot after the current one would run past midnight
        private static IDisposable FixedMorning() => ClinicClock.Use(Today.ToDateTime(new TimeOnly(10, 0)));

        // UTCID01 (N): a new person is registered and checked in at once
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

        // UTCID01b (N): the slot running now is booked, so the walk-in takes the next free one
        [Fact]
        public async Task CreateWalkInAsync_ShouldHoldNextFreeSlot_WhenCurrentIsBooked()
        {
            using var clock = FixedMorning();
            var now = TimeOnly.FromDateTime(ClinicClock.Now);
            var current = new TimeOnly(now.Hour, now.Minute < 30 ? 0 : 30);
            SetupDoctorShift(Today, current, current.AddMinutes(60) < current ? TimeOnly.MaxValue : current.AddMinutes(60));
            _appointmentRepoMock.Setup(r => r.GetActiveAppointmentsInRangeAsync(Today, Today, It.IsAny<IReadOnlyCollection<int>>()))
                .ReturnsAsync(new List<Appointment> { new() { DoctorId = DoctorId, TimeSlotStart = current, TimeSlotEnd = current.AddMinutes(30) } });
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            await _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            saved!.TimeSlotStart.Should().Be(current.AddMinutes(30));
        }

        // UTCID01c (B): every slot of the shift is booked; the walk-in is still received, without a time
        [Fact]
        public async Task CreateWalkInAsync_ShouldReceiveWithoutTime_WhenShiftFull()
        {
            _appointmentRepoMock.Setup(r => r.GetActiveAppointmentsInRangeAsync(Today, Today, It.IsAny<IReadOnlyCollection<int>>()))
                .ReturnsAsync(new List<Appointment> { new() { DoctorId = DoctorId, TimeSlotStart = TimeOnly.MinValue, TimeSlotEnd = TimeOnly.MaxValue } });
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            saved!.TimeSlotStart.Should().BeNull();
            result.TimeSlotStart.Should().BeNull();
            saved.Status.Should().Be(AppointmentConstants.CheckedInStatus);
        }

        // UTCID02 (N): a phone that already has a record uses that record
        [Fact]
        public async Task CreateWalkInAsync_ShouldReuseExistingPatient()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, null)).ReturnsAsync(false);

            var result = await _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            result.PatientId.Should().Be(_patient.Id);
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Never);
        }

        // UTCID03 (A): the existing patient is already in the clinic today (a booking on another day does not block a walk-in)
        [Fact]
        public async Task CreateWalkInAsync_ShouldThrow_WhenPatientAlreadyInClinicToday()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            _appointmentRepoMock.Setup(r => r.GetPatientAppointmentsOnDateAsync(_patient.Id, Today))
                .ReturnsAsync(new List<Appointment> { new() { Id = 1, PatientId = _patient.Id, AppointmentDate = Today, Status = AppointmentConstants.CheckedInStatus } });

            var act = () => _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.WalkInPatientInClinic);
        }

        // UTCID07 (N): a pending booking on another day is left as it is when the patient walks in
        [Fact]
        public async Task CreateWalkInAsync_ShouldSucceed_WhenPatientHasPendingOnAnotherDay()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            _appointmentRepoMock.Setup(r => r.GetPatientAppointmentsOnDateAsync(_patient.Id, Today))
                .ReturnsAsync(new List<Appointment>());
            var otherDayPending = new Appointment
            {
                Id = 77,
                PatientId = _patient.Id,
                AppointmentDate = Tomorrow,
                Status = AppointmentConstants.PendingStatus
            };

            var result = await _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            result.PatientId.Should().Be(_patient.Id);
            result.Status.Should().Be(AppointmentConstants.CheckedInStatus);
            otherDayPending.Status.Should().Be(AppointmentConstants.PendingStatus);
            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentCancelled, AuditConstants.AppointmentEntity,
                It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Never);
        }

        // UTCID08 (N): a pending booking today is cancelled with reason and audit when walk-in is received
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

        // UTCID09 (A): a confirmed booking today must be checked in instead of a new walk-in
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

        // UTCID06 (A): the existing patient is in the middle of a treatment plan, so no new walk-in visit
        [Fact]
        public async Task CreateWalkInAsync_ShouldThrow_WhenTreatmentPlanActive()
        {
            _registrationRepoMock.Setup(r => r.FindPatientsByPhoneAsync(It.IsAny<IReadOnlyCollection<string>>())).ReturnsAsync(new List<Patient> { _patient });
            _appointmentRepoMock.Setup(r => r.HasActiveTreatmentPlanAsync(_patient.Id)).ReturnsAsync(true);

            var act = () => _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientHasActiveTreatmentPlan);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID04 (A): the phone number is not valid
        [Fact]
        public async Task CreateWalkInAsync_ShouldThrow_WhenPhoneInvalid()
        {
            var act = () => _service.CreateWalkInAsync(WalkIn("123"), "receptionist-1");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AuthMessage.InvalidPhone);
        }

        // UTCID05 (A): the doctor has no shift today
        [Fact]
        public async Task CreateWalkInAsync_ShouldThrow_WhenDoctorHasNoShiftToday()
        {
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Today, Today, DoctorId)).ReturnsAsync(new List<StaffSchedule>());

            var act = () => _service.CreateWalkInAsync(WalkIn(), "receptionist-1");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.DoctorNoSuitableShiftToday);
        }
    }

    // OZ-APPT-06 GetAppointments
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

        // UTCID01 (N): one page of appointments with the paging numbers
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

        // UTCID02 (B): no appointment matches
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

    // OZ-APPT-22 BookByReceptionist: a patient in the middle of a treatment plan gets only its sessions
    [Trait("Tab", "OZ-APPT-22")]
    public class ReceptionBookingTreatmentPlanTests : BookingFlowTestBase
    {
        private const long StageId = 7;

        public ReceptionBookingTreatmentPlanTests()
        {
            _appointmentRepoMock.Setup(r => r.GetPatientByIdAsync(_patient.Id)).ReturnsAsync(_patient);
            _appointmentRepoMock.Setup(r => r.HasActiveTreatmentPlanAsync(_patient.Id)).ReturnsAsync(true);
        }

        private ReceptionBookingRequest Request(long? stageId = null) =>
            Booking(new ReceptionBookingRequest { PatientId = _patient.Id, TreatmentPlanStageId = stageId });

        // UTCID01 (A): a new visit for a patient whose plan is running is refused
        [Fact]
        public async Task BookByReceptionistAsync_ShouldThrow_WhenTreatmentPlanActive()
        {
            var act = () => _service.BookByReceptionistAsync(Request(), "receptionist-1");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientHasActiveTreatmentPlan);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID02 (N): the next session of that plan can be booked
        [Fact]
        public async Task BookByReceptionistAsync_ShouldBookPlanSession_WhenTreatmentPlanActive()
        {
            // The session is booked with the plan's doctor (SessionDoctorOrRequested), the same one the request asks for
            var plan = new TreatmentPlan { Id = 3, PatientId = _patient.Id, Status = TreatmentPlanConstants.InProgress, CreatedByDoctorId = DoctorId };
            var stage = new TreatmentPlanStage { Id = StageId, StageNumber = 2, StageName = "Buoi 2", StageStatus = TreatmentPlanConstants.StageStatus.Scheduled, TreatmentPlan = plan };
            plan.Stages = new List<TreatmentPlanStage> { stage };
            _appointmentRepoMock.Setup(r => r.GetTreatmentStageAsync(StageId)).ReturnsAsync(stage);
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookByReceptionistAsync(Request(StageId), "receptionist-1");

            saved.Should().NotBeNull();
            saved!.TreatmentPlanStageId.Should().Be(StageId);
        }

        // UTCID03 (N): once the plan is cancelled (no plan running) the patient can book a new visit
        [Fact]
        public async Task BookByReceptionistAsync_ShouldBook_WhenNoTreatmentPlanActive()
        {
            _appointmentRepoMock.Setup(r => r.HasActiveTreatmentPlanAsync(_patient.Id)).ReturnsAsync(false);

            await _service.BookByReceptionistAsync(Request(), "receptionist-1");

            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Once);
        }
    }
}
