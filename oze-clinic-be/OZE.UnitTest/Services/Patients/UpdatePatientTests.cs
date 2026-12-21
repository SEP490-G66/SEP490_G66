using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Patients
{
    [Trait("Tab", "OZ-PAT-07")]
    public class UpdatePatientTests : PatientServiceTestBase
    {
        private const int WalkInId = 1;
        private const string CurrentPhone = "+84912345678";

        // a valid request updates the name, gender and blood type
        // OZ-PAT-07 UpdatePatient UTC018
        [Fact]
        public async Task UpdatePatientAsync_ShouldUpdatePatient_WhenValid()
        {
            // Arrange
            var patient = ArrangeWalkInPatient();

            // Act
            var result = await _patientService.UpdatePatientAsync(WalkInId, Request(fullName: "  Updated Name  ", gender: "Male", bloodType: "A+"));

            // Assert
            result.Success.Should().BeTrue();
            result.Data!.FullName.Should().Be("Updated Name");
            result.Data.Gender.Should().Be("Male");
            result.Data.BloodType.Should().Be("A+");
            patient.UpdatedAt.Should().NotBeNull();
            _patientRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // an unknown patient id returns PatientNotFound
        // OZ-PAT-07 UpdatePatient UTC019
        [Fact]
        public async Task UpdatePatientAsync_ShouldReturnFailure_WhenNotFound()
        {
            // Arrange
            _patientRepositoryMock
                .Setup(r => r.GetByIdAsync(999, false, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Patient?)null);

            // Act
            var result = await _patientService.UpdatePatientAsync(999, Request());

            // Assert
            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.PatientNotFound);
            VerifyNothingSaved();
        }

        // a blank full name is rejected
        // OZ-PAT-07 UpdatePatient UTC020
        [Fact]
        public async Task UpdatePatientAsync_ShouldReturnFailure_WhenFullNameIsBlank()
        {
            ArrangeWalkInPatient();

            var result = await _patientService.UpdatePatientAsync(WalkInId, Request(fullName: "   "));

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.AuthMessage.FullNameRequired);
            VerifyNothingSaved();
        }

        // a gender outside Male/Female/Other is rejected
        // OZ-PAT-07 UpdatePatient UTC021
        [Fact]
        public async Task UpdatePatientAsync_ShouldReturnFailure_WhenGenderIsInvalid()
        {
            ArrangeWalkInPatient();

            var result = await _patientService.UpdatePatientAsync(WalkInId, Request(gender: "Unknown"));

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.InvalidGender);
            VerifyNothingSaved();
        }

        // an unknown blood type is rejected
        // OZ-PAT-07 UpdatePatient UTC022
        [Fact]
        public async Task UpdatePatientAsync_ShouldReturnFailure_WhenBloodTypeIsInvalid()
        {
            ArrangeWalkInPatient();

            var result = await _patientService.UpdatePatientAsync(WalkInId, Request(bloodType: "Z+"));

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.InvalidBloodType);
            VerifyNothingSaved();
        }

        // a date of birth one day after today (Vietnam time) is rejected
        // OZ-PAT-07 UpdatePatient UTC023
        [Fact]
        public async Task UpdatePatientAsync_ShouldReturnFailure_WhenDateOfBirthIsTomorrow()
        {
            ArrangeWalkInPatient();
            var tomorrow = DateOnly.FromDateTime(ClinicClock.Today).AddDays(1);

            var result = await _patientService.UpdatePatientAsync(WalkInId, Request(dateOfBirth: tomorrow));

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.InvalidDateOfBirth);
            VerifyNothingSaved();
        }

        // a date of birth equal to today (Vietnam time) is accepted
        // OZ-PAT-07 UpdatePatient UTC024
        [Fact]
        public async Task UpdatePatientAsync_ShouldFail_WhenDateOfBirthIsToday()
        {
            ArrangeWalkInPatient();
            var today = DateOnly.FromDateTime(ClinicClock.Today);

            var result = await _patientService.UpdatePatientAsync(WalkInId, Request(dateOfBirth: today));

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.PatientMessage.TooYoungToBook);
            VerifyNothingSaved();
        }

        [Fact]
        public async Task UpdatePatientAsync_ShouldAccept_WhenDateOfBirthIsExactlyThreeYearsAgo()
        {
            var patient = ArrangeWalkInPatient();
            var threeYearsAgo = DateOnly.FromDateTime(ClinicClock.Today).AddYears(-3);

            var result = await _patientService.UpdatePatientAsync(WalkInId, Request(dateOfBirth: threeYearsAgo));

            result.Success.Should().BeTrue();
            patient.DateOfBirth.Should().Be(threeYearsAgo);
        }

        // ===== Shared test data =====

        // A walk-in patient (no account) with a phone and email
        private Patient ArrangeWalkInPatient()
        {
            var patient = new Patient
            {
                Id = WalkInId,
                PatientCode = "BN-261021-123456",
                FullName = "Old Name",
                PhoneNumber = CurrentPhone,
                Email = "walkin@oze.vn"
            };
            _patientRepositoryMock
                .Setup(r => r.GetByIdAsync(WalkInId, false, false, It.IsAny<CancellationToken>()))
                .ReturnsAsync(patient);
            return patient;
        }

        private static UpdatePatientRequest Request(
            string fullName = "Nguyen Van A",
            string? gender = "Male",
            string? bloodType = null,
            DateOnly? dateOfBirth = null,
            string? phone = null,
            string? email = null) => new()
        {
            FullName = fullName,
            Gender = gender,
            BloodType = bloodType,
            DateOfBirth = dateOfBirth ?? new DateOnly(1990, 1, 1),
            PhoneNumber = phone,
            Email = email
        };

        private void VerifyNothingSaved()
        {
            _patientRepositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()), Times.Never);
            _patientRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
