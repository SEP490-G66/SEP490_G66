using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // BookingHeldTime
    [Trait("Tab", "OZ-APPT-23")]
    public class BookingHeldTimeTests : BookingFlowTestBase
    {
        private static AvailableSlotRequest Query() => new() { Date = Tomorrow, DoctorId = DoctorId };

        // rounding of the held time (service minutes, slot minutes -> held minutes)
        // OZ-APPT-23 BookingHeldTime UTC096
        [Fact]
        public void HeldMinutes_ShouldRoundUpToWholeSlots()
        {
            var cases = new[] { (20, 30, 30), (30, 30, 30), (45, 30, 60), (75, 30, 90), (10, 15, 15), (0, 30, 0), (45, 0, 45) };

            foreach (var (serviceMinutes, slotMinutes, expected) in cases)
            {
                SlotTimeHelper.HeldMinutes(serviceMinutes, slotMinutes).Should().Be(expected);
            }
        }

        // slot boundaries of the day (time, slot minutes -> on a slot)
        // OZ-APPT-23 BookingHeldTime UTC097
        [Fact]
        public void IsOnSlot_ShouldMatchSlotBoundaries()
        {
            var cases = new[] { (8, 0, 30, true), (8, 30, 30, true), (8, 15, 30, false), (8, 15, 15, true), (8, 20, 0, true) };

            foreach (var (hour, minute, slotMinutes, expected) in cases)
            {
                SlotTimeHelper.IsOnSlot(new TimeOnly(hour, minute), slotMinutes).Should().Be(expected);
            }
        }

        // a 20-minute service still holds a whole 30-minute slot, so it ends on the grid
        // OZ-APPT-23 BookingHeldTime UTC098
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldHoldWholeSlot_WhenServiceIsShorter()
        {
            _generalExamService.EstimatedMinutes = 20;

            var result = await _service.GetAvailableSlotsAsync(Query());

            result.Select(x => x.SlotStart).Should().Equal(new TimeOnly(8, 0), new TimeOnly(8, 30), new TimeOnly(9, 0), new TimeOnly(9, 30));
            result.Should().OnlyContain(x => x.SlotEnd == x.SlotStart.AddMinutes(30));
        }

        // BR-SCH-02 / TC02 - an exam visit holds one 30-minute slot, whatever its services' estimate (45 minutes here)
        // OZ-APPT-23 BookingHeldTime UTC099
        [Fact]
        public async Task GetAvailableSlotsAsync_ShouldHoldOneSlot_WhenExamServicesAreLonger()
        {
            _generalExamService.EstimatedMinutes = 45;

            var result = await _service.GetAvailableSlotsAsync(Query());

            result.Select(x => x.SlotStart).Should().Equal(new TimeOnly(8, 0), new TimeOnly(8, 30), new TimeOnly(9, 0), new TimeOnly(9, 30));
            result.Should().OnlyContain(x => x.SlotEnd == x.SlotStart.AddMinutes(30));
        }
    }
}
