namespace OZE.Common.Models
{
    // The clinic clock as the admin screen shows it
    public class ClinicClockSettingResponse
    {
        // False on a real server: the fake time cannot be set there
        public bool Allowed { get; set; }
        public bool IsFake { get; set; }
        public bool IsFrozen { get; set; }
        // The clinic's time now (fake or real), yyyy-MM-ddTHH:mm:ss
        public string ClinicTime { get; set; } = string.Empty;
        // What the manager chose: the clinic time it started from and Frozen / Running; null when the real clock is used
        public string? FakeFrom { get; set; }
        public string? Mode { get; set; }
        public DateTimeOffset? SetAt { get; set; }
    }

    public class SetClinicClockRequest
    {
        // Clinic wall-clock time, e.g. "2026-12-01 08:30"
        public string? FakeNow { get; set; }
        // "Frozen" (the default) or "Running"
        public string? Mode { get; set; }
    }

    // Whether this server may run on a fake clinic time (Development only); set at startup
    public class ClinicClockOptions
    {
        public bool AllowFake { get; set; }
        // Puts a fake moment in force (null = real clock); tests swap it so they never move the shared clock
        public Action<DateTimeOffset?, bool> Apply { get; set; } = OZE.Common.Helpers.ClinicClock.ConfigureMoment;
    }
}
