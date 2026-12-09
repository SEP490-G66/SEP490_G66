using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Patients
{
    // Family members a patient account books for ("Người thân")
    [Trait("Tab", "OZ-PAT-DEP")]
    public class DependentServiceTests
    {
        private const string HolderUserId = "holder-user";

        private readonly Mock<IPatientRepository> _patientRepository = new();
        private readonly DependentService _service;

        public DependentServiceTests()
        {
            _service = new DependentService(_patientRepository.Object);
        }

        private static DependentRequest Request(string fullName = " Nguyen Minh An ", string gender = "male", DateOnly? dateOfBirth = null) => new()
        {
            FullName = fullName,
            Gender = gender,
            Relationship = "child",
            DateOfBirth = dateOfBirth ?? new DateOnly(2016, 4, 12)
        };

        private Patient Existing(int id = 77) => new() { Id = id, PatientCode = "BN-261203-000077", FullName = "Nguyen Minh An", ManagedByUserId = HolderUserId };

        [Fact]
        public async Task CreateAsync_ShouldSaveAProfileManagedByTheAccount_WithNoAccountOrContactOfItsOwn()
        {
            Patient? saved = null;
            _patientRepository.Setup(r => r.AddAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
                .Callback<Patient, CancellationToken>((p, _) => saved = p).Returns(Task.CompletedTask);

            var result = await _service.CreateAsync(HolderUserId, Request());

            saved!.ManagedByUserId.Should().Be(HolderUserId);
            saved.UserId.Should().BeNull();
            saved.PhoneNumber.Should().BeNull();
            saved.FullName.Should().Be("Nguyen Minh An");
            saved.Gender.Should().Be(PatientConstants.Gender.Male);
            saved.PatientCode.Should().StartWith("TAM-");
            saved.IsProvisional.Should().BeTrue();
            saved.Relationship.Should().Be(PatientConstants.Relationship.Child);
            result.HasOpenAppointment.Should().BeFalse();
            _patientRepository.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // The phone is optional; when given it is kept in the usual +84 form
        [Fact]
        public async Task CreateAsync_ShouldKeepTheOptionalPhone()
        {
            Patient? saved = null;
            _patientRepository.Setup(r => r.AddAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()))
                .Callback<Patient, CancellationToken>((p, _) => saved = p).Returns(Task.CompletedTask);
            var request = Request();
            request.PhoneNumber = "0912345678";

            await _service.CreateAsync(HolderUserId, request);

            saved!.PhoneNumber.Should().Be("+84912345678");
        }

        [Fact]
        public async Task CreateAsync_ShouldThrow_WhenTheRelationshipIsMissing()
        {
            var request = Request();
            request.Relationship = "";

            var act = () => _service.CreateAsync(HolderUserId, request);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DependentMessage.RelationshipInvalid);
        }

        // At most 10 family members per account
        [Fact]
        public async Task CreateAsync_ShouldThrow_WhenTheAccountHasTenAlready()
        {
            _patientRepository.Setup(r => r.GetDependentsAsync(HolderUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Enumerable.Range(1, PatientConstants.MaxDependents).Select(i => Existing(i)).ToList());

            var act = () => _service.CreateAsync(HolderUserId, Request());

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.DependentMessage.TooMany);
            _patientRepository.Verify(r => r.AddAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("  ", "Male", ErrorConstants.DependentMessage.FullNameRequired)]
        [InlineData("Nguyen Minh An", "", ErrorConstants.DependentMessage.GenderRequired)]
        [InlineData("Nguyen Minh An", "Unknown", ErrorConstants.PatientMessage.InvalidGender)]
        public async Task CreateAsync_ShouldCheckTheForm(string fullName, string gender, string message)
        {
            var act = () => _service.CreateAsync(HolderUserId, Request(fullName, gender));

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(message);
            _patientRepository.Verify(r => r.AddAsync(It.IsAny<Patient>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreateAsync_ShouldRefuseADateOfBirthInTheFuture()
        {
            var act = () => _service.CreateAsync(HolderUserId, Request(dateOfBirth: DateOnly.FromDateTime(DateTime.Today.AddYears(1))));

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.DependentMessage.DateOfBirthInFuture);
        }

        [Fact]
        public async Task UpdateAsync_ShouldChangeTheProfile_WhenTheAccountManagesIt()
        {
            var dependent = Existing();
            _patientRepository.Setup(r => r.GetDependentAsync(HolderUserId, 77, It.IsAny<CancellationToken>())).ReturnsAsync(dependent);

            var result = await _service.UpdateAsync(HolderUserId, 77, Request("Nguyen Minh Anh", "Female", new DateOnly(2015, 1, 1)));

            dependent.FullName.Should().Be("Nguyen Minh Anh");
            dependent.Gender.Should().Be(PatientConstants.Gender.Female);
            dependent.DateOfBirth.Should().Be(new DateOnly(2015, 1, 1));
            result.FullName.Should().Be("Nguyen Minh Anh");
            _patientRepository.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateAsync_ShouldThrowNotFound_WhenTheProfileIsNotTheAccounts()
        {
            var act = () => _service.UpdateAsync(HolderUserId, 99, Request());

            (await act.Should().ThrowAsync<NotFoundException>()).WithMessage(ErrorConstants.DependentMessage.NotFound);
        }

        [Fact]
        public async Task DeleteAsync_ShouldSoftDelete_WhenNoUnfinishedAppointment()
        {
            var dependent = Existing();
            _patientRepository.Setup(r => r.GetDependentAsync(HolderUserId, 77, It.IsAny<CancellationToken>())).ReturnsAsync(dependent);

            await _service.DeleteAsync(HolderUserId, 77);

            dependent.DeletedAt.Should().NotBeNull();
            _patientRepository.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_ShouldRefuse_WhenTheProfileHasAnUnfinishedAppointment()
        {
            var dependent = Existing();
            _patientRepository.Setup(r => r.GetDependentAsync(HolderUserId, 77, It.IsAny<CancellationToken>())).ReturnsAsync(dependent);
            _patientRepository.Setup(r => r.HasUnfinishedAppointmentsAsync(77, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var act = () => _service.DeleteAsync(HolderUserId, 77);

            (await act.Should().ThrowAsync<BadRequestException>()).WithMessage(ErrorConstants.DependentMessage.HasOpenAppointment);
            dependent.DeletedAt.Should().BeNull();
        }

        [Fact]
        public async Task GetMineAsync_ShouldListTheAccountsFamily_WithWhetherEachHasAnOpenAppointment()
        {
            _patientRepository.Setup(r => r.GetDependentsAsync(HolderUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Patient> { Existing(77), Existing(78) });
            _patientRepository.Setup(r => r.HasUnfinishedAppointmentsAsync(78, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var result = await _service.GetMineAsync(HolderUserId);

            result.Select(x => (x.Id, x.HasOpenAppointment)).Should().Equal((77, false), (78, true));
        }
    }
}
