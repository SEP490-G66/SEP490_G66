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
    [Trait("Tab", "OZ-IMG-06")]
    public class CompleteImagingRequestTests : ImagingRequestTestBase
    {
        private readonly Mock<IAppointmentRepository> _appointmentRepository = new();
        private readonly Mock<IQueueService> _queueService = new();
        private readonly ImagingRequestService _fullService;
        private readonly ImagingRequest _request = PendingRequest();
        private readonly Appointment _appointment = new() { Id = 7, Status = AppointmentConstants.CheckedInStatus };

        public CompleteImagingRequestTests()
        {
            _fullService = new ImagingRequestService(_imagingRequestRepository.Object, _staffRepository.Object,
                _appointmentRepository.Object, _queueService.Object, _notificationsMock.Object);
            var examination = ExaminationInProgress();
            examination.AppointmentId = 7;
            examination.Appointment = _appointment;
            _imagingRequestRepository.Setup(r => r.GetTrackedByIdAsync(99, It.IsAny<CancellationToken>())).ReturnsAsync(_request);
            _imagingRequestRepository.Setup(r => r.GetExaminationAsync(ExaminationId, It.IsAny<CancellationToken>())).ReturnsAsync(examination);
            _imagingRequestRepository.Setup(r => r.GetByExaminationIdAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ImagingRequest> { _request });
            // The patient is at imaging: the examination entry is PAUSED (hidden from the doctor's queue)
            _queueService.Setup(q => q.GetActiveEntryAsync(7, QueueConstants.ExaminationType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueueEntry { Id = 3, AppointmentId = 7, QueueType = QueueConstants.ExaminationType, Status = QueueConstants.Paused });
        }

        // the film is done (imaging entry COMPLETED), the doctor is told and the PAUSED examination entry is
        // WAITING again, keeping the priority of the appointment (no jump to High)
        // OZ-IMG-06 CompleteImagingRequest UTC025
        // [UTC025] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as an imaging technician
        //   Imaging request 99 is Pending
        //   No other request of this visit is open
        //   Appointment 7 is checked in
        // Input: ImagingRequestId=99
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CompleteAsync_ShouldCompleteAndReturnPatientToDoctor()
        {
            var result = await _fullService.CompleteAsync(99);

            result.RequestStatus.Should().Be(ImagingRequestConstants.Completed);
            result.PatientId.Should().Be(3);
            _appointment.Priority.Should().Be(PriorityConstants.Normal);
            _notificationsMock.Verify(n => n.NotifyStaffAsync(5, It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Once);
            _queueService.Verify(q => q.UpdateStatusAsync(7, QueueConstants.ImagingType, QueueConstants.Completed, It.IsAny<CancellationToken>()), Times.Once);
            _queueService.Verify(q => q.UpdateStatusAsync(7, QueueConstants.ExaminationType, QueueConstants.Waiting, It.IsAny<CancellationToken>()), Times.Once);
            _queueService.Verify(q => q.UpdatePriorityAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            _appointmentRepository.Verify(r => r.UpdateAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // another film of the visit is still waiting, the patient stays in the imaging queue
        // OZ-IMG-06 CompleteImagingRequest UTC026
        // [UTC026] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as an imaging technician
        //   Imaging request 99 is Pending
        //   Imaging request 100 of the same examination is still Pending
        // Input: ImagingRequestId=99
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CompleteAsync_ShouldKeepImagingQueue_WhenAnotherRequestOpen()
        {
            _imagingRequestRepository.Setup(r => r.GetByExaminationIdAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ImagingRequest> { _request, new() { Id = 100, ExaminationId = ExaminationId, RequestStatus = ImagingRequestConstants.Pending } });

            await _fullService.CompleteAsync(99);

            _queueService.Verify(q => q.UpdateStatusAsync(7, QueueConstants.ImagingType, QueueConstants.Completed, It.IsAny<CancellationToken>()), Times.Never);
            // Still PAUSED: the patient returns to the doctor only once every film is done
            _queueService.Verify(q => q.UpdateStatusAsync(7, QueueConstants.ExaminationType, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // a patient already taken back by the doctor is left as is
        // OZ-IMG-06 CompleteImagingRequest UTC027
        // [UTC027] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as an imaging technician
        //   Imaging request 99 is Pending
        //   The doctor already called the patient back
        // Input: ImagingRequestId=99
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CompleteAsync_ShouldNotRequeue_WhenPatientNotWaiting()
        {
            _appointment.Status = AppointmentConstants.InServiceStatus;
            _queueService.Setup(q => q.GetActiveEntryAsync(7, QueueConstants.ExaminationType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueueEntry { Id = 3, AppointmentId = 7, QueueType = QueueConstants.ExaminationType, Status = QueueConstants.InProgress });

            await _fullService.CompleteAsync(99);

            _appointment.Priority.Should().Be(PriorityConstants.Normal);
            _queueService.Verify(q => q.UpdateStatusAsync(7, QueueConstants.ExaminationType, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // the request does not exist
        // OZ-IMG-06 CompleteImagingRequest UTC028
        // [UTC028] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as an imaging technician
        //   Imaging request 404 does not exist
        // Input: ImagingRequestId=404
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Imaging request not found."
        [Fact]
        public async Task CompleteAsync_ShouldThrow_WhenRequestNotFound()
        {
            var act = () => _fullService.CompleteAsync(404);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ImagingRequestMessage.RequestNotFound);
        }
    }
}
