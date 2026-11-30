using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // OZ-APPT-25 MinorSurgeryBooking: a booking outside a plan is an exam visit in a general room, even with a minor surgery
    // service; a plan session with minor surgery is held in a minor surgery room for the time its doctor set (BR-SCH-03)
    [Trait("Tab", "OZ-APPT-25")]
    public class MinorSurgeryBookingTests : BookingFlowTestBase
    {
        private const int SurgeryServiceId = 16;
        private const long StageId = 301;

        private readonly Service _surgery = new()
        {
            Id = SurgeryServiceId,
            ServiceName = "Trong rang Implant",
            IsActive = true,
            EstimatedMinutes = 60,
            RequiredRoomType = RoomTypeConstants.MinorSurgery
        };

        public MinorSurgeryBookingTests()
        {
            _appointmentRepoMock.Setup(r => r.GetServicesByIdsAsync(It.Is<IReadOnlyCollection<int>>(ids => ids.Contains(SurgeryServiceId))))
                .ReturnsAsync(new List<Service> { _surgery });
            _appointmentRepoMock.Setup(r => r.GetPatientByIdAsync(_patient.Id)).ReturnsAsync(_patient);

            // The doctor works the minor surgery room tomorrow 08:00-12:00
            var room = new Room { Id = 9, RoomName = "Phong tieu phau", RoomType = RoomTypeConstants.MinorSurgery };
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Tomorrow, Tomorrow, DoctorId)).ReturnsAsync(new List<StaffSchedule>
            {
                new()
                {
                    Id = 2, StaffProfileId = DoctorId, ScheduleDate = Tomorrow, ShiftStart = new TimeOnly(8, 0), ShiftEnd = new TimeOnly(12, 0),
                    Room = room, RoomId = room.Id, StaffProfile = new StaffProfile { Id = DoctorId, FullName = "BS. Ngo Van Duc" }
                }
            });
        }

        private ReceptionBookingRequest Request(long? stageId) => new()
        {
            PatientId = _patient.Id,
            TreatmentPlanStageId = stageId,
            ServiceId = new List<int> { SurgeryServiceId },
            Date = Tomorrow,
            SlotStart = new TimeOnly(8, 0),
            DoctorId = DoctorId
        };

        private void SetupStage(int? durationMinutes = null)
        {
            var plan = new TreatmentPlan { Id = 30, PatientId = _patient.Id, CreatedByDoctorId = DoctorId, Status = TreatmentPlanConstants.Approved };
            var stage = new TreatmentPlanStage
            {
                Id = StageId, TreatmentPlanId = plan.Id, TreatmentPlan = plan, StageNumber = 1, ServiceId = SurgeryServiceId,
                StageStatus = TreatmentPlanConstants.StageStatus.Scheduled, AssignedDoctorId = DoctorId,
                DurationMinutes = durationMinutes
            };
            plan.Stages.Add(stage);
            _appointmentRepoMock.Setup(r => r.GetTreatmentStageAsync(StageId)).ReturnsAsync(stage);
        }

        // UTCID01 (N): minor surgery picked outside a plan is only a need: the visit is a one-slot exam in a general room
        [Fact]
        public async Task BookByReceptionistAsync_ShouldBookExamInGeneralRoom_WhenSurgeryWithoutPlanSession()
        {
            SetupDoctorShift(Tomorrow, new TimeOnly(8, 0), new TimeOnly(12, 0));
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookByReceptionistAsync(Request(stageId: null), "receptionist-user");

            result.RequiredRoomType.Should().Be(RoomTypeConstants.GeneralTreatment);
            saved!.TimeSlotEnd.Should().Be(new TimeOnly(8, 30));
        }

        // UTCID02 (N): TC04 - a plan session the doctor set at 90 minutes holds 08:00-09:30 in the surgery room
        [Fact]
        public async Task BookByReceptionistAsync_ShouldHoldDoctorDuration_WhenSurgeryForPlanSession()
        {
            SetupStage(durationMinutes: 90);
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            var result = await _service.BookByReceptionistAsync(Request(StageId), "receptionist-user");

            saved!.TreatmentPlanStageId.Should().Be(StageId);
            result.RequiredRoomType.Should().Be(RoomTypeConstants.MinorSurgery);
            saved.TimeSlotEnd.Should().Be(new TimeOnly(9, 30));
        }

        // UTCID04 (N): TC04 - 45 minutes set by the doctor are held as 60 (rounded up to whole 30-minute slots)
        [Fact]
        public async Task BookByReceptionistAsync_ShouldRoundUpDuration_WhenSessionIsFortyFiveMinutes()
        {
            SetupStage(durationMinutes: 45);
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookByReceptionistAsync(Request(StageId), "receptionist-user");

            saved!.TimeSlotEnd.Should().Be(new TimeOnly(9, 0));
        }

        // UTCID05 (N): no duration set: the session service's estimate (60') is the hint
        [Fact]
        public async Task BookByReceptionistAsync_ShouldUseServiceEstimate_WhenSessionHasNoDuration()
        {
            SetupStage();
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookByReceptionistAsync(Request(StageId), "receptionist-user");

            saved!.TimeSlotEnd.Should().Be(new TimeOnly(9, 0));
        }

        // UTCID06 (N): TC16 - a plan session is booked while the patient's visit is still going on, when the times do not overlap
        [Fact]
        public async Task BookByReceptionistAsync_ShouldBookSession_WhenPatientHasUnfinishedVisitAtAnotherTime()
        {
            SetupStage(durationMinutes: 60);
            _appointmentRepoMock.Setup(r => r.HasUnfinishedAppointmentAsync(_patient.Id, It.IsAny<long?>())).ReturnsAsync(true);
            _appointmentRepoMock.Setup(r => r.HasPatientOverlapAsync(_patient.Id, Tomorrow, It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), It.IsAny<long?>())).ReturnsAsync(false);

            await _service.BookByReceptionistAsync(Request(StageId), "receptionist-user");

            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Once);
        }

        // UTCID07 (A): TC07 - the patient is already booked at that time
        [Fact]
        public async Task BookByReceptionistAsync_ShouldThrow_WhenSessionOverlapsPatientAppointment()
        {
            SetupStage(durationMinutes: 60);
            _appointmentRepoMock.Setup(r => r.HasPatientOverlapAsync(_patient.Id, Tomorrow, It.IsAny<TimeOnly>(), It.IsAny<TimeOnly>(), It.IsAny<long?>())).ReturnsAsync(true);

            var act = () => _service.BookByReceptionistAsync(Request(StageId), "receptionist-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.PatientTimeOverlap);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // UTCID03 (N): a general service is still booked without a plan session
        [Fact]
        public async Task BookByReceptionistAsync_ShouldBook_WhenGeneralServiceWithoutPlanSession()
        {
            var request = Request(stageId: null);
            request.ServiceId = new List<int>();
            SetupDoctorShift(Tomorrow, new TimeOnly(8, 0), new TimeOnly(10, 0));

            var result = await _service.BookByReceptionistAsync(request, "receptionist-user");

            result.RequiredRoomType.Should().Be(RoomTypeConstants.GeneralTreatment);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Once);
        }
    }

}
