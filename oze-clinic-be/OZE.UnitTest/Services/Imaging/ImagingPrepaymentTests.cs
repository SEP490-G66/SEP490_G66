using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.UnitTest.Services.Imaging
{
    // An order with a price waits for the patient to pay at the desk before it reaches the technicians
    [Trait("Tab", "OZ-IMG-01")]
    public class ImagingPrepaymentTests : ImagingRequestTestBase
    {
        private readonly Mock<ICashierService> _cashier = new();
        private readonly Mock<IQueueService> _queue = new();
        private readonly ImagingRequestService _prepaid;

        public ImagingPrepaymentTests()
        {
            _prepaid = new ImagingRequestService(_imagingRequestRepository.Object, _staffRepository.Object,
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
        public async Task CreateAsync_ShouldWaitForPayment_AndPutTheChargeOnTheVisit()
        {
            var examination = ExaminationInProgress();
            examination.AppointmentId = 500;
            examination.Appointment = new Appointment { Id = 500, Status = AppointmentConstants.InServiceStatus };
            SetupReadyExamination(examination);
            CaptureSaved();

            var result = await _prepaid.CreateAsync(DoctorUserId, ExaminationId, ValidRequest());

            result.RequestStatus.Should().Be(ImagingRequestConstants.AwaitingPayment);
            _cashier.Verify(c => c.AddImagingChargeAsync(99, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _cashier.Verify(c => c.NotifyPatientAtDeskAsync(examination.PatientId, It.IsAny<CancellationToken>()), Times.Once);
            // Not in the imaging queue and the technicians are not told yet
            _queue.Verify(q => q.EnqueueAsync(It.IsAny<long>(), QueueConstants.ImagingType, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            _notificationsMock.Verify(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<NotificationContent>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            // The doctor is free for the next patient
            examination.Appointment.Status.Should().Be(AppointmentConstants.CheckedInStatus);
        }

        [Fact]
        public async Task CancelAsync_ShouldTakeTheChargeOff_WhenNotPaidYet()
        {
            var request = PendingRequest();
            request.RequestStatus = ImagingRequestConstants.AwaitingPayment;
            SetupPendingRequest(request);

            await _prepaid.CancelAsync(DoctorUserId, 99, new CancelImagingRequest { CancelReason = "Doi y" });

            request.RequestStatus.Should().Be(ImagingRequestConstants.Cancelled);
            _cashier.Verify(c => c.RemoveImagingChargeAsync(99, It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
