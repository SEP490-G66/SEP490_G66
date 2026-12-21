using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.LeaveRequests
{
    // OZ-LEAVE-01 CreateLeaveRequest (gửi và rút đơn xin nghỉ)
    [Trait("Tab", "OZ-LEAVE-01")]
    public class CreateLeaveRequestTests : LeaveRequestTestBase
    {
        // a morning leave on a day with a morning shift is created as Pending
        // OZ-LEAVE-01 CreateLeaveRequest UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-a"
        //   Doctor A works morning and afternoon on 20/11/2026
        // Input: LeaveDate=20/11/2026
        //   Slot="morning"
        //   Reason="Kham suc khoe"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task Create_MorningWithShift_CreatesPending()
        {
            GivenShifts(Shift(8, 12), Shift(13, 17));
            LeaveRequest? added = null;
            _leaveRepo.Setup(r => r.AddAsync(It.IsAny<LeaveRequest>(), It.IsAny<CancellationToken>()))
                      .Callback<LeaveRequest, CancellationToken>((x, _) => added = x);

            var result = await _service.CreateAsync(StaffUserId,
                new CreateLeaveRequestRequest { LeaveDate = _leaveDate, Slot = "morning", Reason = "Kham suc khoe" });

            added!.Status.Should().Be(LeaveRequestConstants.Pending);
            added.Slot.Should().Be(LeaveRequestConstants.SlotMorning);
            result.StaffRole.Should().Be(RoleConstants.DoctorRole);
        }

        // no shift in that time means nothing to take leave from
        // OZ-LEAVE-01 CreateLeaveRequest UTC002
        // [UTC002] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-a"
        //   Doctor A works only the afternoon on 20/11/2026
        // Input: LeaveDate=20/11/2026
        //   Slot="Morning"
        //   Reason="Ly do"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "You have no shift in that time to take leave from."
        [Fact]
        public async Task Create_NoShiftInSlot_Throws()
        {
            GivenShifts(Shift(13, 17));

            var act = () => _service.CreateAsync(StaffUserId,
                new CreateLeaveRequestRequest { LeaveDate = _leaveDate, Slot = "Morning", Reason = "Ly do" });

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.LeaveRequestMessage.NoShiftToLeave);
        }

        // a past date is refused
        // OZ-LEAVE-01 CreateLeaveRequest UTC003
        // [UTC003] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-a"
        //   10/11/2026 is in the past
        // Input: LeaveDate=10/11/2026
        //   Slot=null
        //   Reason="Ly do"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Leave can only be requested for a future shift."
        [Fact]
        public async Task Create_PastDate_Throws()
        {
            var act = () => _service.CreateAsync(StaffUserId,
                new CreateLeaveRequestRequest { LeaveDate = _leaveDate.AddDays(-10), Reason = "Ly do" });

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.LeaveRequestMessage.DateInPast);
        }

        // a second request over the same time is refused
        // OZ-LEAVE-01 CreateLeaveRequest UTC004
        // [UTC004] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-a"
        //   Doctor A already has a pending leave on 20/11/2026
        // Input: LeaveDate=20/11/2026
        //   Slot=null
        //   Reason="Ly do"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "You already have a pending or approved leave request for that time."
        [Fact]
        public async Task Create_Overlapping_Throws()
        {
            GivenShifts(Shift(8, 12));
            _leaveRepo.Setup(r => r.HasActiveOverlapAsync(_staff.Id, _leaveDate, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var act = () => _service.CreateAsync(StaffUserId, new CreateLeaveRequestRequest { LeaveDate = _leaveDate, Reason = "Ly do" });

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.LeaveRequestMessage.AlreadyRequested);
        }

        // an unknown slot value is refused
        // OZ-LEAVE-01 CreateLeaveRequest UTC005
        // [UTC005] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-a"
        //   20/11/2026 is in the future
        // Input: LeaveDate=20/11/2026
        //   Slot="Evening"
        //   Reason="Ly do"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Slot must be Morning, Afternoon or empty for the whole day."
        [Fact]
        public async Task Create_InvalidSlot_Throws()
        {
            var act = () => _service.CreateAsync(StaffUserId,
                new CreateLeaveRequestRequest { LeaveDate = _leaveDate, Slot = "Evening", Reason = "Ly do" });

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.LeaveRequestMessage.SlotInvalid);
        }

        // only the owner can cancel, and only while pending
        // OZ-LEAVE-01 CreateLeaveRequest UTC006
        // [UTC006] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-b"
        //   Leave request 11 of Doctor A is pending
        // Input: LeaveRequestId=11
        //   Action=Cancel
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "You can only cancel your own leave request."
        [Fact]
        public async Task Cancel_NotOwner_Forbidden()
        {
            var leave = PendingLeave();

            var act = () => _service.CancelAsync(SubstituteUserId, leave.Id);

            await act.Should().ThrowAsync<ForbiddenException>().WithMessage(ErrorConstants.LeaveRequestMessage.NotOwner);
        }
    }
}
