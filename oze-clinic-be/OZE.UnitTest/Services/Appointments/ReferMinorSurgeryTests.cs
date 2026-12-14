using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // OZ-APPT-ReferMinorSurgery: "Kết thúc khám & chuyển tiểu phẫu" — the doctor finishes the examination and queues the
    // patient for the minor surgery room; the visit stays IN_SERVICE until the surgery is done
    [Trait("Tab", "OZ-APPT-REFER")]
    public class ReferMinorSurgeryTests : AppointmentQueueTestBase
    {
        private const long Id = 77;
        private const int SurgeonId = 5;
        private readonly Appointment _appointment;
        private readonly Examination _examination;
        private readonly Room _surgeryRoom = new() { Id = 2, RoomName = "Phong tieu phau", RoomType = RoomTypeConstants.MinorSurgery };

        public ReferMinorSurgeryTests()
        {
            _examination = new Examination
            {
                Id = 50, AppointmentId = Id, DoctorId = DoctorId, ExaminationStatus = ExaminationConstants.InProgress, ClinicalNotes = "Rang 38 moc lech"
            };
            _appointment = new Appointment
            {
                Id = Id,
                DoctorId = DoctorId,
                Doctor = new StaffProfile { Id = DoctorId, FullName = "BS. Le Thu Ha" },
                PatientId = 3,
                Patient = new Patient { Id = 3, FullName = "Bui Anh Khoa" },
                AppointmentDate = Today,
                Status = AppointmentConstants.InServiceStatus,
                Examination = _examination
            };
            _appointmentRepoMock.Setup(r => r.GetByIdWithExaminationAsync(Id, It.IsAny<CancellationToken>())).ReturnsAsync(_appointment);
            // The referring doctor's own shift (where the patient comes from) and the shifts of every doctor today
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Today, Today, DoctorId)).ReturnsAsync(new List<StaffSchedule>
            {
                ShiftOf(DoctorId, new Room { Id = 3, RoomName = "Phong kham 2", RoomType = RoomTypeConstants.GeneralTreatment }, started: true)
            });
            TodayShifts(ShiftOf(SurgeonId, _surgeryRoom, started: true));
        }

        private static StaffSchedule ShiftOf(int doctorId, Room room, bool started) => new()
        {
            Id = doctorId, StaffProfileId = doctorId, ScheduleDate = Today, ShiftStart = TimeOnly.MinValue, ShiftEnd = TimeOnly.MaxValue,
            ActualStartTime = started ? new TimeOnly(7, 55) : null, Room = room, RoomId = room.Id,
            StaffProfile = new StaffProfile { Id = doctorId, FullName = "BS. Ngo Van Duc" }
        };

        private void TodayShifts(params StaffSchedule[] shifts) =>
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Today, Today, null)).ReturnsAsync(shifts.ToList());

        private void ExpectSurgeryEntry() =>
            _queueServiceMock
                .Setup(q => q.EnqueueAsync(Id, QueueConstants.MinorSurgeryType, _surgeryRoom.Id, SurgeonId, It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueueEntry { Id = 1, AppointmentId = Id, QueueNumber = 8, QueueType = QueueConstants.MinorSurgeryType });

        private static ReferMinorSurgeryRequest Request() => new() { Note = "Nho rang 38" };

        // UTCID01 (N): "Kết thúc & chuyển tiểu phẫu": the examination is finished here (record locked, exam entry COMPLETED),
        // the patient waits in the minor surgery room's queue with a note of where they come from, and the visit stays
        // IN_SERVICE with the doctor who examined the patient
        [Fact]
        public async Task ReferToMinorSurgeryAsync_ShouldFinishExaminationAndQueueForSurgery()
        {
            string? note = null;
            _queueServiceMock
                .Setup(q => q.EnqueueAsync(Id, QueueConstants.MinorSurgeryType, _surgeryRoom.Id, SurgeonId, It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback<long, string, int?, int?, int, string?, CancellationToken>((_, _, _, _, _, n, _) => note = n)
                .ReturnsAsync(new QueueEntry { Id = 1, AppointmentId = Id, QueueNumber = 8 });

            var result = await _service.ReferToMinorSurgeryAsync(Id, Request(), DoctorUserId);

            _appointment.DoctorId.Should().Be(DoctorId);
            _appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);
            _examination.ExaminationStatus.Should().Be("Locked");
            _examination.LockedByUserId.Should().Be(DoctorUserId);
            _queueServiceMock.Verify(q => q.UpdateStatusAsync(Id, QueueConstants.ExaminationType, QueueConstants.Completed, It.IsAny<CancellationToken>()), Times.Once);
            note.Should().Be("Chuyển từ Phong kham 2 · BS. Le Thu Ha · Nho rang 38");
            result.RoomName.Should().Be("Phong tieu phau");
            result.QueueNumber.Should().Be(8);
            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentReferredMinorSurgery, AuditConstants.AppointmentEntity, Id.ToString(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
        }

        // UTCID08 (A): the examination must be complete to be finished: nothing recorded yet -> not sent to surgery
        [Fact]
        public async Task ReferToMinorSurgeryAsync_ShouldThrow_WhenExaminationHasNothingRecorded()
        {
            _examination.ClinicalNotes = null;

            var act = () => _service.ReferToMinorSurgeryAsync(Id, Request(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.NothingRecorded);
            _examination.ExaminationStatus.Should().Be(ExaminationConstants.InProgress);
            _queueServiceMock.Verify(q => q.EnqueueAsync(It.IsAny<long>(), QueueConstants.MinorSurgeryType, It.IsAny<int?>(), It.IsAny<int?>(),
                It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID09 (A): only after the examination: a patient whose examination entry is paused (at imaging) or not taken in
        // is not sent from here
        [Fact]
        public async Task ReferToMinorSurgeryAsync_ShouldThrow_WhenExamEntryNotInProgress()
        {
            _queueServiceMock.Setup(q => q.GetActiveEntryAsync(Id, QueueConstants.ExaminationType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueueEntry { Id = 3, AppointmentId = Id, QueueType = QueueConstants.ExaminationType, Status = QueueConstants.Paused });

            var act = () => _service.ReferToMinorSurgeryAsync(Id, Request(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ReferOnlyInExamination);
        }

        // UTCID02 (A): only the doctor of the visit can refer the patient
        [Fact]
        public async Task ReferToMinorSurgeryAsync_ShouldThrow_WhenNotTheDoctorOfTheVisit()
        {
            _appointment.DoctorId = 11;

            var act = () => _service.ReferToMinorSurgeryAsync(Id, Request(), DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.NotAssignedDoctor);
        }

        // UTCID03 (A): a patient not being examined (still waiting) is not referred from here
        [Fact]
        public async Task ReferToMinorSurgeryAsync_ShouldThrow_WhenNotInExamination()
        {
            _appointment.Status = AppointmentConstants.CheckedInStatus;

            var act = () => _service.ReferToMinorSurgeryAsync(Id, Request(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ReferOnlyInExamination);
        }

        // UTCID04 (A): a patient waiting for an X-ray is referred after the film is done
        [Fact]
        public async Task ReferToMinorSurgeryAsync_ShouldThrow_WhenWaitingForImaging()
        {
            _queueServiceMock.Setup(q => q.GetActiveEntryAsync(Id, QueueConstants.ImagingType, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new QueueEntry { Id = 2, AppointmentId = Id, QueueType = QueueConstants.ImagingType });

            var act = () => _service.ReferToMinorSurgeryAsync(Id, Request(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ReferWhileImaging);
        }

        // UTCID05 (A): nobody works in the minor surgery room today
        [Fact]
        public async Task ReferToMinorSurgeryAsync_ShouldThrow_WhenNoSurgeryRoomShift()
        {
            TodayShifts(ShiftOf(SurgeonId, new Room { Id = 1, RoomName = "Phong kham", RoomType = RoomTypeConstants.GeneralTreatment }, started: true));

            var act = () => _service.ReferToMinorSurgeryAsync(Id, Request(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ReferNoSurgeryShift);
        }

        // UTCID06 (N): the room's doctor has not started the shift yet: the patient still goes to the room's queue
        [Fact]
        public async Task ReferToMinorSurgeryAsync_ShouldRefer_WhenRoomShiftNotStarted()
        {
            TodayShifts(ShiftOf(SurgeonId, _surgeryRoom, started: false));
            ExpectSurgeryEntry();

            var result = await _service.ReferToMinorSurgeryAsync(Id, Request(), DoctorUserId);

            _appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);
            result.RoomName.Should().Be("Phong tieu phau");
        }

        // UTCID07 (B): the referring doctor is the only one on shift in the minor surgery room
        [Fact]
        public async Task ReferToMinorSurgeryAsync_ShouldThrow_WhenSameDoctor()
        {
            TodayShifts(ShiftOf(DoctorId, _surgeryRoom, started: true));

            var act = () => _service.ReferToMinorSurgeryAsync(Id, Request(), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ReferSameDoctor);
        }
    }
}
