using FluentAssertions;
using OZE.Application.Services;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // Booking slots are offered only in the clinic's opening hours, 08:00–12:00 and 13:30–19:00, whatever the shift says
    [Trait("Tab", "Appointments-Booking")]
    public class ClinicHoursTests
    {
        private static readonly AppointmentService.ClinicHours Hours = AppointmentService.ClinicHours.Default;

        [Theory]
        [InlineData(8, 0, 8, 30)]
        [InlineData(11, 30, 12, 0)]
        [InlineData(13, 30, 14, 0)]
        [InlineData(18, 30, 19, 0)]
        public void Allows_ShouldAccept_ASlotInsideOpeningHours(int h1, int m1, int h2, int m2)
        {
            Hours.Allows(new TimeOnly(h1, m1), new TimeOnly(h2, m2)).Should().BeTrue();
        }

        [Theory]
        [InlineData(7, 30, 8, 0)]
        [InlineData(0, 0, 0, 30)]
        [InlineData(12, 0, 12, 30)]
        [InlineData(13, 0, 13, 30)]
        [InlineData(11, 30, 12, 30)]
        [InlineData(18, 30, 19, 30)]
        [InlineData(23, 30, 0, 0)]
        public void Allows_ShouldRefuse_ASlotBeforeOpeningInTheBreakOrAfterClosing(int h1, int m1, int h2, int m2)
        {
            Hours.Allows(new TimeOnly(h1, m1), new TimeOnly(h2, m2)).Should().BeFalse();
        }
    }
}
