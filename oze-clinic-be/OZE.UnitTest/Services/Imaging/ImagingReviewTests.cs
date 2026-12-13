using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Imaging
{
    // The doctor reviews the pictures the technician took: approve them, or send the order back for a retake
    public abstract class ImagingReviewTestBase
    {
        protected const string DoctorUserId = "doctor-user-1";
        protected const int DoctorId = 10;
        protected const long RequestId = 40;

        protected readonly Mock<IImagingRequestRepository> _imagingRepo = new();
        protected readonly Mock<IStaffRepository> _staffRepo = new();
        protected readonly Mock<IImagingRequestService> _imagingService = new();
        protected readonly ImagingReviewService _service;
        protected readonly ImagingRequest _request;

        protected ImagingReviewTestBase()
        {
            _service = new ImagingReviewService(_imagingRepo.Object, _staffRepo.Object, _imagingService.Object);
            _staffRepo.Setup(r => r.GetByUserIdAsync(DoctorUserId)).ReturnsAsync(new StaffProfile { Id = DoctorId, FullName = "BS. Khoa" });

            _request = new ImagingRequest
            {
                Id = RequestId,
                ExaminationId = 7,
                RequestedByDoctorId = DoctorId,
                ImagingType = "Panorama",
                TargetArea = "Toan ham",
                ClinicalIndication = "Dau rang khon",
                RequestStatus = ImagingRequestConstants.Completed,
                CreatedAt = DateTimeOffset.UtcNow.AddHours(-1)
            };
            _request.Results.Add(Picture(1, MedicalRecordConstants.PendingImageStatus));
            _imagingRepo.Setup(r => r.GetTrackedWithResultsAsync(RequestId, It.IsAny<CancellationToken>())).ReturnsAsync(_request);
        }

        protected static ImagingResult Picture(long id, string reviewStatus) => new()
        {
            Id = id,
            ImagingRequestId = RequestId,
            FileName = $"pano-{id}.png",
            FilePath = $"imaging/pano-{id}.png",
            ReviewStatus = reviewStatus,
            CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-30 + id)
        };
    }

    // OZ-IMG-10 ApproveImagingReview
    [Trait("Tab", "OZ-IMG-10")]
    public class ApproveImagingReviewTests : ImagingReviewTestBase
    {
        // UTCID01 (N): every picture waiting for review is approved and carries who approved it and when
        [Fact]
        public async Task ApproveAsync_ShouldApproveAllPendingPictures()
        {
            _request.Results.Add(Picture(2, MedicalRecordConstants.PendingImageStatus));

            var result = await _service.ApproveAsync(DoctorUserId, RequestId);

            _request.Results.Should().OnlyContain(x =>
                x.ReviewStatus == MedicalRecordConstants.ReviewedImageStatus && x.ReviewedByDoctorId == DoctorId && x.ReviewedAt != null);
            result.Status.Should().Be(ImagingRequestConstants.ReviewApproved);
            _imagingRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (B): a picture already decided is left as it was
        [Fact]
        public async Task ApproveAsync_ShouldLeaveDecidedPicturesAlone()
        {
            var rejected = Picture(2, MedicalRecordConstants.RejectedImageStatus);
            _request.Results.Add(rejected);

            await _service.ApproveAsync(DoctorUserId, RequestId);

            rejected.ReviewStatus.Should().Be(MedicalRecordConstants.RejectedImageStatus);
            rejected.ReviewedByDoctorId.Should().BeNull();
        }

        // UTCID02a (N): the doctor's note is trimmed, kept on the approved pictures and shown on the review
        [Fact]
        public async Task ApproveAsync_ShouldKeepTheDoctorNote()
        {
            var result = await _service.ApproveAsync(DoctorUserId, RequestId, new ApproveImagingRequest { Note = "  Chan doan tuy viem  " });

            _request.Results.Single().DoctorNotes.Should().Be("Chan doan tuy viem");
            result.DoctorNote.Should().Be("Chan doan tuy viem");
        }

        // UTCID02b (B): a blank note is kept as no note
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ApproveAsync_ShouldKeepNoNote_WhenNoteBlank(string? note)
        {
            var result = await _service.ApproveAsync(DoctorUserId, RequestId, new ApproveImagingRequest { Note = note });

            _request.Results.Single().DoctorNotes.Should().BeNull();
            result.DoctorNote.Should().BeNull();
        }

        // UTCID02c (B): a note at the length limit is accepted, one character over it is refused and nothing is saved
        [Fact]
        public async Task ApproveAsync_ShouldAcceptNoteAtLimit_AndRefuseOneOver()
        {
            await _service.ApproveAsync(DoctorUserId, RequestId, new ApproveImagingRequest { Note = new string('a', ImagingRequestConstants.ReviewNoteMaxLength) });
            _request.Results.Single().ReviewStatus.Should().Be(MedicalRecordConstants.ReviewedImageStatus);

            _request.Results.Single().ReviewStatus = MedicalRecordConstants.PendingImageStatus;
            _imagingRepo.Invocations.Clear();
            var act = () => _service.ApproveAsync(DoctorUserId, RequestId, new ApproveImagingRequest { Note = new string('a', ImagingRequestConstants.ReviewNoteMaxLength + 1) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.ReviewNoteInvalid);
            _request.Results.Single().ReviewStatus.Should().Be(MedicalRecordConstants.PendingImageStatus);
            _imagingRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID03 (A): nothing is waiting for the doctor
        [Fact]
        public async Task ApproveAsync_ShouldThrow_WhenNothingToReview()
        {
            _request.Results.Clear();

            var act = () => _service.ApproveAsync(DoctorUserId, RequestId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.NothingToReview);
            _imagingRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID04 (A): the user has no doctor profile
        [Fact]
        public async Task ApproveAsync_ShouldThrow_WhenDoctorNotFound()
        {
            _staffRepo.Setup(r => r.GetByUserIdAsync("nobody")).ReturnsAsync((StaffProfile?)null);

            var act = () => _service.ApproveAsync("nobody", RequestId);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.DoctorNotFound);
        }

        // UTCID05 (A): the imaging request does not exist
        [Fact]
        public async Task ApproveAsync_ShouldThrow_WhenRequestNotFound()
        {
            var act = () => _service.ApproveAsync(DoctorUserId, 999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ImagingRequestMessage.RequestNotFound);
        }

        // UTCID06 (A): only the doctor who ordered it reviews it
        [Fact]
        public async Task ApproveAsync_ShouldThrow_WhenAnotherDoctorOrdered()
        {
            _request.RequestedByDoctorId = 99;

            var act = () => _service.ApproveAsync(DoctorUserId, RequestId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.CannotReviewRequest);
        }

        // UTCID07 (A): the pictures are not in yet
        [Fact]
        public async Task ApproveAsync_ShouldThrow_WhenRequestNotCompleted()
        {
            _request.RequestStatus = "Pending";

            var act = () => _service.ApproveAsync(DoctorUserId, RequestId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message
                .Should().Be(string.Format(ErrorConstants.ImagingCaptureMessage.ReviewNotCompleted, "Pending"));
        }
    }

    // OZ-IMG-11 RetakeImaging
    [Trait("Tab", "OZ-IMG-11")]
    public class RetakeImagingTests : ImagingReviewTestBase
    {
        public RetakeImagingTests()
        {
            _imagingService
                .Setup(s => s.CreateRetakeAsync(DoctorUserId, RequestId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ImagingRequestResponse { Id = 41, ExaminationId = 7 });
        }

        // UTCID01 (N): the pictures are rejected with the reason and a free retake order is made from the old one
        [Fact]
        public async Task RetakeAsync_ShouldRejectPictures_AndOrderARetake()
        {
            var result = await _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "  Anh bi mo  " });

            var picture = _request.Results.Single();
            picture.ReviewStatus.Should().Be(MedicalRecordConstants.RejectedImageStatus);
            picture.ReviewedByDoctorId.Should().Be(DoctorId);
            picture.ReviewedAt.Should().NotBeNull();
            picture.DoctorNotes.Should().Be("Anh bi mo");
            result.Status.Should().Be(ImagingRequestConstants.ReviewRetake);
            result.RetakeReason.Should().Be("Anh bi mo");
            _imagingService.Verify(s => s.CreateRetakeAsync(DoctorUserId, RequestId, "Anh bi mo", It.IsAny<CancellationToken>()), Times.Once);
            _imagingRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (B): only the pictures waiting for review are rejected, the ones already kept stay kept
        [Fact]
        public async Task RetakeAsync_ShouldLeaveDecidedPicturesAlone()
        {
            var kept = Picture(2, MedicalRecordConstants.ReviewedImageStatus);
            _request.Results.Add(kept);

            await _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "Anh bi mo" });

            kept.ReviewStatus.Should().Be(MedicalRecordConstants.ReviewedImageStatus);
            kept.DoctorNotes.Should().BeNull();
        }

        // UTCID03 (B): the reason at the length limit is accepted
        [Fact]
        public async Task RetakeAsync_ShouldAcceptReasonAtLimit()
        {
            var reason = new string('a', ImagingRequestConstants.RetakeReasonMaxLength);

            await _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = reason });

            _request.Results.Single().DoctorNotes.Should().Be(reason);
        }

        // UTCID04 (B): one character over the limit is refused and nothing is ordered
        [Fact]
        public async Task RetakeAsync_ShouldThrow_WhenReasonTooLong()
        {
            var act = () => _service.RetakeAsync(DoctorUserId, RequestId,
                new RetakeImagingRequest { Reason = new string('a', ImagingRequestConstants.RetakeReasonMaxLength + 1) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.RetakeReasonInvalid);
            _imagingService.Verify(s => s.CreateRetakeAsync(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID05 (A): the reason is missing
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task RetakeAsync_ShouldThrow_WhenReasonBlank(string? reason)
        {
            var act = () => _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = reason });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.RetakeReasonRequired);
            _request.Results.Single().ReviewStatus.Should().Be(MedicalRecordConstants.PendingImageStatus);
        }

        // UTCID06 (A): nothing is waiting for review
        [Fact]
        public async Task RetakeAsync_ShouldThrow_WhenNothingToReview()
        {
            _request.Results.Clear();

            var act = () => _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "Anh bi mo" });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.NothingToReview);
            _imagingService.Verify(s => s.CreateRetakeAsync(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID07 (A): another doctor's order
        [Fact]
        public async Task RetakeAsync_ShouldThrow_WhenAnotherDoctorOrdered()
        {
            _request.RequestedByDoctorId = 99;

            var act = () => _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "Anh bi mo" });

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.CannotReviewRequest);
        }

        // UTCID08 (A): the new order is refused (for example the examination is locked), so the pictures stay waiting
        [Fact]
        public async Task RetakeAsync_ShouldKeepPicturesPending_WhenNewOrderFails()
        {
            _imagingService
                .Setup(s => s.CreateRetakeAsync(DoctorUserId, RequestId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new BadRequestException(ErrorConstants.ExaminationMessage.AlreadyLocked));

            var act = () => _service.RetakeAsync(DoctorUserId, RequestId, new RetakeImagingRequest { Reason = "Anh bi mo" });

            await act.Should().ThrowAsync<BadRequestException>();
            _request.Results.Single().ReviewStatus.Should().Be(MedicalRecordConstants.PendingImageStatus);
            _imagingRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // OZ-IMG-12 GetImagingReviews
    [Trait("Tab", "OZ-IMG-12")]
    public class GetImagingReviewsTests : ImagingReviewTestBase
    {
        private ImagingRequest Cancelled()
        {
            return new ImagingRequest { Id = 42, ExaminationId = 8, RequestedByDoctorId = DoctorId, ImagingType = "Cephalo", RequestStatus = ImagingRequestConstants.Cancelled, CreatedAt = DateTimeOffset.UtcNow };
        }

        private void Return(params ImagingRequest[] requests) =>
            _imagingRepo.Setup(r => r.GetForReviewAsync(DoctorId, ImagingRequestConstants.ReviewListLimit, It.IsAny<CancellationToken>()))
                .ReturnsAsync(requests.ToList());

        // UTCID01 (N): without a filter every request of the doctor comes back with its review status
        [Fact]
        public async Task GetReviewsAsync_ShouldReturnAllWithStatus()
        {
            Return(_request, Cancelled());

            var result = await _service.GetReviewsAsync(DoctorUserId, null);

            result.Select(x => x.Status).Should().Equal(ImagingRequestConstants.ReviewPending, ImagingRequestConstants.ReviewCancelled);
        }

        // UTCID02 (N): the status filter ignores letter case
        [Fact]
        public async Task GetReviewsAsync_ShouldFilterByStatus_IgnoringCase()
        {
            Return(_request, Cancelled());

            var result = await _service.GetReviewsAsync(DoctorUserId, " cancelled ");

            result.Should().ContainSingle(x => x.Id == 42);
        }

        // UTCID03 (N): the latest decision counts, so a rejected picture gives Retake and an approved one gives Approved
        [Fact]
        public async Task GetReviewsAsync_ShouldReadLatestDecision()
        {
            var retake = new ImagingRequest { Id = 43, ExaminationId = 9, RequestedByDoctorId = DoctorId, ImagingType = "Panorama", RequestStatus = ImagingRequestConstants.Completed, CreatedAt = DateTimeOffset.UtcNow };
            var rejected = Picture(5, MedicalRecordConstants.RejectedImageStatus);
            rejected.ReviewedAt = DateTimeOffset.UtcNow;
            retake.Results.Add(rejected);
            var approved = new ImagingRequest { Id = 44, ExaminationId = 10, RequestedByDoctorId = DoctorId, ImagingType = "Panorama", RequestStatus = ImagingRequestConstants.Completed, CreatedAt = DateTimeOffset.UtcNow };
            var old = Picture(6, MedicalRecordConstants.RejectedImageStatus);
            old.ReviewedAt = DateTimeOffset.UtcNow.AddMinutes(-20);
            var latest = Picture(7, MedicalRecordConstants.ReviewedImageStatus);
            latest.ReviewedAt = DateTimeOffset.UtcNow;
            approved.Results.Add(old);
            approved.Results.Add(latest);
            Return(retake, approved);

            var result = await _service.GetReviewsAsync(DoctorUserId, null);

            result.Single(x => x.Id == 43).Status.Should().Be(ImagingRequestConstants.ReviewRetake);
            result.Single(x => x.Id == 44).Status.Should().Be(ImagingRequestConstants.ReviewApproved);
        }

        // UTCID04 (B): nothing ordered yet
        [Fact]
        public async Task GetReviewsAsync_ShouldReturnEmpty_WhenNoRequests()
        {
            Return();

            var result = await _service.GetReviewsAsync(DoctorUserId, null);

            result.Should().BeEmpty();
        }

        // UTCID05 (A): a status outside Pending, Approved, Retake, Cancelled
        [Fact]
        public async Task GetReviewsAsync_ShouldThrow_WhenStatusInvalid()
        {
            var act = () => _service.GetReviewsAsync(DoctorUserId, "Done");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.ReviewStatusInvalid);
        }

        // UTCID06 (A): the user has no doctor profile
        [Fact]
        public async Task GetReviewsAsync_ShouldThrow_WhenDoctorNotFound()
        {
            _staffRepo.Setup(r => r.GetByUserIdAsync("nobody")).ReturnsAsync((StaffProfile?)null);

            var act = () => _service.GetReviewsAsync("nobody", null);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.DoctorNotFound);
        }
    }
}
