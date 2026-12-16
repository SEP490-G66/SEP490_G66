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
    // Doctor "doctor-user-1" (staff 10) reviews imaging request 40, which they ordered
    public abstract class ImagingReviewTestBase
    {
        protected const string DoctorUserId = "doctor-user-1";
        protected const int DoctorId = 10;
        protected const long RequestId = 40;

        protected readonly Mock<IImagingRequestRepository> _requests = new();
        protected readonly Mock<IStaffRepository> _staff = new();
        protected readonly Mock<IImagingRequestService> _requestService = new();
        protected readonly ImagingReviewService _service;
        protected readonly ImagingRequest _request;

        protected ImagingReviewTestBase()
        {
            _service = new ImagingReviewService(_requests.Object, _staff.Object, _requestService.Object);
            _staff.Setup(r => r.GetByUserIdAsync(DoctorUserId)).ReturnsAsync(new StaffProfile { Id = DoctorId, UserId = DoctorUserId });
            _staff.Setup(r => r.GetByUserIdAsync("nobody")).ReturnsAsync((StaffProfile?)null);
            _requests.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            _request = Request(RequestId, ImagingRequestConstants.Completed);
            _requests.Setup(r => r.GetTrackedWithResultsAsync(RequestId, It.IsAny<CancellationToken>())).ReturnsAsync(_request);
        }

        protected static ImagingRequest Request(long id, string status, int doctorId = DoctorId) => new()
        {
            Id = id,
            ExaminationId = 200,
            RequestedByDoctorId = doctorId,
            ImagingType = ImagingRequestConstants.Panoramic,
            TargetArea = "Tooth 36",
            RequestStatus = status,
            CreatedAt = new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero)
        };

        protected static ImagingResult Picture(long id, string reviewStatus = MedicalRecordConstants.PendingImageStatus,
            DateTimeOffset? reviewedAt = null, string? doctorNotes = null) => new()
        {
            Id = id,
            ImagingRequestId = RequestId,
            FilePath = $"imaging/{id}.png",
            FileName = $"{id}.png",
            ReviewStatus = reviewStatus,
            ReviewedAt = reviewedAt,
            DoctorNotes = doctorNotes,
            CreatedAt = new DateTimeOffset(2026, 12, 12, 9, 0, 0, TimeSpan.Zero).AddMinutes(id)
        };

        protected void VerifyNotSaved() =>
            _requests.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Trait("Tab", "OZ-IMG-08")]
    public class ApproveImagingReviewTests : ImagingReviewTestBase
    {
        // OZ-IMG-08 ApproveImagingReview UTC033
        [Fact]
        public async Task ApproveAsync_ShouldApproveAllWaitingPictures()
        {
            _request.Results.Add(Picture(1));
            _request.Results.Add(Picture(2));

            var result = await _service.ApproveAsync(DoctorUserId, RequestId);

            _request.Results.Should().OnlyContain(x => x.ReviewStatus == MedicalRecordConstants.ReviewedImageStatus
                && x.ReviewedByDoctorId == DoctorId && x.ReviewedAt != null && x.DoctorNotes == null);
            result.Status.Should().Be(ImagingRequestConstants.ReviewApproved);
            result.Images.Should().HaveCount(2);
            _requests.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-IMG-08 ApproveImagingReview UTC034
        [Fact]
        public async Task ApproveAsync_ShouldLeaveAlreadyRejectedPictureUnchanged()
        {
            var rejectedAt = new DateTimeOffset(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);
            _request.Results.Add(Picture(1));
            _request.Results.Add(Picture(2, MedicalRecordConstants.RejectedImageStatus, rejectedAt, "Anh bi mo"));

            await _service.ApproveAsync(DoctorUserId, RequestId);

            _request.Results.Single(x => x.Id == 1).ReviewStatus.Should().Be(MedicalRecordConstants.ReviewedImageStatus);
            var rejected = _request.Results.Single(x => x.Id == 2);
            rejected.ReviewStatus.Should().Be(MedicalRecordConstants.RejectedImageStatus);
            rejected.ReviewedAt.Should().Be(rejectedAt);
            rejected.DoctorNotes.Should().Be("Anh bi mo");
        }

        // OZ-IMG-08 ApproveImagingReview UTC035
        [Fact]
        public async Task ApproveAsync_ShouldSaveTrimmedNote()
        {
            _request.Results.Add(Picture(1));

            var result = await _service.ApproveAsync(DoctorUserId, RequestId, new ApproveImagingRequest { Note = "  Chan doan tuy viem  " });

            _request.Results.Single().DoctorNotes.Should().Be("Chan doan tuy viem");
            result.DoctorNote.Should().Be("Chan doan tuy viem");
        }

        // OZ-IMG-08 ApproveImagingReview UTC036
        [Fact]
        public async Task ApproveAsync_ShouldStoreNoNote_WhenNoteIsEmpty()
        {
            foreach (var note in new[] { null, "", "   " })
            {
                _request.Results.Clear();
                _request.Results.Add(Picture(1));

                await _service.ApproveAsync(DoctorUserId, RequestId, new ApproveImagingRequest { Note = note });

                _request.Results.Single().ReviewStatus.Should().Be(MedicalRecordConstants.ReviewedImageStatus);
                _request.Results.Single().DoctorNotes.Should().BeNull();
            }
        }

        // OZ-IMG-08 ApproveImagingReview UTC037
        [Fact]
        public async Task ApproveAsync_ShouldAcceptNoteOf1000Characters_AndReject1001()
        {
            _request.Results.Add(Picture(1));
            var tooLong = () => _service.ApproveAsync(DoctorUserId, RequestId, new ApproveImagingRequest { Note = new string('a', 1001) });

            var error = await tooLong.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.ReviewNoteInvalid);
            VerifyNotSaved();

            await _service.ApproveAsync(DoctorUserId, RequestId, new ApproveImagingRequest { Note = new string('a', 1000) });
            _request.Results.Single().DoctorNotes.Should().HaveLength(1000);
        }

        // OZ-IMG-08 ApproveImagingReview UTC038
        [Fact]
        public async Task ApproveAsync_ShouldReject_WhenNoPicture()
        {
            var act = () => _service.ApproveAsync(DoctorUserId, RequestId);

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.NothingToReview);
            VerifyNotSaved();
        }

        // OZ-IMG-08 ApproveImagingReview UTC039
        [Fact]
        public async Task ApproveAsync_ShouldReject_WhenUserHasNoDoctorProfile()
        {
            var act = () => _service.ApproveAsync("nobody", RequestId);

            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.DoctorNotFound);
        }

        // OZ-IMG-08 ApproveImagingReview UTC040
        [Fact]
        public async Task ApproveAsync_ShouldReject_WhenRequestDoesNotExist()
        {
            _requests.Setup(r => r.GetTrackedWithResultsAsync(999, It.IsAny<CancellationToken>())).ReturnsAsync((ImagingRequest?)null);

            var act = () => _service.ApproveAsync(DoctorUserId, 999);

            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingRequestMessage.RequestNotFound);
        }

        // OZ-IMG-08 ApproveImagingReview UTC041
        [Fact]
        public async Task ApproveAsync_ShouldReject_WhenRequestBelongsToAnotherDoctor()
        {
            _request.RequestedByDoctorId = 99;
            _request.Results.Add(Picture(1));

            var act = () => _service.ApproveAsync(DoctorUserId, RequestId);

            var error = await act.Should().ThrowAsync<ForbiddenException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.CannotReviewRequest);
            VerifyNotSaved();
        }

        // OZ-IMG-08 ApproveImagingReview UTC042
        [Fact]
        public async Task ApproveAsync_ShouldReject_WhenRequestIsStillPending()
        {
            _request.RequestStatus = ImagingRequestConstants.Pending;
            _request.Results.Add(Picture(1));

            var act = () => _service.ApproveAsync(DoctorUserId, RequestId);

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be("Cannot review because the imaging request is Pending.");
            VerifyNotSaved();
        }
    }

    [Trait("Tab", "OZ-IMG-09")]
    public class RetakeImagingTests : ImagingReviewTestBase
    {
        // OZ-IMG-09 RetakeImaging UTC043
        [Fact]
        public async Task RetakeAsync_ShouldRejectWaitingPictures_AndOrderRetake()
        {
            _request.Results.Add(Picture(1));

            var result = await _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "  Anh bi mo  " });

            var picture = _request.Results.Single();
            picture.ReviewStatus.Should().Be(MedicalRecordConstants.RejectedImageStatus);
            picture.ReviewedByDoctorId.Should().Be(DoctorId);
            picture.ReviewedAt.Should().NotBeNull();
            picture.DoctorNotes.Should().Be("Anh bi mo");
            result.Status.Should().Be(ImagingRequestConstants.ReviewRetake);
            result.RetakeReason.Should().Be("Anh bi mo");
            _requestService.Verify(s => s.CreateRetakeAsync(DoctorUserId, RequestId, "Anh bi mo", It.IsAny<CancellationToken>()), Times.Once);
            _requests.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-IMG-09 RetakeImaging UTC044
        [Fact]
        public async Task RetakeAsync_ShouldLeaveAlreadyApprovedPictureUnchanged()
        {
            var approvedAt = new DateTimeOffset(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);
            _request.Results.Add(Picture(1));
            _request.Results.Add(Picture(2, MedicalRecordConstants.ReviewedImageStatus, approvedAt));

            await _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "Anh bi mo" });

            _request.Results.Single(x => x.Id == 1).ReviewStatus.Should().Be(MedicalRecordConstants.RejectedImageStatus);
            var approved = _request.Results.Single(x => x.Id == 2);
            approved.ReviewStatus.Should().Be(MedicalRecordConstants.ReviewedImageStatus);
            approved.ReviewedAt.Should().Be(approvedAt);
            approved.DoctorNotes.Should().BeNull();
        }

        // OZ-IMG-09 RetakeImaging UTC045
        [Fact]
        public async Task RetakeAsync_ShouldAcceptReasonOf500Characters()
        {
            _request.Results.Add(Picture(1));
            var reason = new string('a', 500);

            await _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = reason });

            _request.Results.Single().DoctorNotes.Should().Be(reason);
        }

        // OZ-IMG-09 RetakeImaging UTC046
        [Fact]
        public async Task RetakeAsync_ShouldRejectReasonOf501Characters()
        {
            _request.Results.Add(Picture(1));

            var act = () => _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = new string('a', 501) });

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.RetakeReasonInvalid);
            _requestService.Verify(s => s.CreateRetakeAsync(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            VerifyNotSaved();
        }

        // OZ-IMG-09 RetakeImaging UTC047
        [Fact]
        public async Task RetakeAsync_ShouldRequireReason()
        {
            _request.Results.Add(Picture(1));

            foreach (var reason in new[] { null, "", "   " })
            {
                var act = () => _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = reason });

                var error = await act.Should().ThrowAsync<BadRequestException>();
                error.Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.RetakeReasonRequired);
            }
            VerifyNotSaved();
        }

        // OZ-IMG-09 RetakeImaging UTC048
        [Fact]
        public async Task RetakeAsync_ShouldReject_WhenNoPicture()
        {
            var act = () => _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "Anh bi mo" });

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.NothingToReview);
            _requestService.Verify(s => s.CreateRetakeAsync(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // OZ-IMG-09 RetakeImaging UTC049
        [Fact]
        public async Task RetakeAsync_ShouldReject_WhenRequestBelongsToAnotherDoctor()
        {
            _request.RequestedByDoctorId = 99;
            _request.Results.Add(Picture(1));

            var act = () => _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "Anh bi mo" });

            var error = await act.Should().ThrowAsync<ForbiddenException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.CannotReviewRequest);
            VerifyNotSaved();
        }

        // OZ-IMG-09 RetakeImaging UTC050
        [Fact]
        public async Task RetakeAsync_ShouldKeepPicturesWaiting_WhenExaminationIsLocked()
        {
            _request.Results.Add(Picture(1));
            _requestService
                .Setup(s => s.CreateRetakeAsync(DoctorUserId, RequestId, "Anh bi mo", It.IsAny<CancellationToken>()))
                .ThrowsAsync(new BadRequestException(ErrorConstants.ExaminationMessage.AlreadyLocked));

            var act = () => _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "Anh bi mo" });

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
            _request.Results.Single().ReviewStatus.Should().Be(MedicalRecordConstants.PendingImageStatus);
            VerifyNotSaved();
        }
    }

    [Trait("Tab", "OZ-IMG-10")]
    public class GetImagingReviewsTests : ImagingReviewTestBase
    {
        private void SetupList(params ImagingRequest[] requests) =>
            _requests
                .Setup(r => r.GetForReviewAsync(DoctorId, ImagingRequestConstants.ReviewListLimit, It.IsAny<CancellationToken>()))
                .ReturnsAsync(requests.ToList());

        private static ImagingRequest WaitingRequest()
        {
            var request = Request(40, ImagingRequestConstants.Completed);
            request.Results.Add(Picture(1));
            return request;
        }

        // OZ-IMG-10 GetImagingReviews UTC051
        [Fact]
        public async Task GetReviewsAsync_ShouldReturnAllRequests_WhenNoStatus()
        {
            SetupList(WaitingRequest(), Request(42, ImagingRequestConstants.Cancelled));

            var result = await _service.GetReviewsAsync(DoctorUserId, null);

            result.Select(x => (x.Id, x.Status)).Should().Equal(
                (40L, ImagingRequestConstants.ReviewPending),
                (42L, ImagingRequestConstants.ReviewCancelled));
        }

        // OZ-IMG-10 GetImagingReviews UTC052
        [Fact]
        public async Task GetReviewsAsync_ShouldFilterByTrimmedStatus_IgnoringCase()
        {
            SetupList(WaitingRequest(), Request(42, ImagingRequestConstants.Cancelled));

            var result = await _service.GetReviewsAsync(DoctorUserId, " cancelled ");

            result.Should().ContainSingle().Which.Id.Should().Be(42);
        }

        // OZ-IMG-10 GetImagingReviews UTC053
        [Fact]
        public async Task GetReviewsAsync_ShouldUseLatestDecision()
        {
            var rejectedOnly = Request(43, ImagingRequestConstants.Completed);
            rejectedOnly.Results.Add(Picture(5, MedicalRecordConstants.RejectedImageStatus, new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero), "Anh bi mo"));
            var approvedLater = Request(44, ImagingRequestConstants.Completed);
            approvedLater.Results.Add(Picture(6, MedicalRecordConstants.RejectedImageStatus, new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero), "Anh bi mo"));
            approvedLater.Results.Add(Picture(7, MedicalRecordConstants.ReviewedImageStatus, new DateTimeOffset(2026, 12, 12, 11, 0, 0, TimeSpan.Zero)));
            SetupList(rejectedOnly, approvedLater);

            var result = await _service.GetReviewsAsync(DoctorUserId, null);

            result.Single(x => x.Id == 43).Status.Should().Be(ImagingRequestConstants.ReviewRetake);
            result.Single(x => x.Id == 44).Status.Should().Be(ImagingRequestConstants.ReviewApproved);
        }

        // OZ-IMG-10 GetImagingReviews UTC054
        [Fact]
        public async Task GetReviewsAsync_ShouldReturnEmpty_WhenDoctorHasNoRequest()
        {
            SetupList();

            var result = await _service.GetReviewsAsync(DoctorUserId, null);

            result.Should().BeEmpty();
        }

        // OZ-IMG-10 GetImagingReviews UTC055
        [Fact]
        public async Task GetReviewsAsync_ShouldRejectUnknownStatus()
        {
            var act = () => _service.GetReviewsAsync(DoctorUserId, "Done");

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.ReviewStatusInvalid);
            _requests.Verify(r => r.GetForReviewAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // OZ-IMG-10 GetImagingReviews UTC056
        [Fact]
        public async Task GetReviewsAsync_ShouldReject_WhenUserHasNoDoctorProfile()
        {
            var act = () => _service.GetReviewsAsync("nobody", null);

            var error = await act.Should().ThrowAsync<NotFoundException>();
            error.Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.DoctorNotFound);
        }
    }
}
