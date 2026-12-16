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
        [Fact]
        public async Task GetVariantsAsync_ShouldFail_WhenServiceNotFound()
        {
            ServiceExists(false);

            var result = await _service.GetVariantsAsync(ServiceId);

            result.Success.Should().BeFalse();
            result.Message.Should().Be(ErrorConstants.ServiceMessage.ServiceNotFound);
        }

        // OZ-SVC-10 ManageServiceVariants UTC021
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
