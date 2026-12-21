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
    [Trait("Tab", "OZ-IMG-01")]
    public class CreateImagingRequestTests : ImagingRequestTestBase
    {
        // OZ-IMG-01 CreateImagingRequest UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 10
        // Input: ExaminationId=10
        //   ImagingType=" panoramic "
        //   TargetArea=" Tooth 36 "
        //   ClinicalIndication=" Check root "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateAsync_ShouldSavePendingRequest_AndNotifyActiveTechnicians()
        {
            var doctor = new StaffProfile { Id = 5, UserId = DoctorUserId, FullName = "Dr An" };
            var examination = ExaminationInProgress();
            ImagingRequest? saved = null;

            _staffRepository.Setup(r => r.GetByUserIdAsync(DoctorUserId)).ReturnsAsync(doctor);
            _imagingRequestRepository
                .Setup(r => r.GetExaminationAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(examination);
            _imagingRequestRepository
                .Setup(r => r.AddAsync(It.IsAny<ImagingRequest>(), It.IsAny<CancellationToken>()))
                .Callback<ImagingRequest, CancellationToken>((request, _) =>
                {
                    request.Id = 99;
                    saved = request;
                })
                .Returns(Task.CompletedTask);

            var result = await _service.CreateAsync(DoctorUserId, ExaminationId, new CreateImagingRequest
            {
                ImagingType = " panoramic ",
                TargetArea = " Tooth 36 ",
                ClinicalIndication = " Check root "
            });

            result.Id.Should().Be(99);
            result.ExaminationId.Should().Be(ExaminationId);
            result.PatientId.Should().Be(examination.PatientId);
            result.ImagingType.Should().Be(ImagingRequestConstants.Panoramic);
            result.TargetArea.Should().Be("Tooth 36");
            result.ClinicalIndication.Should().Be("Check root");
            result.RequestStatus.Should().Be(ImagingRequestConstants.Pending);

            saved.Should().NotBeNull();
            saved!.RequestedByDoctorId.Should().Be(doctor.Id);
            saved.RequestStatus.Should().Be(ImagingRequestConstants.Pending);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(
                It.Is<IReadOnlyCollection<string>>(r => r.Contains(RoleConstants.DentalImagingTechnicianRole)),
                It.Is<NotificationContent>(c => c.Message == "Có chỉ định chụp Panoramic mới vừa được gửi." && !c.Message.Contains("Lan Nguyen") && c.ReferenceId == "99"),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // OZ-IMG-01 CreateImagingRequest UTC002, UTC003, UTC004, UTC005, UTC006, UTC007
        // [UTC002] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 10
        // Input: ExaminationId=10
        //   ImagingType=null
        //   TargetArea="Tooth 36"
        //   ClinicalIndication="Pain"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter imaging type."
        // [UTC003] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 10
        // Input: ExaminationId=10
        //   ImagingType="   "
        //   TargetArea="Tooth 36"
        //   ClinicalIndication="Pain"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter imaging type."
        // [UTC004] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 10
        // Input: ExaminationId=10
        //   ImagingType="Panoramic"
        //   TargetArea=null
        //   ClinicalIndication="Pain"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter target area."
        // [UTC005] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 10
        // Input: ExaminationId=10
        //   ImagingType="Panoramic"
        //   TargetArea=" "
        //   ClinicalIndication="Pain"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter target area."
        // [UTC006] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 10
        // Input: ExaminationId=10
        //   ImagingType="Panoramic"
        //   TargetArea="Tooth 36"
        //   ClinicalIndication=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter clinical indication."
        // [UTC007] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 10
        // Input: ExaminationId=10
        //   ImagingType="Panoramic"
        //   TargetArea="Tooth 36"
        //   ClinicalIndication="  "
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter clinical indication."
        [Theory]
        // UTC002
        [InlineData(null, "Tooth 36", "Pain", "Please enter imaging type.")]
        // UTC003
        [InlineData("   ", "Tooth 36", "Pain", "Please enter imaging type.")]
        // UTC004
        [InlineData("Panoramic", null, "Pain", "Please enter target area.")]
        // UTC005
        [InlineData("Panoramic", " ", "Pain", "Please enter target area.")]
        // UTC006
        [InlineData("Panoramic", "Tooth 36", null, "Please enter clinical indication.")]
        // UTC007
        [InlineData("Panoramic", "Tooth 36", "  ", "Please enter clinical indication.")]
        public async Task CreateAsync_ShouldRejectMissingFields(string? imagingType, string? targetArea, string? indication, string expectedMessage)
        {
            SetupReadyExamination();

            var act = () => _service.CreateAsync(DoctorUserId, ExaminationId, new CreateImagingRequest
            {
                ImagingType = imagingType,
                TargetArea = targetArea,
                ClinicalIndication = indication
            });

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(expectedMessage);
            _imagingRequestRepository.Verify(
                r => r.AddAsync(It.IsAny<ImagingRequest>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        // OZ-IMG-01 CreateImagingRequest UTC008
        // [UTC008] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 10
        // Input: ExaminationId=10
        //   ImagingType="MRI"
        //   TargetArea="Tooth 36"
        //   ClinicalIndication="Check the root"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Imaging type is invalid. Please check again."
        [Fact]
        public async Task CreateAsync_ShouldRejectImagingTypeOutsideTheAllowedList()
        {
            SetupReadyExamination();

            var act = () => _service.CreateAsync(DoctorUserId, ExaminationId, ValidRequest("MRI"));

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be(ErrorConstants.ImagingRequestMessage.ImagingTypeInvalid);
        }

        // OZ-IMG-01 CreateImagingRequest UTC009, UTC010
        // [UTC009] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Examination 10 is already completed
        // Input: ExaminationId=10
        //   ImagingType="Panoramic"
        //   TargetArea="Tooth 36"
        //   ClinicalIndication="Check the root"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Cannot request imaging because the examination is Completed."
        // [UTC010] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Examination 10 is locked
        // Input: ExaminationId=10
        //   ImagingType="Panoramic"
        //   TargetArea="Tooth 36"
        //   ClinicalIndication="Check the root"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Cannot request imaging because the examination is Locked."
        [Theory]
        // UTC009
        [InlineData("Completed")]
        // UTC010
        [InlineData("Locked")]
        public async Task CreateAsync_ShouldRejectExaminationThatIsNotInProgress(string status)
        {
            var examination = ExaminationInProgress();
            examination.ExaminationStatus = status;
            SetupReadyExamination(examination);

            var act = () => _service.CreateAsync(DoctorUserId, ExaminationId, ValidRequest());

            var error = await act.Should().ThrowAsync<BadRequestException>();
            error.Which.Message.Should().Be($"Cannot request imaging because the examination is {status}.");
        }
    }
}
