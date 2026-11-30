using System.Globalization;
using System.Text.Json;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Helpers;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    // The fake clinic time set on the admin screen. It takes effect at once (ClinicClock) and is saved in
    // SystemConfigurations (Clinic.FakeClock), so a restart keeps it. Only on a server that allows it (Development).
    public class ClinicClockService : IClinicClockService
    {
        private const string Frozen = "Frozen";
        private const string Running = "Running";
        private const string WallClockFormat = "yyyy-MM-ddTHH:mm:ss";

        private readonly ISystemConfigurationRepository _repository;
        private readonly IAuditLogService _auditLogService;
        private readonly ClinicClockOptions _options;

        public ClinicClockService(ISystemConfigurationRepository repository, IAuditLogService auditLogService, ClinicClockOptions options)
        {
            _repository = repository;
            _auditLogService = auditLogService;
            _options = options;
        }

        // What is saved: the fake moment chosen, the mode, and the real moment it was set (to carry a running clock on)
        private sealed record Saved(DateTimeOffset From, string Mode, DateTimeOffset SetAt);

        public async Task<ClinicClockSettingResponse> GetAsync(CancellationToken cancellationToken = default)
        {
            var saved = Read(await _repository.GetByKeyAsync(ConfigKeyConstants.FakeClock, cancellationToken));
            return ToResponse(saved);
        }

        public async Task<ClinicClockSettingResponse> SetAsync(SetClinicClockRequest request, string userId, CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(_options.AllowFake, ErrorConstants.ClinicClockMessage.NotAllowed);
            ConditionGuard.Ensure(!string.IsNullOrWhiteSpace(request?.FakeNow), ErrorConstants.ClinicClockMessage.TimeRequired);

            DateTimeOffset? from;
            try
            {
                from = ClinicClock.ParseFakeNow(request!.FakeNow);
            }
            catch (FormatException)
            {
                from = null;
            }
            ConditionGuard.Ensure(from.HasValue, ErrorConstants.ClinicClockMessage.InvalidTime);

            var mode = string.IsNullOrWhiteSpace(request.Mode) ? Frozen : request.Mode.Trim();
            mode = string.Equals(mode, Running, StringComparison.OrdinalIgnoreCase) ? Running
                : string.Equals(mode, Frozen, StringComparison.OrdinalIgnoreCase) ? Frozen
                : string.Empty;
            ConditionGuard.Ensure(mode.Length > 0, ErrorConstants.ClinicClockMessage.InvalidMode);

            var config = await _repository.GetByKeyAsync(ConfigKeyConstants.FakeClock, cancellationToken);
            var before = Read(config);
            var saved = new Saved(from!.Value, mode, DateTimeOffset.UtcNow);
            var value = JsonSerializer.Serialize(new { from = saved.From, mode = saved.Mode, setAt = saved.SetAt });

            if (config == null)
            {
                config = new SystemConfiguration
                {
                    ConfigKey = ConfigKeyConstants.FakeClock,
                    DataType = "Json",
                    Description = "Giờ giả của phòng khám (chỉ máy chủ thử nghiệm)"
                };
                _repository.Add(config);
            }
            config.ConfigValue = value;
            config.UpdatedAt = DateTimeOffset.UtcNow;
            config.UpdatedByUserId = userId;
            await _repository.SaveChangesAsync(cancellationToken);

            _options.Apply(saved.From, saved.Mode == Running);
            await _auditLogService.LogAsync(AuditConstants.ClinicClockChanged, AuditConstants.SystemConfigEntity, ConfigKeyConstants.FakeClock,
                before == null ? null : new { From = WallClock(before.From), before.Mode }, new { From = WallClock(saved.From), saved.Mode });

            return ToResponse(saved);
        }

        public async Task<ClinicClockSettingResponse> ClearAsync(string userId, CancellationToken cancellationToken = default)
        {
            ConditionGuard.Ensure(_options.AllowFake, ErrorConstants.ClinicClockMessage.NotAllowed);

            var config = await _repository.GetByKeyAsync(ConfigKeyConstants.FakeClock, cancellationToken);
            var before = Read(config);
            if (config != null)
            {
                _repository.Remove(config);
                await _repository.SaveChangesAsync(cancellationToken);
            }

            _options.Apply(null, false);
            if (before != null)
            {
                await _auditLogService.LogAsync(AuditConstants.ClinicClockChanged, AuditConstants.SystemConfigEntity, ConfigKeyConstants.FakeClock,
                    new { From = WallClock(before.From), before.Mode }, null);
            }

            return ToResponse(null);
        }

        public async Task ApplySavedAsync(CancellationToken cancellationToken = default)
        {
            if (!_options.AllowFake)
            {
                return;
            }

            var saved = Read(await _repository.GetByKeyAsync(ConfigKeyConstants.FakeClock, cancellationToken));
            if (saved == null)
            {
                return;
            }

            var running = saved.Mode == Running;
            // A running clock carries on from where it would be now, as if the server had never stopped
            var moment = running ? saved.From + (DateTimeOffset.UtcNow - saved.SetAt) : saved.From;
            _options.Apply(moment, running);
        }

        private static Saved? Read(SystemConfiguration? config)
        {
            if (string.IsNullOrWhiteSpace(config?.ConfigValue))
            {
                return null;
            }

            try
            {
                using var json = JsonDocument.Parse(config.ConfigValue);
                var root = json.RootElement;
                var mode = root.GetProperty("mode").GetString() == Running ? Running : Frozen;
                return new Saved(root.GetProperty("from").GetDateTimeOffset(), mode, root.GetProperty("setAt").GetDateTimeOffset());
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
            {
                return null;
            }
        }

        private static string WallClock(DateTimeOffset moment) =>
            ClinicClock.ToClinicTime(moment).ToString(WallClockFormat, CultureInfo.InvariantCulture);

        private ClinicClockSettingResponse ToResponse(Saved? saved) => new()
        {
            Allowed = _options.AllowFake,
            IsFake = ClinicClock.IsFake,
            IsFrozen = ClinicClock.IsFrozen,
            ClinicTime = WallClock(ClinicClock.UtcNow),
            FakeFrom = saved == null ? null : WallClock(saved.From),
            Mode = saved?.Mode,
            SetAt = saved?.SetAt
        };
    }
}
