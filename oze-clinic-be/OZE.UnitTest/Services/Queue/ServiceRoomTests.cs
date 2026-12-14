using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Queue
{
    // Imaging and minor-surgery entries belong to a room: set when the entry is made or called, and for entries saved
    // without one the board shows the room of the staff's shift (or the clinic's only room of that kind)
    [Trait("Tab", "OZ-Q-ROOM")]
    public class ServiceRoomTests
    {
        private const int TechnicianId = 6;
        private const string TechnicianUserId = "tech-user";
        private const int SurgeonId = 5;
        private const long AppointmentId = 1355;

        private static readonly Room XRayRoom = new() { Id = 4, RoomName = "Phòng chụp chiếu", RoomType = RoomTypeConstants.XRay, Status = RoomConstants.ActiveStatus };
        private static readonly Room SurgeryRoom = new() { Id = 2, RoomName = "Phòng tiểu phẫu", RoomType = RoomTypeConstants.MinorSurgery, Status = RoomConstants.ActiveStatus };
        private static readonly Room ExamRoom = new() { Id = 3, RoomName = "Phòng khám 2", RoomType = RoomTypeConstants.GeneralTreatment, Status = RoomConstants.ActiveStatus };

        private readonly Mock<IQueueRepository> _repo = new();
        private readonly QueueService _service;

        public ServiceRoomTests()
        {
            _service = new QueueService(_repo.Object, new Mock<IRoomRepository>().Object, new Mock<ILogger<QueueService>>().Object);
            _repo.Setup(r => r.AddWithNextNumberAsync(It.IsAny<QueueEntry>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((QueueEntry e, DateOnly _, CancellationToken _) => e);
            _repo.Setup(r => r.GetOnlyRoomOfTypeAsync(RoomTypeConstants.XRay, It.IsAny<CancellationToken>())).ReturnsAsync(XRayRoom);
            _repo.Setup(r => r.GetOnlyRoomOfTypeAsync(RoomTypeConstants.MinorSurgery, It.IsAny<CancellationToken>())).ReturnsAsync(SurgeryRoom);
        }

        private static QueueEntry ImagingEntry(long id, string status, int? staffId) => new()
        {
            Id = id,
            AppointmentId = AppointmentId,
            QueueType = QueueConstants.ImagingType,
            AssignedStaffId = staffId,
            Status = status,
            QueueNumber = 2,
            CreatedAt = DateTimeOffset.Now,
            Appointment = new Appointment { Id = AppointmentId, PatientId = 3, Patient = new Patient { FullName = "TEST Lưu Thị Hà" } }
        };

        // UTCID01 (N): a film ordered by the doctor waits in the clinic's X-ray room
        [Fact]
        public async Task EnqueueAsync_ShouldPutAnImagingEntryInTheXRayRoom()
        {
            var entry = await _service.EnqueueAsync(AppointmentId, QueueConstants.ImagingType);

            entry.RoomId.Should().Be(XRayRoom.Id);
        }

        // UTCID02 (N): a patient sent to minor surgery waits in the room of the surgeon's shift
        [Fact]
        public async Task EnqueueAsync_ShouldPutAMinorSurgeryEntryInTheSurgeonsShiftRoom_WhenNoRoomIsGiven()
        {
            var otherSurgeryRoom = new Room { Id = 8, RoomName = "Phòng tiểu phẫu 2", RoomType = RoomTypeConstants.MinorSurgery, Status = RoomConstants.ActiveStatus };
            _repo.Setup(r => r.GetShiftRoomAsync(SurgeonId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(otherSurgeryRoom);

            var entry = await _service.EnqueueAsync(AppointmentId, QueueConstants.MinorSurgeryType, assignedStaffId: SurgeonId);

            entry.RoomId.Should().Be(otherSurgeryRoom.Id);
        }

        // UTCID03 (N): the room given by the caller is kept
        [Fact]
        public async Task EnqueueAsync_ShouldKeepTheRoomGiven()
        {
            var entry = await _service.EnqueueAsync(AppointmentId, QueueConstants.MinorSurgeryType, roomId: 2, assignedStaffId: SurgeonId);

            entry.RoomId.Should().Be(2);
            _repo.Verify(r => r.GetShiftRoomAsync(It.IsAny<int>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID04 (B): the examination queue is never given a room on its own (the doctor's room comes from the caller)
        [Fact]
        public async Task EnqueueAsync_ShouldLeaveAnExaminationEntryWithoutRoom_WhenNoneIsGiven()
        {
            var entry = await _service.EnqueueAsync(AppointmentId, QueueConstants.ExaminationType, assignedStaffId: 4);

            entry.RoomId.Should().BeNull();
        }

        // UTCID05 (N): the technician calls the patient into the room of their shift
        [Fact]
        public async Task CallAppointmentAsync_ShouldCallIntoTheTechniciansShiftRoom()
        {
            var entry = ImagingEntry(1037, QueueConstants.Waiting, null);
            _repo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ImagingType, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(new List<QueueEntry> { entry });
            _repo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ImagingType, null, TechnicianId, It.IsAny<CancellationToken>())).ReturnsAsync(new List<QueueEntry>());
            _repo.Setup(r => r.GetStaffProfileIdByUserIdAsync(TechnicianUserId, It.IsAny<CancellationToken>())).ReturnsAsync(TechnicianId);
            _repo.Setup(r => r.GetShiftRoomAsync(TechnicianId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(XRayRoom);
            _repo.Setup(r => r.TryMarkCalledAsync(1037, XRayRoom.Id, TechnicianId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var called = await _service.CallAppointmentAsync(AppointmentId, QueueConstants.ImagingType, TechnicianUserId);

            called.Should().ContainSingle().Which.RoomId.Should().Be(XRayRoom.Id);
            _repo.Verify(r => r.TryMarkCalledAsync(1037, XRayRoom.Id, TechnicianId, It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID06 (N): an imaging entry saved without a room shows the room of its technician's shift, with its name
        [Fact]
        public async Task GetQueueEntriesAsync_ShouldShowTheShiftRoom_WhenAnImagingEntryHasNoRoom()
        {
            var shiftRoom = new Room { Id = 9, RoomName = "Phòng chụp chiếu 2", RoomType = RoomTypeConstants.XRay, Status = RoomConstants.ActiveStatus };
            _repo.Setup(r => r.GetShiftRoomAsync(TechnicianId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(shiftRoom);
            _repo.Setup(r => r.GetActiveEntriesAsync(null, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(new List<QueueEntry>
            {
                ImagingEntry(1039, QueueConstants.Attended, TechnicianId),
                ImagingEntry(1037, QueueConstants.Waiting, null)
            });

            var result = await _service.GetQueueEntriesAsync(includePatientDetails: true);

            result.Single(x => x.Id == 1039).Should().Match<OZE.Common.Models.QueueEntryResponse>(x => x.RoomId == 9 && x.RoomName == "Phòng chụp chiếu 2");
            // Nobody called yet: the clinic's only X-ray room
            result.Single(x => x.Id == 1037).Should().Match<OZE.Common.Models.QueueEntryResponse>(x => x.RoomId == XRayRoom.Id && x.RoomName == XRayRoom.RoomName);
        }

        // UTCID07 (B): a technician whose shift is in another kind of room does not move the entry there
        [Fact]
        public async Task GetQueueEntriesAsync_ShouldIgnoreAShiftRoomOfAnotherKind()
        {
            _repo.Setup(r => r.GetShiftRoomAsync(TechnicianId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(ExamRoom);
            _repo.Setup(r => r.GetActiveEntriesAsync(null, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(new List<QueueEntry>
            {
                ImagingEntry(1039, QueueConstants.Attended, TechnicianId)
            });

            var result = await _service.GetQueueEntriesAsync(includePatientDetails: true);

            result.Single().RoomId.Should().Be(XRayRoom.Id);
        }
    }
}
