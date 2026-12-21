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

namespace OZE.UnitTest.Services.Examinations
{
    // Shared setup for calling and skipping a queue number
    public abstract class QueueEntryTestBase
    {
        protected const long EntryId = 30;
        protected const string DoctorUserId = "doctor-user-1";
        protected const int DoctorId = 10;
        protected readonly Mock<IQueueRepository> _queueRepo = new();
        protected readonly Mock<IRoomRepository> _roomRepo = new();
        protected readonly QueueService _service;

        protected QueueEntryTestBase()
        {
            _roomRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) => new Room { Id = id, RoomName = "Room", SlotCount = 2, Status = RoomConstants.ActiveStatus });
            _roomRepo.Setup(r => r.CountOccupiedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);
            _service = new QueueService(_queueRepo.Object, _roomRepo.Object, new Mock<ILogger<QueueService>>().Object);
            _queueRepo.Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId, It.IsAny<CancellationToken>())).ReturnsAsync(DoctorId);
            _queueRepo.Setup(r => r.TryMarkCalledAsync(EntryId, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _queueRepo.Setup(r => r.TryMoveBackAsync(EntryId, It.IsAny<bool>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        }

        protected QueueEntry Entry(string status, int assignedTo = DoctorId, DateTimeOffset? createdAt = null)
        {
            var entry = new QueueEntry
            {
                Id = EntryId,
                AppointmentId = 300,
                QueueType = QueueConstants.ExaminationType,
                AssignedStaffId = assignedTo,
                Status = status,
                QueueNumber = 5,
                CreatedAt = createdAt ?? DateTimeOffset.Now,
                Appointment = new Appointment { Id = 300, Patient = new Patient { FullName = "Nguyen Van An", PatientCode = "BN300" } }
            };
            _queueRepo.Setup(r => r.GetByIdAsync(EntryId, It.IsAny<CancellationToken>())).ReturnsAsync(entry);
            return entry;
        }
    }

    // Shared setup for the examination screen: the examining doctor and an open examination
    public abstract class ExaminationWorkTestBase : ExaminationFollowUpTestBase
    {
        protected readonly Examination _exam;

        protected ExaminationWorkTestBase()
        {
            _exam = CreateTestExamination();
            _examinationRepoMock.Setup(r => r.GetForWorkAsync(ExaminationId, It.IsAny<CancellationToken>())).ReturnsAsync(_exam);
            _examinationRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.SlotDurationMinutes)).ReturnsAsync("30");
        }
    }

    // GetExamination
    [Trait("Tab", "OZ-EXAM-01")]
    public class GetExaminationTests : ExaminationWorkTestBase
    {
        // the examining doctor opens the examination
        // OZ-EXAM-01 GetExamination UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        // Input: ExaminationId=200
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetAsync_ShouldReturnExamination_ForExaminingDoctor()
        {
            var result = await _service.GetAsync(DoctorUserId, ExaminationId);

            result.Should().NotBeNull();
        }

        // the examination does not exist
        // OZ-EXAM-01 GetExamination UTC002
        // [UTC002] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Examination 999 does not exist
        // Input: ExaminationId=999
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Examination not found"
        [Fact]
        public async Task GetAsync_ShouldThrow_WhenExaminationNotFound()
        {
            var act = () => _service.GetAsync(DoctorUserId, 999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
        }

        // another doctor's examination
        // OZ-EXAM-01 GetExamination UTC003
        // [UTC003] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Examination 200 belongs to another doctor
        // Input: ExaminationId=200
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "You can only work on the examinations you are performing"
        [Fact]
        public async Task GetAsync_ShouldThrow_WhenNotExaminingDoctor()
        {
            _exam.DoctorId = 99;

            var act = () => _service.GetAsync(DoctorUserId, ExaminationId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.NotExaminingDoctor);
        }
    }

    // UpdateExamContent
    [Trait("Tab", "OZ-EXAM-02")]
    public class UpdateExamContentTests : ExaminationWorkTestBase
    {
        // the reason for the visit and the notes are saved, trimmed
        // OZ-EXAM-02 UpdateExamContent UTC004
        // [UTC004] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        // Input: ExaminationId=200
        //   ChiefComplaint=" Dau rang "
        //   ClinicalNotes=" Sau rang 36 "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateContentAsync_ShouldSaveTrimmedText()
        {
            await _service.UpdateContentAsync(DoctorUserId, ExaminationId,
                new UpdateExaminationContentRequest { ChiefComplaint = " Dau rang ", ClinicalNotes = " Sau rang 36 " });

            _exam.ChiefComplaint.Should().Be("Dau rang");
            _exam.ClinicalNotes.Should().Be("Sau rang 36");
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // blank text clears the field
        // OZ-EXAM-02 UpdateExamContent UTC005
        // [UTC005] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Its clinical notes are "Cu"
        // Input: ExaminationId=200
        //   ChiefComplaint="Dau"
        //   ClinicalNotes="   "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateContentAsync_ShouldClearField_WhenBlank()
        {
            _exam.ClinicalNotes = "Cu";

            await _service.UpdateContentAsync(DoctorUserId, ExaminationId, new UpdateExaminationContentRequest { ChiefComplaint = "Dau", ClinicalNotes = "   " });

            _exam.ClinicalNotes.Should().BeNull();
        }

        // one character over the limit of the reason for the visit
        // OZ-EXAM-02 UpdateExamContent UTC006
        // [UTC006] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        // Input: ExaminationId=200
        //   ChiefComplaint=501 characters
        //   ClinicalNotes=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The reason for the visit is too long"
        [Fact]
        public async Task UpdateContentAsync_ShouldThrow_WhenChiefComplaintTooLong()
        {
            var act = () => _service.UpdateContentAsync(DoctorUserId, ExaminationId,
                new UpdateExaminationContentRequest { ChiefComplaint = new string('a', ExaminationConstants.ChiefComplaintMaxLength + 1) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ChiefComplaintTooLong);
        }

        // clinical notes over the limit
        // OZ-EXAM-02 UpdateExamContent UTC007
        // [UTC007] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        // Input: ExaminationId=200
        //   ChiefComplaint=null
        //   ClinicalNotes=2001 characters
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The clinical notes are too long"
        [Fact]
        public async Task UpdateContentAsync_ShouldThrow_WhenClinicalNotesTooLong()
        {
            var act = () => _service.UpdateContentAsync(DoctorUserId, ExaminationId,
                new UpdateExaminationContentRequest { ClinicalNotes = new string('a', ExaminationConstants.ClinicalNotesMaxLength + 1) });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ClinicalNotesTooLong);
        }

        // a locked examination is changed only by an addendum
        // OZ-EXAM-02 UpdateExamContent UTC008
        // [UTC008] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Examination 200 is locked
        // Input: ExaminationId=200
        //   ChiefComplaint="Dau"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This examination is already completed and locked, it can no longer be edited"
        [Fact]
        public async Task UpdateContentAsync_ShouldThrow_WhenLocked()
        {
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.UpdateContentAsync(DoctorUserId, ExaminationId, new UpdateExaminationContentRequest { ChiefComplaint = "Dau" });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }
    }

    // AddExamService
    [Trait("Tab", "OZ-EXAM-03")]
    public class AddExamServiceTests : ExaminationWorkTestBase
    {
        private static Service Scaling(string? roomType = null) => new()
        {
            Id = 4, ServiceName = "Cao voi", ReferencePrice = 300000, EstimatedMinutes = 30, IsActive = true, RequiredRoomType = roomType
        };

        // a service is added with its price and time copied from the catalog
        // OZ-EXAM-03 AddExamService UTC009
        // [UTC009] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Service 4 is active
        // Input: ExaminationId=200
        //   ServiceId=4
        //   VariantId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task AddServiceAsync_ShouldAddServiceWithPriceSnapshot()
        {
            _examinationRepoMock.Setup(r => r.GetServiceAsync(4, It.IsAny<CancellationToken>())).ReturnsAsync(Scaling());

            var result = await _service.AddServiceAsync(DoctorUserId, ExaminationId, new SaveExaminationServiceRequest { ServiceId = 4 });

            result.Should().ContainSingle();
            _exam.Appointment.ServiceItems.Single().PriceAtBooking.Should().Be(300000);
            _exam.Appointment.ServiceItems.Single().DurationMinutes.Should().Be(30);
        }

        // the same service twice
        // OZ-EXAM-03 AddExamService UTC010
        // [UTC010] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Service 4 is already added
        // Input: ExaminationId=200
        //   ServiceId=4
        //   VariantId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This service is already in the appointment"
        [Fact]
        public async Task AddServiceAsync_ShouldThrow_WhenServiceAlreadyAdded()
        {
            var service = Scaling();
            _examinationRepoMock.Setup(r => r.GetServiceAsync(4, It.IsAny<CancellationToken>())).ReturnsAsync(service);
            _exam.Appointment.ServiceItems.Add(new AppointmentServiceItem { ServiceId = 4, Service = service });

            var act = () => _service.AddServiceAsync(DoctorUserId, ExaminationId, new SaveExaminationServiceRequest { ServiceId = 4 });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ServiceAlreadyAdded);
        }

        // a service that needs a different kind of room
        // OZ-EXAM-03 AddExamService UTC011
        // [UTC011] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Service 4 needs a different room type
        // Input: ExaminationId=200
        //   ServiceId=4
        //   VariantId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "These services need different rooms and cannot be booked in one appointment"
        [Fact]
        public async Task AddServiceAsync_ShouldThrow_WhenServiceNeedsDifferentRoom()
        {
            _exam.Appointment.ServiceItems.Add(new AppointmentServiceItem { ServiceId = 1, Service = new Service { Id = 1, RequiredRoomType = RoomTypeConstants.GeneralTreatment } });
            _examinationRepoMock.Setup(r => r.GetServiceAsync(4, It.IsAny<CancellationToken>())).ReturnsAsync(Scaling(RoomTypeConstants.MinorSurgery));

            var act = () => _service.AddServiceAsync(DoctorUserId, ExaminationId, new SaveExaminationServiceRequest { ServiceId = 4 });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ServicesNeedDifferentRooms);
        }

        // a service that is turned off
        // OZ-EXAM-03 AddExamService UTC012
        // [UTC012] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Service 4 is inactive
        // Input: ExaminationId=200
        //   ServiceId=4
        //   VariantId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This service is not available for booking"
        [Fact]
        public async Task AddServiceAsync_ShouldThrow_WhenServiceInactive()
        {
            var service = Scaling();
            service.IsActive = false;
            _examinationRepoMock.Setup(r => r.GetServiceAsync(4, It.IsAny<CancellationToken>())).ReturnsAsync(service);

            var act = () => _service.AddServiceAsync(DoctorUserId, ExaminationId, new SaveExaminationServiceRequest { ServiceId = 4 });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ServiceInactive);
        }

        // a locked examination
        // OZ-EXAM-03 AddExamService UTC013
        // [UTC013] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   Examination 200 is locked
        // Input: ExaminationId=200
        //   ServiceId=4
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This examination is already completed and locked, it can no longer be edited"
        [Fact]
        public async Task AddServiceAsync_ShouldThrow_WhenLocked()
        {
            _exam.ExaminationStatus = ExaminationConstants.Locked;

            var act = () => _service.AddServiceAsync(DoctorUserId, ExaminationId, new SaveExaminationServiceRequest { ServiceId = 4 });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.AlreadyLocked);
        }
    }
}
