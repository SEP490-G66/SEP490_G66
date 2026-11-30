using FluentAssertions;
using Moq;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // GetBookableDoctors: the booking forms only offer doctors with a shift in the bookable window
    [Trait("Tab", "OZ-APPT-01")]
    public class GetBookableDoctorsTests : AppointmentFollowUpTestBase
    {
        private static StaffSchedule Shift(int doctorId, string name, int day) => new()
        {
            StaffProfileId = doctorId,
            StaffProfile = new StaffProfile { Id = doctorId, FullName = name },
            ScheduleDate = DateOnly.FromDateTime(DateTime.Today).AddDays(day),
        };

        // A doctor with several shifts is listed once; the list is sorted by name
        [Fact]
        public async Task GetBookableDoctorsAsync_ShouldListEachDoctorWithAShiftOnce()
        {
            _appointmentRepoMock
                .Setup(r => r.GetDoctorShiftsInRangeAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), null))
                .ReturnsAsync(new List<StaffSchedule> { Shift(5, "BS. Tran Minh Khoa", 1), Shift(4, "BS. Le Thu Ha", 1), Shift(5, "BS. Tran Minh Khoa", 2) });

            var result = await _service.GetBookableDoctorsAsync();

            result.Select(x => x.DoctorId).Should().Equal(4, 5);
            result[0].DoctorName.Should().Be("BS. Le Thu Ha");
        }

        // No shift in the window: no doctor is offered
        [Fact]
        public async Task GetBookableDoctorsAsync_ShouldReturnEmpty_WhenNoShift()
        {
            _appointmentRepoMock
                .Setup(r => r.GetDoctorShiftsInRangeAsync(It.IsAny<DateOnly>(), It.IsAny<DateOnly>(), null))
                .ReturnsAsync(new List<StaffSchedule>());

            var result = await _service.GetBookableDoctorsAsync();

            result.Should().BeEmpty();
        }
    }
}
