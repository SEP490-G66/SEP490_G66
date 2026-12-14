using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // CWIT02: the booked doctor is not in today, the desk checks the patient in with another doctor. The patient is told
    // they were moved (as with "Chuyển bác sĩ") and gets their number.
    [Trait("Tab", "OZ-APPT-14")]
    public class CheckInDoctorChangeNotificationTests : AppointmentActionTestBase
    {
        private const int NewDoctorId = 9;
        private readonly Mock<IQueueService> _queue = new();
        private readonly AppointmentService _withQueue;

        public CheckInDoctorChangeNotificationTests()
        {
            _appointmentRepoMock.Setup(r => r.GetConfigValueAsync(ConfigKeyConstants.CheckInEarlyMinutes)).ReturnsAsync("30");
            SetupDoctorShift(Today, TimeOnly.MinValue, TimeOnly.MaxValue);
            var room = new Room { Id = 2, RoomName = "Phong kham 2", RoomType = RoomTypeConstants.GeneralTreatment };
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Today, Today, NewDoctorId)).ReturnsAsync(new List<StaffSchedule>
            {
                new() { Id = 2, StaffProfileId = NewDoctorId, ScheduleDate = Today, ShiftStart = TimeOnly.MinValue, ShiftEnd = TimeOnly.MaxValue,
                    Room = room, RoomId = room.Id, StaffProfile = new StaffProfile { Id = NewDoctorId, FullName = "BS. Tran Van C" } }
            });
            _queue.Setup(q => q.EnqueueAsync(Id, QueueConstants.ExaminationType, It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueueEntry { Id = 1, AppointmentId = Id, QueueNumber = 7 });
            _withQueue = new AppointmentService(_appointmentRepoMock.Object, _registrationRepoMock.Object, _serviceRepoMock.Object, _smsSenderMock.Object,
                _emailSenderMock.Object, _auditLogMock.Object, _loggerMock.Object, _userManagerMock.Object, _queue.Object, notifications: _notificationsMock.Object);
        }

        [Fact]
        public async Task CheckInAppointmentAsync_ShouldTellThePatientTheyWereMoved_AndTheirNumber_WhenDoctorChanged()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today, TimeOnly.MinValue);

            await _withQueue.CheckInAppointmentAsync(Id, new CheckInRequest { DoctorId = NewDoctorId });

            _notificationsMock.Verify(n => n.NotifyPatientAsync(_patient.Id,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.MovedToDoctorTitle && !c.Message.Contains("Tran Van C") && c.Message.Contains("Phong kham 2") && c.Message.Contains("07")
                    && c.ReferenceType == NotificationConstants.Reference.Appointment && c.ReferenceId == Id.ToString()),
                It.IsAny<CancellationToken>()), Times.Once);
            _notificationsMock.Verify(n => n.NotifyPatientAsync(_patient.Id,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.CheckedInTitle && !c.Message.Contains("Tran Van C")), It.IsAny<CancellationToken>()), Times.Once);
            // The new doctor is told a patient was moved to them, without the patient's name
            _notificationsMock.Verify(n => n.NotifyStaffAsync(NewDoctorId,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.PatientReassignedTitle
                    && c.Message == NotificationConstants.Text.PatientReassignedMessage && !c.Message.Contains(_patient.FullName)
                    && c.ReferenceType == NotificationConstants.Reference.Appointment && c.ReferenceId == Id.ToString()),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CheckInAppointmentAsync_ShouldNotSayMoved_WhenTheBookedDoctorSeesThePatient()
        {
            Existing(AppointmentConstants.ConfirmedStatus, Today, TimeOnly.MinValue);

            await _withQueue.CheckInAppointmentAsync(Id, new CheckInRequest { DoctorId = DoctorId });

            _notificationsMock.Verify(n => n.NotifyPatientAsync(It.IsAny<int>(),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.MovedToDoctorTitle), It.IsAny<CancellationToken>()), Times.Never);
            _notificationsMock.Verify(n => n.NotifyPatientAsync(_patient.Id,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.CheckedInTitle), It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
