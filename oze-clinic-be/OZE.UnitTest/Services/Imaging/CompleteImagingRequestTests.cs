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
    // OZ-IMG-06 CompleteImagingRequest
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

        // UTCID01 (N): the film is done (imaging entry COMPLETED), the doctor is told and the PAUSED examination entry is
        // WAITING again, keeping the priority of the appointment (no jump to High)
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

        // UTCID02 (N): another film of the visit is still waiting, the patient stays in the imaging queue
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

        // UTCID06 (N): the last of two films is done: both entries of the imaging queue are closed, so the patient
        // no longer shows "at imaging" and the doctor can call them back
        [Fact]
        public async Task CompleteAsync_ShouldCloseEveryImagingEntry_WhenLastRequestOfVisit()
        {
            _imagingRequestRepository.Setup(r => r.GetByExaminationIdAsync(ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ImagingRequest> { _request, new() { Id = 100, ExaminationId = ExaminationId, RequestStatus = ImagingRequestConstants.Completed } });
            _queueService.SetupSequence(q => q.UpdateStatusAsync(7, QueueConstants.ImagingType, QueueConstants.Completed, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueueEntry { Id = 2 })
                .ReturnsAsync(new QueueEntry { Id = 1 })
                .ReturnsAsync((QueueEntry?)null);

            await _fullService.CompleteAsync(99);

            _queueService.Verify(q => q.UpdateStatusAsync(7, QueueConstants.ImagingType, QueueConstants.Completed, It.IsAny<CancellationToken>()), Times.Exactly(3));
            _queueService.Verify(q => q.UpdateStatusAsync(7, QueueConstants.ExaminationType, QueueConstants.Waiting, It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID03 (B): a patient already taken back by the doctor is left as is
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

        // UTCID03b (N): the appointment stays IN_SERVICE while the patient is at imaging; the PAUSED examination is WAITING again
        [Fact]
        public async Task CompleteAsync_ShouldRequeueWithOwnPriority_WhenInServicePatientWaitsInExamQueue()
        {
            _appointment.Status = AppointmentConstants.InServiceStatus;

            await _fullService.CompleteAsync(99);

            _appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);
            _appointment.Priority.Should().Be(PriorityConstants.Normal);
            _queueService.Verify(q => q.UpdateStatusAsync(7, QueueConstants.ExaminationType, QueueConstants.Waiting, It.IsAny<CancellationToken>()), Times.Once);
            _queueService.Verify(q => q.UpdatePriorityAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID04 (A): the request does not exist
        [Fact]
        public async Task CompleteAsync_ShouldThrow_WhenRequestNotFound()
        {
            var act = () => _fullService.CompleteAsync(404);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ImagingRequestMessage.RequestNotFound);
        }

        // UTCID05 (A): a cancelled request cannot be completed
        [Fact]
        public async Task CompleteAsync_ShouldThrow_WhenRequestNotOpen()
        {
            _request.RequestStatus = ImagingRequestConstants.Cancelled;

            var act = () => _fullService.CompleteAsync(99);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message
                .Should().Be("Cannot complete imaging request because the imaging request is Cancelled.");
        }
    }
}
