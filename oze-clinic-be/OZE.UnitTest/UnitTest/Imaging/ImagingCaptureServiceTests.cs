using OZE.UnitTest.Helpers;
using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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
    // Imaging request 99 (Panoramic, "Tooth 36") of examination 10, technician 7, simulator capture SIM-1
    public abstract class ImagingCaptureTestBase
    {
        protected const long RequestId = 99;
        protected const string TechnicianUserId = "tech-user";
        protected const string SimulationId = "SIM-1";

        protected readonly Mock<IImagingCaptureRepository> _captures = new();
        protected readonly Mock<IImagingRequestRepository> _requests = new();
        protected readonly Mock<IStaffRepository> _staff = new();
        protected readonly Mock<IImagingRequestService> _requestService = new();
        protected readonly Mock<ISimulatorClient> _simulator = new();
        protected readonly Mock<IImagingFileStore> _files = new();
        protected readonly ImagingCaptureService _service;
        protected readonly ImagingRequest _request = new()
        {
            Id = RequestId,
            ExaminationId = 10,
            ImagingType = ImagingRequestConstants.Panoramic,
            TargetArea = "Tooth 36",
            RequestStatus = ImagingRequestConstants.Pending
        };

        protected ImagingCaptureTestBase()
        {
            _service = new ImagingCaptureService(_captures.Object, _requests.Object, _staff.Object, _requestService.Object,
                _simulator.Object, _files.Object, new Mock<ILogger<ImagingCaptureService>>().Object);

            _staff.Setup(r => r.GetByUserIdAsync(TechnicianUserId)).ReturnsAsync(new StaffProfile { Id = 7, UserId = TechnicianUserId });
            _requests.Setup(r => r.GetTrackedByIdAsync(RequestId, It.IsAny<CancellationToken>())).ReturnsAsync(_request);
            // The completion check after storing pictures reads the request without tracking
            _requests.Setup(r => r.GetByIdAsync(RequestId, It.IsAny<CancellationToken>())).ReturnsAsync(_request);
            _captures.Setup(r => r.GetResultsAsync(RequestId, It.IsAny<CancellationToken>())).ReturnsAsync(new List<ImagingResult>());
        }

        protected ImagingCapture RunningCapture(string status = ImagingCaptureConstants.Capturing)
        {
            var capture = new ImagingCapture
            {
                ImagingRequestId = RequestId,
                TechnicianId = 7,
                SimulationId = SimulationId,
                DeviceId = "XR-PANO-01",
                Modality = ImagingCaptureConstants.ModalityPanoramic,
                BodyRegion = "Tooth 36",
                ImageCount = 2,
                Kv = 70,
                Status = status,
                Progress = 10,
                CreatedAt = new DateTimeOffset(2026, 11, 16, 9, 0, 0, TimeSpan.Zero)
            };
            _captures.Setup(r => r.GetBySimulationIdAsync(SimulationId, It.IsAny<CancellationToken>())).ReturnsAsync(capture);
            return capture;
        }

        protected static SimulatorCapture SimulatorState(string status, int progress = 0, params SimulatorImage[] images) => new()
        {
            SimulationId = SimulationId,
            OrderReference = "IR-99",
            DeviceId = "XR-PANO-01",
            Modality = ImagingCaptureConstants.ModalityPanoramic,
            Status = status,
            Progress = progress,
            Images = images.ToList()
        };

        protected static SimulatorImage Image(int sequence) => new()
        {
            ImageId = $"IMG-{SimulationId}-{sequence}",
            FileName = $"panoramic_{SimulationId}_{sequence}.png",
            ContentType = "image/png",
            SequenceNumber = sequence,
            BodyRegion = "Tooth 36"
        };

        protected void SimulatorReturns(SimulatorCapture state) =>
            _simulator.Setup(s => s.GetCaptureAsync(SimulationId, It.IsAny<CancellationToken>())).ReturnsAsync(SimulatorResult<SimulatorCapture>.Ok(state));

        protected void ImagesDownload() =>
            _simulator.Setup(s => s.DownloadImageAsync(SimulationId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(SimulatorResult<byte[]>.Ok(new byte[] { 1, 2, 3 }));
    }

    [Trait("Tab", "OZ-IMG-07")]
    public class UploadImagingResultTests : ImagingCaptureTestBase
    {
        private static UploadedImagingFile Png(string name = "pano.png", byte[]? data = null) =>
            new(name, "image/png", data ?? TestFileBytes.For(name, 4));

        // upload one PNG on a pending request → saved and request moves to InProgress
        // OZ-IMG-07 UploadImagingResult UTC029
        // [UTC029] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "tech-user"
        //   Imaging request 99 is Pending
        // Input: ImagingRequestId=99
        //   Files=pano.png (PNG, 4 bytes)
        //   Note="  note  "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UploadAsync_ShouldSaveImage_WhenRequestPending()
        {
            List<ImagingResult>? added = null;
            _files.Setup(f => f.SaveAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _captures.Setup(r => r.AddResults(It.IsAny<IEnumerable<ImagingResult>>()))
                .Callback<IEnumerable<ImagingResult>>(rows => added = rows.ToList());
            _captures.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            var result = await _service.UploadAsync(TechnicianUserId, RequestId, new List<UploadedImagingFile> { Png() }, "  note  ");

            result.Should().ContainSingle();
            result[0].FileName.Should().Be("pano.png");
            added.Should().ContainSingle();
            added![0].UploadedByTechnicianId.Should().Be(7);
            added[0].TechnicianNotes.Should().Be("note");
            _request.RequestStatus.Should().Be(ImagingRequestConstants.InProgress);
            _files.Verify(f => f.SaveAsync(It.Is<string>(p => p.EndsWith(".png")), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // no files chosen
        // OZ-IMG-07 UploadImagingResult UTC030
        // [UTC030] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "tech-user"
        //   Imaging request 99 is Pending
        // Input: ImagingRequestId=99
        //   Files=empty
        //   Note=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please choose at least one image."
        [Fact]
        public async Task UploadAsync_ShouldThrow_WhenNoFiles()
        {
            var act = () => _service.UploadAsync(TechnicianUserId, RequestId, new List<UploadedImagingFile>(), null);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.ImagingCaptureMessage.UploadFilesRequired);
        }

        // unsupported extension
        // OZ-IMG-07 UploadImagingResult UTC031
        // [UTC031] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "tech-user"
        //   Imaging request 99 is Pending
        // Input: ImagingRequestId=99
        //   Files=report.pdf (PDF, 1 byte)
        //   Note=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "report.pdf is not a supported image. Use .png, .jpg, .jpeg or .dcm."
        [Fact]
        public async Task UploadAsync_ShouldThrow_WhenFileTypeInvalid()
        {
            var act = () => _service.UploadAsync(TechnicianUserId, RequestId,
                new List<UploadedImagingFile> { new("report.pdf", "application/pdf", new byte[] { 1 }) }, null);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(string.Format(ErrorConstants.ImagingCaptureMessage.UploadFileTypeInvalid, "report.pdf"));
        }

        // empty file bytes
        // OZ-IMG-07 UploadImagingResult UTC032
        // [UTC032] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "tech-user"
        //   Imaging request 99 is Pending
        // Input: ImagingRequestId=99
        //   Files=pano.png (PNG, 0 bytes)
        //   Note=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "pano.png is empty."
        [Fact]
        public async Task UploadAsync_ShouldThrow_WhenFileEmpty()
        {
            var act = () => _service.UploadAsync(TechnicianUserId, RequestId,
                new List<UploadedImagingFile> { Png(data: Array.Empty<byte>()) }, null);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(string.Format(ErrorConstants.ImagingCaptureMessage.UploadFileEmpty, "pano.png"));
        }
    }
}
