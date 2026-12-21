using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.UnitTest.Services.Imaging
{
    [Trait("Tab", "OZ-IMG-05")]
    public class CancelImagingRequestTests : ImagingRequestTestBase
    {
        // OZ-IMG-05 CancelImagingRequest UTC019
        // [UTC019] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Imaging request 99 of this doctor is Pending
        // Input: ImagingRequestId=99
        //   CancelReason="  Patient left  "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CancelAsync_ShouldCancelPendingRequest_AndKeepClinicalNotes()
        {
            var imagingRequest = PendingRequest();
            imagingRequest.Notes = "Clinical note";
            _staffRepository
                .Setup(r => r.GetByUserIdAsync(DoctorUserId))
                .ReturnsAsync(new StaffProfile { Id = 5, UserId = DoctorUserId });
            _imagingRequestRepository
                .Setup(r => r.GetTrackedByIdAsync(99, It.IsAny<CancellationToken>()))
                .ReturnsAsync(imagingRequest);
            _imagingRequestRepository
                .Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var result = await _service.CancelAsync(DoctorUserId, 99, new CancelImagingRequest
            {
                CancelReason = "  Patient left  "
            });

            imagingRequest.RequestStatus.Should().Be(ImagingRequestConstants.Cancelled);
            imagingRequest.CancelReason.Should().Be("Patient left");
            imagingRequest.Notes.Should().Be("Clinical note");
            imagingRequest.UpdatedAt.Should().NotBeNull();
            result.RequestStatus.Should().Be(ImagingRequestConstants.Cancelled);
            result.CancelReason.Should().Be("Patient left");
            result.PatientId.Should().Be(3);
        }

        // OZ-IMG-05 CancelImagingRequest UTC020, UTC021
        // [UTC020] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Imaging request 99 of this doctor is Pending
        // Input: ImagingRequestId=99
        //   CancelReason=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter cancel reason."
        // [UTC021] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Imaging request 99 of this doctor is Pending
        // Input: ImagingRequestId=99
        //   CancelReason=""
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter cancel reason."
        [Theory]
        // UTC020
        [InlineData(null)]
        // UTC021
        [InlineData("")]
        public async Task CancelAsync_ShouldRejectMissingReason(string? reason)
        {
            SetupPendingRequest();

            var act = () => _service.CancelAsync(DoctorUserId, 99, new CancelImagingRequest { CancelReason = reason });

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingRequestMessage.CancelReasonRequired);
            _imagingRequestRepository.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // OZ-IMG-05 CancelImagingRequest UTC022
        // [UTC022] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Imaging request 99 of this doctor is In progress
        // Input: ImagingRequestId=99
        //   CancelReason="No longer needed"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Cannot cancel imaging request because the imaging request is InProgress."
        [Theory]
        // UTC022
        [InlineData("InProgress")]
        public async Task CancelAsync_ShouldRejectRequestThatIsNotPending(string status)
        {
            var imagingRequest = PendingRequest();
            imagingRequest.RequestStatus = status;
            SetupPendingRequest(imagingRequest);

            var act = () => _service.CancelAsync(DoctorUserId, 99, new CancelImagingRequest { CancelReason = "No longer needed" });

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be($"Cannot cancel imaging request because the imaging request is {status}.");
            imagingRequest.CancelReason.Should().BeNull();
        }

        // OZ-IMG-05 CancelImagingRequest UTC023
        // [UTC023] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Imaging request 99 was created by another doctor
        // Input: ImagingRequestId=99
        //   CancelReason="No longer needed"
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "You do not have permission to cancel this imaging request."
        [Fact]
        public async Task CancelAsync_ShouldRejectDoctorWhoDidNotCreateTheRequest()
        {
            var imagingRequest = PendingRequest();
            imagingRequest.RequestedByDoctorId = 8;
            SetupPendingRequest(imagingRequest);

            var act = () => _service.CancelAsync(DoctorUserId, 99, new CancelImagingRequest { CancelReason = "No longer needed" });

            var error = await act.Should().ThrowAsync<ForbiddenException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingRequestMessage.CannotCancelRequest);
        }

        // OZ-IMG-05 CancelImagingRequest UTC024
        // [UTC024] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Imaging request 99 does not exist
        // Input: ImagingRequestId=99
        //   CancelReason="No longer needed"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Imaging request not found."
        [Fact]
        public async Task CancelAsync_ShouldReturnNotFound_WhenRequestDoesNotExist()
        {
            _staffRepository
                .Setup(r => r.GetByUserIdAsync(DoctorUserId))
                .ReturnsAsync(new StaffProfile { Id = 5, UserId = DoctorUserId });
            _imagingRequestRepository
                .Setup(r => r.GetTrackedByIdAsync(99, It.IsAny<CancellationToken>()))
                .ReturnsAsync((ImagingRequest?)null);

            var act = () => _service.CancelAsync(DoctorUserId, 99, new CancelImagingRequest { CancelReason = "No longer needed" });

            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingRequestMessage.RequestNotFound);
        }
    }
}
