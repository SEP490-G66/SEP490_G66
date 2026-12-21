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

namespace OZE.UnitTest.Services.Appointments
{
    // ReassignDoctor
    [Trait("Tab", "OZ-APPT-17")]
    public class ReassignDoctorTests : AppointmentActionTestBase
    {
        private const int NewDoctorId = 9;

        public ReassignDoctorTests()
        {
            var room = new Room { Id = 2, RoomName = "Phong kham 2", RoomType = RoomTypeConstants.GeneralTreatment };
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Today, Today, NewDoctorId)).ReturnsAsync(new List<StaffSchedule>
            {
                new() { Id = 2, StaffProfileId = NewDoctorId, ScheduleDate = Today, ShiftStart = TimeOnly.MinValue, ShiftEnd = TimeOnly.MaxValue,
                    Room = room, RoomId = room.Id, StaffProfile = new StaffProfile { Id = NewDoctorId, FullName = "BS. Tran Van C" } }
            });
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Today, Today, 11)).ReturnsAsync(new List<StaffSchedule>());
            _appointmentRepoMock.Setup(r => r.HasEndedShiftAsync(11, Today)).ReturnsAsync(false);
        }

        private static ReassignDoctorRequest To(int doctorId) => new() { DoctorId = doctorId, Reason = "Bac si ban dau co viec dot xuat" };

        // a waiting patient moves to another doctor who has a shift now, into that doctor's room
        // OZ-APPT-17 ReassignDoctor UTC071
        // [UTC071] Type: Normal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CHECKED_IN, not examined
        //   Doctor 9 has a shift today
        // Input: Id=500
        //   DoctorId=9
        //   Reason="Bac si ban dau co viec dot xuat"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task ReassignDoctorAsync_ShouldMovePatientToNewDoctorRoom()
        {
            var appointment = Existing(AppointmentConstants.CheckedInStatus, Today);

            var result = await _service.ReassignDoctorAsync(Id, To(NewDoctorId));

            appointment.DoctorId.Should().Be(NewDoctorId);
            result.DoctorName.Should().Be("BS. Tran Van C");
            result.RoomName.Should().Be("Phong kham 2");
        }

        // only a patient who is checked in and waiting
        // OZ-APPT-17 ReassignDoctor UTC072
        // [UTC072] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CONFIRMED, not checked in
        //   Doctor 9 has a shift today
        // Input: Id=500
        //   DoctorId=9
        //   Reason="Bac si ban dau co viec dot xuat"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only a patient who is checked in and waiting can be moved to another doctor"
        [Fact]
        public async Task ReassignDoctorAsync_ShouldThrow_WhenNotWaiting()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today);

            var act = () => _service.ReassignDoctorAsync(Id, To(NewDoctorId));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ReassignOnlyWaiting);
        }

        // a patient already seen stays with that doctor
        // OZ-APPT-17 ReassignDoctor UTC073
        // [UTC073] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CHECKED_IN, examination started
        //   Doctor 9 has a shift today
        // Input: Id=500
        //   DoctorId=9
        //   Reason="Bac si ban dau co viec dot xuat"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This patient was already seen by the doctor and stays with that doctor"
        [Fact]
        public async Task ReassignDoctorAsync_ShouldThrow_WhenAlreadyExamined()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today, examination: new Examination { Id = 50 });

            var act = () => _service.ReassignDoctorAsync(Id, To(NewDoctorId));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ReassignAlreadyExamined);
        }

        // moving to the same doctor
        // OZ-APPT-17 ReassignDoctor UTC074
        // [UTC074] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Appointment 500 is CHECKED_IN with doctor 5
        // Input: Id=500
        //   DoctorId=5
        //   Reason="Bac si ban dau co viec dot xuat"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The patient is already with this doctor"
        [Fact]
        public async Task ReassignDoctorAsync_ShouldThrow_WhenSameDoctor()
        {
            Existing(AppointmentConstants.CheckedInStatus, Today);

            var act = () => _service.ReassignDoctorAsync(Id, To(DoctorId));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ReassignSameDoctor);
        }
    }

    // GetQueue
    [Trait("Tab", "OZ-Q-01")]
    public class GetQueueTests
    {
        private readonly Mock<IQueueRepository> _queueRepo = new();
        private readonly QueueService _service;

        public GetQueueTests()
        {
            var roomRepo = new Mock<IRoomRepository>();
            roomRepo.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) => new Room { Id = id, RoomName = "Room", SlotCount = 2, Status = RoomConstants.ActiveStatus });
            roomRepo.Setup(r => r.CountOccupiedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(0);
            _service = new QueueService(_queueRepo.Object, roomRepo.Object, new Mock<ILogger<QueueService>>().Object);
        }

        private void Entries(params QueueEntry[] entries) =>
            _queueRepo.Setup(r => r.GetActiveEntriesAsync(It.IsAny<string?>(), It.IsAny<int?>(), null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(entries.ToList());

        private static QueueEntry Entry(long id, string name) => new()
        {
            Id = id,
            AppointmentId = id,
            QueueType = QueueConstants.ImagingType,
            QueueNumber = (int)id,
            Status = QueueConstants.Waiting,
            Appointment = new Appointment { Id = id, Patient = new Patient { FullName = name, PatientCode = "BN" + id } }
        };

        // staff see the full name and patient code
        // OZ-Q-01 GetQueue UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   One patient is waiting for the X-ray room
        // Input: QueueType="Imaging"
        //   RoomId=null
        //   IncludePatientDetails=true
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetQueueEntriesAsync_ShouldShowFullDetails_ForStaff()
        {
            Entries(Entry(1, "Nguyen Van An"));

            var result = await _service.GetQueueEntriesAsync(QueueConstants.ImagingType, null, includePatientDetails: true);

            result.Should().ContainSingle();
            result[0].PatientName.Should().Be("Nguyen Van An");
            result[0].PatientCode.Should().Be("BN1");
        }

        // the public board hides the full name and the code
        // OZ-Q-01 GetQueue UTC002
        // [UTC002] Type: Normal
        // Pre-conditions: Can connect with server
        //   One patient is waiting for the X-ray room
        // Input: QueueType="Imaging"
        //   RoomId=null
        //   IncludePatientDetails=false
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetQueueEntriesAsync_ShouldMaskPatient_ForPublicBoard()
        {
            Entries(Entry(1, "Nguyen Van An"));

            var result = await _service.GetQueueEntriesAsync(QueueConstants.ImagingType, null, includePatientDetails: false);

            result[0].PatientName.Should().NotBe("Nguyen Van An");
            result[0].PatientCode.Should().BeEmpty();
        }

        // nobody is waiting
        // OZ-Q-01 GetQueue UTC003
        // [UTC003] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Nobody is waiting for the X-ray room
        // Input: QueueType="Imaging"
        //   RoomId=null
        //   IncludePatientDetails=false
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetQueueEntriesAsync_ShouldReturnEmpty_WhenNobodyWaiting()
        {
            Entries();

            var result = await _service.GetQueueEntriesAsync(QueueConstants.ImagingType, null);

            result.Should().BeEmpty();
        }
    }
}
