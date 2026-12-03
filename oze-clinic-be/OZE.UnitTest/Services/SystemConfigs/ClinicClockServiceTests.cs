using System.Text.Json;
using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.SystemConfigs
{
    // The fake clinic time set on the admin screen. The service puts the clock in force through options.Apply, which the
    // tests capture instead of moving the shared ClinicClock.
    public class ClinicClockServiceTests
    {
        private readonly Mock<ISystemConfigurationRepository> _repo = new();
        private readonly Mock<IAuditLogService> _audit = new();
        private readonly List<(DateTimeOffset? Moment, bool Running)> _applied = new();

        private ClinicClockService Service(bool allowFake = true) =>
            new(_repo.Object, _audit.Object, new ClinicClockOptions { AllowFake = allowFake, Apply = (moment, running) => _applied.Add((moment, running)) });

        private void Saved(SystemConfiguration? config) =>
            _repo.Setup(r => r.GetByKeyAsync(ConfigKeyConstants.FakeClock, It.IsAny<CancellationToken>())).ReturnsAsync(config);

        [Fact]
        public async Task SetAsync_ShouldApplyAndSaveTheChosenTime()
        {
            Saved(null);
            SystemConfiguration? added = null;
            _repo.Setup(r => r.Add(It.IsAny<SystemConfiguration>())).Callback<SystemConfiguration>(c => added = c);

            var result = await Service().SetAsync(new SetClinicClockRequest { FakeNow = "2026-12-01 08:30", Mode = "running" }, "admin");

            var expected = new DateTimeOffset(2026, 12, 1, 1, 30, 0, TimeSpan.Zero);
            _applied.Should().ContainSingle().Which.Should().Be(((DateTimeOffset?)expected, true));
            added.Should().NotBeNull();
            added!.ConfigKey.Should().Be(ConfigKeyConstants.FakeClock);
            using var json = JsonDocument.Parse(added.ConfigValue);
            json.RootElement.GetProperty("mode").GetString().Should().Be("Running");
            json.RootElement.GetProperty("from").GetDateTimeOffset().Should().Be(expected);
            result.FakeFrom.Should().Be("2026-12-01T08:30:00");
            result.Mode.Should().Be("Running");
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task SetAsync_ShouldBeRefused_OnARealServer()
        {
            var act = () => Service(allowFake: false).SetAsync(new SetClinicClockRequest { FakeNow = "2026-12-01 08:30" }, "admin");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ClinicClockMessage.NotAllowed);
            _applied.Should().BeEmpty();
        }

        [Theory]
        [InlineData("", "Frozen", ErrorConstants.ClinicClockMessage.TimeRequired)]
        [InlineData("01/12/2026", "Frozen", ErrorConstants.ClinicClockMessage.InvalidTime)]
        [InlineData("2026-12-01 08:30", "Paused", ErrorConstants.ClinicClockMessage.InvalidMode)]
        public async Task SetAsync_ShouldReject_ABadValue(string fakeNow, string mode, string message)
        {
            Saved(null);

            var act = () => Service().SetAsync(new SetClinicClockRequest { FakeNow = fakeNow, Mode = mode }, "admin");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(message);
            _applied.Should().BeEmpty();
        }

        [Fact]
        public async Task ClearAsync_ShouldGoBackToTheRealClock_AndForgetTheSetting()
        {
            var config = new SystemConfiguration { ConfigKey = ConfigKeyConstants.FakeClock, ConfigValue = "{\"from\":\"2026-12-01T01:30:00+00:00\",\"mode\":\"Frozen\",\"setAt\":\"2026-11-30T10:00:00+00:00\"}" };
            Saved(config);

            var result = await Service().ClearAsync("admin");

            _repo.Verify(r => r.Remove(config), Times.Once);
            _applied.Should().ContainSingle().Which.Moment.Should().BeNull();
            result.FakeFrom.Should().BeNull();
        }

        [Fact]
        public async Task ApplySavedAsync_ShouldCarryARunningClockOn()
        {
            var setAt = DateTimeOffset.UtcNow.AddMinutes(-30);
            var from = new DateTimeOffset(2026, 12, 1, 1, 30, 0, TimeSpan.Zero);
            Saved(new SystemConfiguration
            {
                ConfigKey = ConfigKeyConstants.FakeClock,
                ConfigValue = JsonSerializer.Serialize(new { from, mode = "Running", setAt })
            });

            await Service().ApplySavedAsync();

            var (moment, running) = _applied.Should().ContainSingle().Subject;
            running.Should().BeTrue();
            moment!.Value.Should().BeCloseTo(from.AddMinutes(30), TimeSpan.FromSeconds(5));
        }

        [Fact]
        public async Task ApplySavedAsync_ShouldDoNothing_OnARealServer()
        {
            await Service(allowFake: false).ApplySavedAsync();

            _applied.Should().BeEmpty();
            _repo.Verify(r => r.GetByKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
