using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.ClinicServices
{
    [Trait("Tab", "OZ-SVC-10")]
    public class ServiceVariantTests : ClinicServiceTestBase
    {
        private const int ServiceId = 5;
        private const int VariantId = 11;

        private static Service SampleService() => new() { Id = ServiceId, ServiceCode = "NIENG", ServiceName = "Nieng rang" };

        private static ServiceVariant SampleVariant(bool isActive = true) => new()
        {
            Id = VariantId,
            ServiceId = ServiceId,
            VariantCode = "NIENG-KL",
            VariantName = "Mac cai kim loai",
            ReferencePrice = 30000000m,
            EstimatedMinutes = 60,
            DisplayOrder = 1,
            IsActive = isActive
        };

        private static SaveServiceVariantRequest ValidRequest() => new()
        {
            VariantCode = " nieng-su ",
            VariantName = " Mac cai su ",
            Description = "  ",
            ReferencePrice = 40000000m,
            EstimatedMinutes = 90,
            DisplayOrder = 2
        };

        private void ServiceExists(bool exists = true)
        {
            _serviceRepositoryMock
                .Setup(r => r.GetByIdAsync(ServiceId, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(exists ? SampleService() : null);
        }

        private void VariantExists(ServiceVariant? variant)
        {
            _serviceRepositoryMock
                .Setup(r => r.GetVariantByIdAsync(ServiceId, VariantId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(variant);
        }

        // OZ-SVC-10 ManageServiceVariants UTC019
        // [UTC019] Type: Normal
        // Pre-conditions: Can connect with server
        //   Service Id 5 "Nieng rang" (code "NIENG") exists
        //   Service has 2 variants: "NIENG-KL" "Mac cai kim loai" (price 30000000, 60 minutes) active, and the same variant inactive
        // Input: ServiceId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetVariantsAsync_ShouldReturnVariants_WhenServiceExists()
        {
            ServiceExists();
            _serviceRepositoryMock
                .Setup(r => r.GetVariantsByServiceIdAsync(ServiceId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ServiceVariant> { SampleVariant(), SampleVariant(isActive: false) });

            var result = await _service.GetVariantsAsync(ServiceId);

            result.Success.Should().BeTrue();
            result.Data.Should().HaveCount(2);
            result.Data![0].VariantCode.Should().Be("NIENG-KL");
        }

        // OZ-SVC-10 ManageServiceVariants UTC020
        // [UTC020] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No service with Id 5
        // Input: ServiceId=5
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Service not found in system"
        [Fact]
        public async Task GetVariantsAsync_ShouldFail_WhenServiceNotFound()
        {
            ServiceExists(false);

            var result = await _service.GetVariantsAsync(ServiceId);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceMessage.ServiceNotFound);
        }

        // OZ-SVC-10 ManageServiceVariants UTC021
        // [UTC021] Type: Normal
        // Pre-conditions: Can connect with server
        //   Service Id 5 "Nieng rang" (code "NIENG") exists
        //   Variant code "NIENG-SU" not used yet
        // Input: ServiceId=5
        //   VariantCode=" nieng-su "
        //   VariantName=" Mac cai su "
        //   Description="  "
        //   ReferencePrice=40000000
        //   EstimatedMinutes=90
        //   DisplayOrder=2
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateVariantAsync_ShouldNormalizeAndSave_WhenValid()
        {
            ServiceExists();
            ServiceVariant? added = null;
            _serviceRepositoryMock
                .Setup(r => r.AddVariantAsync(It.IsAny<ServiceVariant>(), It.IsAny<CancellationToken>()))
                .Callback<ServiceVariant, CancellationToken>((v, _) => added = v)
                .Returns(Task.CompletedTask);

            var result = await _service.CreateVariantAsync(ServiceId, ValidRequest());

            result.Success.Should().BeTrue();
            added.Should().NotBeNull();
            added!.ServiceId.Should().Be(ServiceId);
            added.VariantCode.Should().Be("NIENG-SU");
            added.VariantName.Should().Be("Mac cai su");
            added.Description.Should().BeNull();
            added.IsActive.Should().BeTrue();
            _serviceRepositoryMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-SVC-10 ManageServiceVariants UTC022
        // [UTC022] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   No service with Id 5
        // Input: ServiceId=5
        //   VariantCode=" nieng-su "
        //   VariantName=" Mac cai su "
        //   Description="  "
        //   ReferencePrice=40000000
        //   EstimatedMinutes=90
        //   DisplayOrder=2
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Service not found in system"
        [Fact]
        public async Task CreateVariantAsync_ShouldFail_WhenServiceNotFound()
        {
            ServiceExists(false);

            var result = await _service.CreateVariantAsync(ServiceId, ValidRequest());

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceMessage.ServiceNotFound);
            _serviceRepositoryMock.Verify(r => r.AddVariantAsync(It.IsAny<ServiceVariant>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // OZ-SVC-10 ManageServiceVariants UTC023
        // [UTC023] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Service Id 5 "Nieng rang" (code "NIENG") exists
        //   Variant code "NIENG-SU" already used
        // Input: ServiceId=5
        //   VariantCode=" nieng-su "
        //   VariantName=" Mac cai su "
        //   Description="  "
        //   ReferencePrice=40000000
        //   EstimatedMinutes=90
        //   DisplayOrder=2
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message: "Variant code already exists in system"
        [Fact]
        public async Task CreateVariantAsync_ShouldFail_WhenCodeExists()
        {
            ServiceExists();
            _serviceRepositoryMock
                .Setup(r => r.VariantCodeExistsAsync("NIENG-SU", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var result = await _service.CreateVariantAsync(ServiceId, ValidRequest());

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceVariantMessage.VariantCodeExist);
        }

        // OZ-SVC-10 ManageServiceVariants UTC024
        // [UTC024] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Service Id 5 "Nieng rang" (code "NIENG") exists
        //   Variant code "NIENG-SU" not used yet
        // Input: ServiceId=5
        //   VariantCode=" nieng-su "
        //   VariantName=" Mac cai su "
        //   Description="  "
        //   Case 1: ReferencePrice=-1, EstimatedMinutes=30, DisplayOrder=0
        //   Case 2: ReferencePrice=100, EstimatedMinutes=0, DisplayOrder=0
        //   Case 3: ReferencePrice=100, EstimatedMinutes=30, DisplayOrder=-1
        // Expected: Return: F
        //   Exception: N/A
        //   Log Message:
        //   Case 1: "Reference price must be greater than or equal to 0"
        //   Case 2: "Estimated minutes must be greater than 0"
        //   Case 3: "Display order must be greater than or equal to 0"
        [Fact]
        public async Task CreateVariantAsync_ShouldFail_WhenFieldsInvalid()
        {
            ServiceExists();
            var cases = new (decimal Price, int Minutes, int Order, string Expected)[]
            {
                (-1m, 30, 0, ErrorConstants.ServiceVariantMessage.InvalidPrice),
                (100m, 0, 0, ErrorConstants.ServiceVariantMessage.InvalidEstimatedMinutes),
                (100m, 30, -1, ErrorConstants.ServiceVariantMessage.InvalidDisplayOrder)
            };

            foreach (var c in cases)
            {
                var request = ValidRequest();
                request.ReferencePrice = c.Price;
                request.EstimatedMinutes = c.Minutes;
                request.DisplayOrder = c.Order;

                var result = await _service.CreateVariantAsync(ServiceId, request);

                result.Success.Should().BeFalse();
                result.Message.Should().Be(c.Expected);
            }
        }

        // OZ-SVC-10 ManageServiceVariants UTC025
        // [UTC025] Type: Normal
        // Pre-conditions: Can connect with server
        //   Service Id 5 "Nieng rang" (code "NIENG") exists
        //   Variant Id 11 "NIENG-KL" "Mac cai kim loai" (price 30000000, 60 minutes, order 1, active) belongs to service Id 5
        //   Variant code "NIENG-SU" not used yet
        // Input: ServiceId=5
        //   VariantId=11
        //   VariantCode=" nieng-su "
        //   VariantName=" Mac cai su "
        //   Description="  "
        //   ReferencePrice=40000000
        //   EstimatedMinutes=90
        //   DisplayOrder=2
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateVariantAsync_ShouldUpdateFields_WhenValid()
        {
            var variant = SampleVariant();
            VariantExists(variant);

            var result = await _service.UpdateVariantAsync(ServiceId, VariantId, ValidRequest());

            result.Success.Should().BeTrue();
            variant.VariantCode.Should().Be("NIENG-SU");
            variant.ReferencePrice.Should().Be(40000000m);
            variant.IsActive.Should().BeTrue();
            variant.UpdatedAt.Should().NotBeNull();
        }
    }
}
