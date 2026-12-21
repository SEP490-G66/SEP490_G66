using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // GetBookableServices
    [Trait("Tab", "OZ-APPT-01")]
    public class GetBookableServicesTests : AppointmentFollowUpTestBase
    {
        // open services with their variants; the general exam is marked mandatory
        // OZ-APPT-01 GetBookableServices UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Open services: general exam, braces (1 variant)
        // Input: N/A
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetBookableServicesAsync_ShouldReturnServicesAndMarkGeneralExam()
        {
            var braces = new Service { Id = 7, ServiceCode = "NIENG", ServiceName = "Nieng rang", ReferencePrice = 1000, IsActive = true };
            braces.Variants = new List<ServiceVariant> { new() { Id = 71, ServiceId = 7, VariantName = "Mac cai su", ReferencePrice = 2000, IsActive = true } };
            _appointmentRepoMock.Setup(r => r.GetBookableServicesAsync()).ReturnsAsync(new List<Service> { _generalExamService, braces });

            var result = await _service.GetBookableServicesAsync();

            result.Should().HaveCount(2);
            result.Single(x => x.ServiceId == _generalExamService.Id).IsMandatory.Should().BeTrue();
            var nieng = result.Single(x => x.ServiceId == 7);
            nieng.IsMandatory.Should().BeFalse();
            nieng.Variants.Should().ContainSingle(v => v.VariantId == 71 && v.ReferencePrice == 2000);
        }

        // no open service
        // OZ-APPT-01 GetBookableServices UTC002
        // [UTC002] Type: Boundary
        // Pre-conditions: Can connect with server
        //   No open service
        // Input: N/A
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetBookableServicesAsync_ShouldReturnEmpty_WhenNoService()
        {
            _appointmentRepoMock.Setup(r => r.GetBookableServicesAsync()).ReturnsAsync(new List<Service>());

            var result = await _service.GetBookableServicesAsync();

            result.Should().BeEmpty();
        }

        // the general exam code is not configured
        // OZ-APPT-01 GetBookableServices UTC003
        // [UTC003] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   General exam service code is not set
        // Input: N/A
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "System configuration Booking.GeneralExamServiceCode is missing"
        [Fact]
        public async Task GetBookableServicesAsync_ShouldThrow_WhenGeneralExamConfigMissing()
        {
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.GeneralExamServiceCode)).ReturnsAsync((string?)null);

            var act = () => _service.GetBookableServicesAsync();

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should()
                .Be(string.Format(ErrorConstants.AppointmentMessage.ConfigMissing, ConfigKeyConstants.GeneralExamServiceCode));
        }
    }
}
