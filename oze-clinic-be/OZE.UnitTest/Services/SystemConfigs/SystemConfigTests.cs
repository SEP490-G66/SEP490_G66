using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.SystemConfigs
{
    // Settings of the clinic: slot length (Int), opening and closing time, general exam service code
    public abstract class SystemConfigTestBase
    {
        protected readonly Mock<ISystemConfigurationRepository> _repo = new();
        protected readonly Mock<IServiceRepository> _serviceRepo = new();
        protected readonly Mock<IAuditLogService> _audit = new();
        protected readonly SystemConfigurationService _service;
        protected readonly SystemConfiguration _slot = new() { ConfigKey = ConfigKeyConstants.SlotDurationMinutes, ConfigValue = "30", DataType = "Int" };
        protected readonly SystemConfiguration _start = new() { ConfigKey = ConfigKeyConstants.ClinicWorkStartTime, ConfigValue = "08:00", DataType = "String" };
        protected readonly SystemConfiguration _end = new() { ConfigKey = ConfigKeyConstants.ClinicWorkEndTime, ConfigValue = "17:00", DataType = "String" };
        protected readonly SystemConfiguration _examCode = new() { ConfigKey = ConfigKeyConstants.GeneralExamServiceCode, ConfigValue = "DV-001", DataType = "String" };

        protected SystemConfigTestBase()
        {
            _service = new SystemConfigurationService(_repo.Object, _serviceRepo.Object, _audit.Object);
            foreach (var config in new[] { _slot, _start, _end, _examCode })
            {
                _repo.Setup(r => r.GetByKeyAsync(config.ConfigKey, It.IsAny<CancellationToken>())).ReturnsAsync(config);
            }
            _repo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<SystemConfiguration> { _slot, _start, _end, _examCode });
        }
    }

    // OZ-CFG-01 GetSystemConfig
    [Trait("Tab", "OZ-CFG-01")]
    public class GetSystemConfigTests : SystemConfigTestBase
    {
        // UTCID01 (N): every setting is listed
        [Fact]
        public async Task GetAllAsync_ShouldReturnAllSettings()
        {
            var result = await _service.GetAllAsync();

            result.Should().HaveCount(4);
            result.Should().Contain(x => x.Key == ConfigKeyConstants.SlotDurationMinutes && x.Value == "30" && x.DataType == "Int");
        }

        // UTCID02 (N): one setting by its key, spaces around the key are ignored
        [Fact]
        public async Task GetByKeyAsync_ShouldReturnSetting()
        {
            var result = await _service.GetByKeyAsync(" " + ConfigKeyConstants.ClinicWorkStartTime + " ");

            result.Value.Should().Be("08:00");
        }

        // UTCID03 (A): a key that does not exist
        [Fact]
        public async Task GetByKeyAsync_ShouldThrow_WhenNotFound()
        {
            var act = () => _service.GetByKeyAsync("Clinic.Unknown");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.NotFound);
        }
    }

    // OZ-CFG-02 UpdateSystemConfig
    [Trait("Tab", "OZ-CFG-02")]
    public class UpdateSystemConfigTests : SystemConfigTestBase
    {
        // UTCID01 (N): the slot length is changed, the change is audited
        [Fact]
        public async Task UpdateAsync_ShouldSaveNewValue()
        {
            var result = await _service.UpdateAsync(ConfigKeyConstants.SlotDurationMinutes, " 45 ", "admin-user");

            result.Value.Should().Be("45");
            _slot.UpdatedByUserId.Should().Be("admin-user");
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
            _audit.Verify(a => a.LogAsync(AuditConstants.SystemConfigUpdated, AuditConstants.SystemConfigEntity, ConfigKeyConstants.SlotDurationMinutes,
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
        }

        // UTCID02 (N): the general exam code is saved in capitals when an active service has it
        [Fact]
        public async Task UpdateAsync_ShouldSaveServiceCode_WhenServiceActive()
        {
            _serviceRepo.Setup(r => r.GetByCodeAsync("DV-002", It.IsAny<CancellationToken>())).ReturnsAsync(new Service { ServiceCode = "DV-002", IsActive = true });

            var result = await _service.UpdateAsync(ConfigKeyConstants.GeneralExamServiceCode, "dv-002", "admin-user");

            result.Value.Should().Be("DV-002");
        }

        // UTCID03 (B): the same value saves nothing
        [Fact]
        public async Task UpdateAsync_ShouldDoNothing_WhenValueUnchanged()
        {
            await _service.UpdateAsync(ConfigKeyConstants.SlotDurationMinutes, "30", "admin-user");

            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID04 (A): a key that does not exist
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenNotFound()
        {
            var act = () => _service.UpdateAsync("Clinic.Unknown", "1", "admin-user");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.NotFound);
        }

        // UTCID05 (B): a slot of 0 minutes
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenSlotZero()
        {
            var act = () => _service.UpdateAsync(ConfigKeyConstants.SlotDurationMinutes, "0", "admin-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.MustBePositive);
        }

        // UTCID06 (A): a time not in HH:mm
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenTimeInvalid()
        {
            var act = () => _service.UpdateAsync(ConfigKeyConstants.ClinicWorkStartTime, "8h", "admin-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.InvalidTime);
        }

        // UTCID07 (B): opening at the closing time
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenOpeningNotBeforeClosing()
        {
            var act = () => _service.UpdateAsync(ConfigKeyConstants.ClinicWorkStartTime, "17:00", "admin-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.WorkTimeOrder);
        }
    }

    // Clinic hotline (Clinic.Hotline): checked as a phone number, read by everyone through api/clinic/contact
    [Trait("Tab", "OZ-CFG-03")]
    public class ClinicHotlineConfigTests : SystemConfigTestBase
    {
        private readonly SystemConfiguration _hotline = new() { ConfigKey = ConfigKeyConstants.ClinicHotline, ConfigValue = "0866 866 010", DataType = "String" };

        public ClinicHotlineConfigTests()
        {
            _repo.Setup(r => r.GetByKeyAsync(ConfigKeyConstants.ClinicHotline, It.IsAny<CancellationToken>())).ReturnsAsync(_hotline);
        }

        // UTCID01 (N): a hotline written with spaces, dots or a leading + is kept as typed
        [Theory]
        [InlineData(" 0912 345 678 ", "0912 345 678")]
        [InlineData("1900.6868", "1900.6868")]
        [InlineData("+84 866-866-010", "+84 866-866-010")]
        public async Task UpdateAsync_ShouldSaveAValidHotline(string value, string saved)
        {
            var result = await _service.UpdateAsync(ConfigKeyConstants.ClinicHotline, value, "admin-user");

            result.Value.Should().Be(saved);
            _hotline.ConfigValue.Should().Be(saved);
        }

        // UTCID02 (A): letters, too few or too many digits
        [Theory]
        [InlineData("hotline")]
        [InlineData("0866 86")]
        [InlineData("0866 866 010 123 456 7")]
        [InlineData("0866--866")]
        public async Task UpdateAsync_ShouldThrow_WhenHotlineIsNotAPhoneNumber(string value)
        {
            var act = () => _service.UpdateAsync(ConfigKeyConstants.ClinicHotline, value, "admin-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.SystemConfigMessage.InvalidPhone);
            _hotline.ConfigValue.Should().Be("0866 866 010");
        }

        // UTCID03 (N): the public contact gives the saved hotline
        [Fact]
        public async Task GetClinicContactAsync_ShouldReturnTheHotline()
        {
            var result = await _service.GetClinicContactAsync();

            result.Hotline.Should().Be("0866 866 010");
        }

        // UTCID04 (B): no hotline set yet
        [Fact]
        public async Task GetClinicContactAsync_ShouldReturnNull_WhenNotSet()
        {
            _repo.Setup(r => r.GetByKeyAsync(ConfigKeyConstants.ClinicHotline, It.IsAny<CancellationToken>())).ReturnsAsync((SystemConfiguration?)null);

            var result = await _service.GetClinicContactAsync();

            result.Hotline.Should().BeNull();
        }
    }
}
