using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Helpers;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // StaffProxyBooking — lễ tân đặt lịch hộ (BookByReceptionistAsync)
    [Trait("Tab", "OZ-APPT-20")]
    public class StaffProxyBookingTests : BookingFlowTestBase
    {
        public StaffProxyBookingTests()
        {
            _appointmentRepoMock.Setup(r => r.GetPatientByIdAsync(_patient.Id)).ReturnsAsync(_patient);
        }

        private ReceptionBookingRequest ExistingPatientRequest() => Booking(new ReceptionBookingRequest
        {
            PatientId = _patient.Id,
            ServiceId = new List<int>()
        });

        private static ReceptionBookingRequest NewPatientRequest(string? name = "Nguyen Van A", string? phone = Phone) => new()
        {
            FullName = name,
            PhoneNumber = phone,
            Gender = "Male",
            DateOfBirth = new DateOnly(1990, 1, 1),
            Date = Tomorrow,
            SlotStart = new TimeOnly(8, 0),
            DoctorId = DoctorId,
            ServiceId = new List<int>()
        };

        // book for an existing patient → confirmed at once
        // OZ-APPT-20 StaffProxyBooking UTC087
        [Fact]
        public async Task BookByReceptionistAsync_ShouldConfirm_WhenExistingPatient()
        {
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>()))
                .Callback<Appointment>(a => { a.Id = 500; saved = a; })
                .Returns(Task.CompletedTask);

            var result = await _service.BookByReceptionistAsync(ExistingPatientRequest(), "lt");

            result.Id.Should().Be(500);
            saved!.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
            saved.Patient.Should().BeSameAs(_patient);
            _appointmentRepoMock.Verify(r => r.AddPatientAsync(It.IsAny<Patient>()), Times.Never);
        }

        // create a walk-in patient record then book confirmed
        // OZ-APPT-20 StaffProxyBooking UTC088
        [Fact]
        public async Task BookByReceptionistAsync_ShouldCreatePatientAndConfirm_WhenNewPhone()
        {
            Patient? added = null;
            _appointmentRepoMock.Setup(r => r.AddPatientAsync(It.IsAny<Patient>()))
                .Callback<Patient>(p => { p.Id = 88; added = p; })
                .Returns(Task.CompletedTask);

            var result = await _service.BookByReceptionistAsync(NewPatientRequest(), "lt");

            added.Should().NotBeNull();
            added!.FullName.Should().Be("Nguyen Van A");
            added.PhoneNumber.Should().Be("+84912345678");
            result.Status.Should().Be(AppointmentConstants.ConfirmedStatus);
        }

        // an existing record whose date of birth is under 3 years cannot be booked
        [Fact]
        public async Task BookByReceptionistAsync_ShouldThrow_WhenExistingPatientUnderThree()
        {
            _patient.DateOfBirth = DateOnly.FromDateTime(ClinicClock.Today).AddYears(-2);

            var act = () => _service.BookByReceptionistAsync(ExistingPatientRequest(), "lt");

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.PatientMessage.TooYoungToBook);
        }

        // an existing record without a date of birth must be completed first
        [Fact]
        public async Task BookByReceptionistAsync_ShouldThrow_WhenExistingPatientHasNoDateOfBirth()
        {
            _patient.DateOfBirth = null;

            var act = () => _service.BookByReceptionistAsync(ExistingPatientRequest(), "lt");

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.PatientMessage.DateOfBirthMissing);
        }

        // a new record needs gender and date of birth, as every other form
        [Fact]
        public async Task BookByReceptionistAsync_ShouldThrow_WhenNewPatientMissesGenderOrDateOfBirth()
        {
            var noGender = NewPatientRequest(); noGender.Gender = null;
            var noBirth = NewPatientRequest(); noBirth.DateOfBirth = null;

            (await FluentActions.Invoking(() => _service.BookByReceptionistAsync(noGender, "lt")).Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.AuthMessage.GenderRequired);
            (await FluentActions.Invoking(() => _service.BookByReceptionistAsync(noBirth, "lt")).Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.AuthMessage.DateOfBirthRequired);
        }

        // patient id does not exist
        // OZ-APPT-20 StaffProxyBooking UTC089
        [Fact]
        public async Task BookByReceptionistAsync_ShouldThrow_WhenPatientNotFound()
        {
            _appointmentRepoMock.Setup(r => r.GetPatientByIdAsync(99)).ReturnsAsync((Patient?)null);

            var act = () => _service.BookByReceptionistAsync(
                Booking(new ReceptionBookingRequest { PatientId = 99, ServiceId = new List<int>() }), "lt");

            (await act.Should().ThrowAsync<NotFoundException>())
                .Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientProfileNotFound);
        }

        // new patient without a name
        // OZ-APPT-20 StaffProxyBooking UTC090
        [Fact]
        public async Task BookByReceptionistAsync_ShouldThrow_WhenNewPatientMissingName()
        {
            var act = () => _service.BookByReceptionistAsync(NewPatientRequest(name: null), "lt");

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.AuthMessage.FullNameRequired);
        }
    }
}
