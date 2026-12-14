using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.UnitTest.Services.Imaging
{
    // Every film the doctor orders is charged on the visit invoice, paid after the visit: the order reaches the technicians at once
    [Trait("Tab", "OZ-IMG-01")]
    public class ImagingChargeTests : ImagingRequestTestBase
    {
        private readonly Mock<ICashierService> _cashier = new();
        private readonly Mock<IQueueService> _queue = new();
        private readonly ImagingRequestService _charged;

        public ImagingChargeTests()
        {
            _charged = new ImagingRequestService(_imagingRequestRepository.Object, _staffRepository.Object,
                queueService: _queue.Object, notifications: _notificationsMock.Object, cashier: _cashier.Object);
            _imagingRequestRepository
                .Setup(r => r.GetImagingServiceAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Service { Id = 7, ServiceCode = "PANORAMIC", ServiceName = ImagingRequestConstants.Panoramic, ImagingModality = ImagingCaptureConstants.ModalityPanoramic, ReferencePrice = 300000m });
        }

        private ImagingRequest? CaptureSaved()
        {
            ImagingRequest? saved = null;
            _imagingRequestRepository
                .Setup(r => r.AddAsync(It.IsAny<ImagingRequest>(), It.IsAny<CancellationToken>()))
                .Callback<ImagingRequest, CancellationToken>((r, _) => { r.Id = 99; saved = r; })
                .Returns(Task.CompletedTask);
            return saved;
        }

        [Fact]
        public async Task CreateAsync_ShouldPutTheChargeOnTheVisit_AndQueueAtOnce()
        {
            var examination = ExaminationInProgress();
            examination.AppointmentId = 500;
            examination.Appointment = new Appointment { Id = 500, Status = AppointmentConstants.InServiceStatus };
            SetupReadyExamination(examination);
            CaptureSaved();

            var result = await _charged.CreateAsync(DoctorUserId, ExaminationId, ValidRequest());

            result.RequestStatus.Should().Be(ImagingRequestConstants.Pending);
            _cashier.Verify(c => c.AddImagingChargeAsync(99, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            // In the imaging queue and the technicians are told now
            _queue.Verify(q => q.EnqueueAsync(500, QueueConstants.ImagingType, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<NotificationContent>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            // The visit goes on (the appointment stays IN_SERVICE); the doctor is freed through the examination queue
            examination.Appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);
            // The patient is at imaging: the examination entry is PAUSED (hidden from the doctor's queue)
            _queue.Verify(q => q.UpdateStatusAsync(500, QueueConstants.ExaminationType, QueueConstants.Paused, It.IsAny<CancellationToken>()), Times.Once);
            _queue.Verify(q => q.EnqueueAsync(500, QueueConstants.ImagingType, It.IsAny<int?>(), It.IsAny<int?>(), PriorityConstants.Normal, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // A retake after the doctor rejected the films: same order, no new charge, first in the imaging queue
        [Fact]
        public async Task CreateRetakeAsync_ShouldBeFree_AndGoFirstInTheImagingQueue()
        {
            var examination = ExaminationInProgress();
            examination.AppointmentId = 500;
            examination.Appointment = new Appointment { Id = 500, Status = AppointmentConstants.InServiceStatus };
            SetupReadyExamination(examination);
            _imagingRequestRepository
                .Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ImagingRequest { Id = 42, ExaminationId = ExaminationId, RequestedByDoctorId = 5, ImagingType = ImagingRequestConstants.Panoramic, ServiceId = 7, TargetArea = "Toàn hàm", ClinicalIndication = "Đau", RequiredImageCount = 1 });
            ImagingRequest? saved = null;
            _imagingRequestRepository
                .Setup(r => r.AddAsync(It.IsAny<ImagingRequest>(), It.IsAny<CancellationToken>()))
                .Callback<ImagingRequest, CancellationToken>((r, _) => { r.Id = 100; saved = r; })
                .Returns(Task.CompletedTask);

            await _charged.CreateRetakeAsync(DoctorUserId, 42, "Mờ");

            saved!.RetakeOfRequestId.Should().Be(42);
            saved.ServiceId.Should().Be(7);
            _cashier.Verify(c => c.AddImagingChargeAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _queue.Verify(q => q.EnqueueAsync(500, QueueConstants.ImagingType, It.IsAny<int?>(), It.IsAny<int?>(), PriorityConstants.High, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            // Back to the imaging room: the examination is PAUSED again
            _queue.Verify(q => q.UpdateStatusAsync(500, QueueConstants.ExaminationType, QueueConstants.Paused, It.IsAny<CancellationToken>()), Times.Once);
            examination.Appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);
        }

        [Fact]
        public async Task CancelAsync_ShouldTakeTheChargeOff_WhenNotPaidYet()
        {
            var request = PendingRequest();
            SetupPendingRequest(request);
            _imagingRequestRepository
                .Setup(r => r.GetByExaminationIdAsync(request.ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ImagingRequest> { request });

            await _charged.CancelAsync(DoctorUserId, 99, new CancelImagingRequest { CancelReason = "Doi y" });

            request.RequestStatus.Should().Be(ImagingRequestConstants.Cancelled);
            _cashier.Verify(c => c.RemoveImagingChargeAsync(99, It.IsAny<CancellationToken>()), Times.Once);
        }

        // The only order is cancelled: the imaging entry is CANCELLED and the PAUSED examination is WAITING again
        [Fact]
        public async Task CancelAsync_ShouldReturnPausedExamination_WhenLastOrderCancelled()
        {
            var request = PendingRequest();
            var appointmentId = request.Examination!.AppointmentId;
            SetupPendingRequest(request);
            _imagingRequestRepository
                .Setup(r => r.GetByExaminationIdAsync(request.ExaminationId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ImagingRequest> { request });
            _queue.Setup(q => q.GetActiveEntryAsync(appointmentId, QueueConstants.ExaminationType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueueEntry { Id = 3, AppointmentId = appointmentId, QueueType = QueueConstants.ExaminationType, Status = QueueConstants.Paused });

            await _charged.CancelAsync(DoctorUserId, 99, new CancelImagingRequest { CancelReason = "Doi y" });

            _queue.Verify(q => q.UpdateStatusAsync(appointmentId, QueueConstants.ImagingType, QueueConstants.Cancelled, It.IsAny<CancellationToken>()), Times.Once);
            _queue.Verify(q => q.UpdateStatusAsync(appointmentId, QueueConstants.ExaminationType, QueueConstants.Waiting, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
