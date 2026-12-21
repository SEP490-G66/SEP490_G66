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
    // "Gọi vào chụp" while another patient waits ahead in the imaging queue
    [Trait("Tab", "OZ-IMG-04")]
    public class CallImagingPatientOrderTests
    {
        private const string TechnicianUserId = "technician-user";
        private readonly Mock<IImagingRequestRepository> _repository = new();
        private readonly Mock<IQueueService> _queueService = new();
        private readonly ImagingRequestService _service;
        private readonly List<QueueEntryResponse> _entries = new();

        public CallImagingPatientOrderTests()
        {
            _service = new ImagingRequestService(_repository.Object, new Mock<IStaffRepository>().Object, queueService: _queueService.Object);
            _queueService
                .Setup(q => q.GetQueueEntriesAsync(QueueConstants.ImagingType, null, true, It.IsAny<CancellationToken>()))
                .ReturnsAsync(_entries);
            _queueService
                .Setup(q => q.CallAppointmentAsync(It.IsAny<long>(), QueueConstants.ImagingType, TechnicianUserId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>());
        }

        // Request 1 of number 1 and request 2 of number 2, both waiting; the requests are found by id too
        private void TwoWaitingPatients(string firstStatus = QueueConstants.Waiting)
        {
            var first = Request(1, 100);
            var second = Request(2, 200);
            _repository.Setup(r => r.GetQueueAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new List<ImagingRequest> { first, second });
            _repository.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(first);
            _repository.Setup(r => r.GetByIdAsync(2, It.IsAny<CancellationToken>())).ReturnsAsync(second);
            _entries.Add(new QueueEntryResponse { Id = 11, AppointmentId = 100, QueueNumber = 1, Status = firstStatus });
            _entries.Add(new QueueEntryResponse { Id = 12, AppointmentId = 200, QueueNumber = 2, Status = QueueConstants.Waiting });
        }

        private static ImagingRequest Request(long id, long appointmentId) => new()
        {
            Id = id,
            ExaminationId = id,
            ImagingType = ImagingRequestConstants.Panoramic,
            RequestStatus = ImagingRequestConstants.Pending,
            CreatedAt = new DateTimeOffset(2026, 12, 18, 1, 0, 0, TimeSpan.Zero).AddMinutes(id),
            Examination = new Examination
            {
                Id = id,
                AppointmentId = appointmentId,
                PatientId = (int)id,
                Patient = new Patient { Id = (int)id, FullName = "Patient " + id, PatientCode = "BN-0" + id }
            },
            RequestedByDoctor = new StaffProfile { Id = 5, FullName = "Dr An" }
        };

#if !REPORT_TESTS
        // Number 1 waits ahead of number 2: the call is refused so the technician is asked first
        // OZ-IMG-04 CallImagingPatient UTC100
        [Fact]
        public async Task CallPatientAsync_ShouldThrowOutOfOrder_WhenAnotherPatientWaitsAhead()
        {
            TwoWaitingPatients();

            var act = () => _service.CallPatientAsync(2, TechnicianUserId);

            var error = (await act.Should().ThrowAsync<ConflictException>()).Which;
            error.Code.Should().Be(QueueConstants.CallOutOfOrderCode);
            error.Message.Should().Be(string.Format(ErrorConstants.QueueMessage.CalledOutOfOrder, "1", 2));
            _queueService.Verify(q => q.CallAppointmentAsync(It.IsAny<long>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        // The technician confirmed: number 2 is called although number 1 waits ahead
        // OZ-IMG-04 CallImagingPatient UTC101
        [Fact]
        public async Task CallPatientAsync_ShouldCall_WhenForcedOutOfOrder()
        {
            TwoWaitingPatients();

            await _service.CallPatientAsync(2, TechnicianUserId, force: true);

            _queueService.Verify(q => q.CallAppointmentAsync(200, QueueConstants.ImagingType, TechnicianUserId, It.IsAny<CancellationToken>()), Times.Once);
            // Number 1 was passed over: recorded on the entries called
            _queueService.Verify(q => q.MarkCalledAheadAsync(It.IsAny<IReadOnlyCollection<QueueEntry>>(),
                It.Is<IReadOnlyCollection<int>>(n => n.SequenceEqual(new[] { 1 })), It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // Number 1 is already with another technician (called): number 2 is the first one waiting
        // OZ-IMG-04 CallImagingPatient UTC102
        [Fact]
        public async Task CallPatientAsync_ShouldCall_WhenPatientAheadIsAlreadyCalled()
        {
            TwoWaitingPatients(firstStatus: QueueConstants.Called);

            await _service.CallPatientAsync(2, TechnicianUserId);

            _queueService.Verify(q => q.CallAppointmentAsync(200, QueueConstants.ImagingType, TechnicianUserId, It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // The first patient in line is called without a question
        // OZ-IMG-04 CallImagingPatient UTC103
        [Fact]
        public async Task CallPatientAsync_ShouldCall_WhenFirstInLine()
        {
            TwoWaitingPatients();

            await _service.CallPatientAsync(1, TechnicianUserId);

            _queueService.Verify(q => q.CallAppointmentAsync(100, QueueConstants.ImagingType, TechnicianUserId, It.IsAny<CancellationToken>()), Times.Once);
        }
#endif
    }
}
