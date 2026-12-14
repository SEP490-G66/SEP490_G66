using FluentAssertions;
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
    // Two patients with the same service (Panorama): IR-230 of patient 923 (BN900168) and IR-231 of patient 912
    // (BN900157). A DICOM file names its own request (Accession Number) and goes only there.
    public class ImagingDicomRequestMatchTests
    {
        private const string TechnicianUserId = "tech-user";

        private readonly Mock<IImagingRequestRepository> _requests = new();
        private readonly Mock<IImagingCaptureRepository> _captures = new();
        private readonly Mock<IStaffRepository> _staff = new();
        private readonly Mock<IDicomReader> _reader = new();
        private readonly Mock<IImagingFileStore> _files = new();
        private readonly ImagingDicomService _service;

        private static readonly byte[] FileOf230 = { 1, 2, 3 };
        private static readonly byte[] FileOf231 = { 4, 5, 6 };

        public ImagingDicomRequestMatchTests()
        {
            _service = new ImagingDicomService(_requests.Object, _captures.Object, _staff.Object, _reader.Object, _files.Object,
                new Mock<ILogger<ImagingDicomService>>().Object);

            var first = Request(230, 923, "BN900168", "TEST Lưu Thị Hà", new DateOnly(1991, 1, 25), "Toàn hàm");
            var second = Request(231, 912, "BN900157", "TEST Hoàng Đức Minh", new DateOnly(1988, 1, 12), "Hai hàm");
            var all = new[] { first, second };
            _requests
                .Setup(r => r.GetTrackedByIdsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyCollection<long> ids, CancellationToken _) => all.Where(r => ids.Contains(r.Id)).ToList());

            _reader.Setup(r => r.Read(FileOf230)).Returns(Info("IR-230", "BN900168", "TEST Lưu Thị Hà", new DateOnly(1991, 1, 25), "F", "Toàn hàm", "2.25.230"));
            _reader.Setup(r => r.Read(FileOf231)).Returns(Info("IR-231", "BN900157", "TEST Hoàng Đức Minh", new DateOnly(1988, 1, 12), "M", "Hai hàm", "2.25.231"));
            _reader.Setup(r => r.RenderPng(It.IsAny<byte[]>(), It.IsAny<int?>())).Returns(new byte[] { 9 });
            _staff.Setup(r => r.GetByUserIdAsync(TechnicianUserId)).ReturnsAsync(new StaffProfile { Id = 6, UserId = TechnicianUserId });
        }

        private static ImagingRequest Request(long id, int patientId, string code, string name, DateOnly birthDate, string area) => new()
        {
            Id = id,
            ImagingType = ImagingRequestConstants.Panoramic,
            TargetArea = area,
            RequestStatus = ImagingRequestConstants.InProgress,
            ReceivedAt = DateTimeOffset.UtcNow,
            RequiredImageCount = 1,
            Service = new Service { ServiceCode = "PANORAMIC", ServiceName = "Panorama" },
            Examination = new Examination
            {
                PatientId = patientId,
                Patient = new Patient { Id = patientId, PatientCode = code, FullName = name, DateOfBirth = birthDate }
            }
        };

        private static DicomFileInfo Info(string accession, string patientId, string name, DateOnly birthDate, string sex, string area, string sop) => new()
        {
            AccessionNumber = accession,
            PatientId = patientId,
            PatientName = name,
            BirthDate = birthDate,
            BirthDateText = birthDate.ToString("yyyyMMdd"),
            Sex = sex,
            StudyDescription = "PANORAMIC",
            Area = area,
            SopInstanceUid = sop
        };

        [Fact]
        public async Task Inspect_FileOfTheFirstPatient_ForTheSecondPatient_SaysOtherPatientAndWhoseFileItIs()
        {
            var answers = await _service.InspectAsync(912, new List<UploadedImagingFile> { new("IR-230_BN900168_2.dcm", "application/dicom", FileOf230) });

            answers.Should().ContainSingle();
            answers[0].Error.Should().Be(ImagingDicomConstants.ErrorOtherPatient);
            answers[0].Accession.Should().Be("IR-230");
            answers[0].PatientId.Should().Be("BN900168");
            // Nothing of the other patient's request is shown
            answers[0].RequestId.Should().BeNull();
            answers[0].Checks.Should().BeEmpty();
        }

        [Fact]
        public async Task Inspect_EachFileGoesToItsOwnRequest_EvenWithTheSameService()
        {
            var forFirst = await _service.InspectAsync(923, new List<UploadedImagingFile> { new("a.dcm", null, FileOf230) });
            var forSecond = await _service.InspectAsync(912, new List<UploadedImagingFile> { new("b.dcm", null, FileOf231) });

            forFirst[0].Error.Should().BeNull();
            forFirst[0].RequestId.Should().Be(230);
            forSecond[0].Error.Should().BeNull();
            forSecond[0].RequestId.Should().Be(231);
            forSecond[0].PatientId.Should().Be("BN900157");
        }

        [Fact]
        public async Task Accept_FileOfAnotherRequest_IsRefusedWithBothRequestsNamed_AndNothingIsStored()
        {
            var act = () => _service.AcceptAsync(TechnicianUserId, 231, new UploadedImagingFile("IR-230_BN900168_2.dcm", null, FileOf230));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(string.Format(ErrorConstants.ImagingCaptureMessage.DicomOtherRequest, "IR-230_BN900168_2.dcm", "IR-230", 231));
            _files.Verify(f => f.SaveAsync(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<CancellationToken>()), Times.Never);
            _captures.Verify(c => c.AddResults(It.IsAny<IEnumerable<ImagingResult>>()), Times.Never);
        }

        [Fact]
        public async Task Accept_OwnFile_IsStoredUnderItsRequest()
        {
            ImagingResult? stored = null;
            _captures.Setup(c => c.AddResults(It.IsAny<IEnumerable<ImagingResult>>())).Callback((IEnumerable<ImagingResult> r) => stored = r.Single());

            await _service.AcceptAsync(TechnicianUserId, 231, new UploadedImagingFile("IR-231_BN900157_1.dcm", null, FileOf231));

            stored.Should().NotBeNull();
            stored!.ImagingRequestId.Should().Be(231);
            stored.SopInstanceUid.Should().Be("2.25.231");
            stored.DicomFilePath.Should().Contain("/IR-231/");
        }
    }
}
