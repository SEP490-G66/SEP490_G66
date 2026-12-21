using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // PlanSessionOtherDoctor: on a day the session's doctor has no free time, the front desk may book it with another doctor
    [Trait("Tab", "OZ-APPT-24")]
    public class PlanSessionOtherDoctorBookingTests : BookingFlowTestBase
    {
        private const long StageId = 302;
        private const int AssignedDoctorId = 9;

        private void Stage()
        {
            var plan = new TreatmentPlan { Id = 31, PatientId = _patient.Id, CreatedByDoctorId = AssignedDoctorId, PlanName = "Boc rang su", Status = TreatmentPlanConstants.Approved };
            var stage = new TreatmentPlanStage
            {
                Id = StageId,
                TreatmentPlanId = plan.Id,
                TreatmentPlan = plan,
                StageNumber = 1,
                StageName = "Mai rang",
                StageStatus = TreatmentPlanConstants.StageStatus.Scheduled,
                AssignedDoctorId = AssignedDoctorId
            };
            plan.Stages.Add(stage);
            _appointmentRepoMock.Setup(r => r.GetPatientByIdAsync(_patient.Id)).ReturnsAsync(_patient);
            _appointmentRepoMock.Setup(r => r.GetTreatmentStageAsync(StageId)).ReturnsAsync(stage);
        }

        private ReceptionBookingRequest Request(int? doctorId) =>
            new() { PatientId = _patient.Id, TreatmentPlanStageId = StageId, Date = Tomorrow, SlotStart = new TimeOnly(8, 0), DoctorId = doctorId };

        // the session's doctor has no shift that day: booked with the doctor the front desk chose
        // OZ-APPT-24 PlanSessionOtherDoctor UTC110
        // [UTC110] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Stage 302 is assigned to doctor 9, who has no shift that day
        // Input: PatientId=15
        //   TreatmentPlanStageId=302
        //   Date=tomorrow
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
#if !REPORT_TESTS
        [Fact]
        public async Task BookByReceptionistAsync_ShouldBookWithChosenDoctor_WhenSessionDoctorHasNoTimeThatDay()
        {
            Stage();
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Tomorrow, Tomorrow, AssignedDoctorId)).ReturnsAsync(new List<StaffSchedule>());
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 501; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookByReceptionistAsync(Request(doctorId: DoctorId), "receptionist-user");

            saved!.DoctorId.Should().Be(DoctorId);
            saved.TreatmentPlanStageId.Should().Be(StageId);
        }
#endif

        // the session's doctor still has free time that day: another doctor is refused
        // OZ-APPT-24 PlanSessionOtherDoctor UTC111
        // [UTC111] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Stage 302 is assigned to doctor 9, who is free at 08:00 that day
        // Input: PatientId=15
        //   TreatmentPlanStageId=302
        //   Date=tomorrow
        //   SlotStart=08:00
        //   DoctorId=5
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "A treatment plan session is booked with the doctor chosen for it in the plan"
#if !REPORT_TESTS
        [Fact]
        public async Task BookByReceptionistAsync_ShouldThrow_WhenSessionDoctorStillHasTimeThatDay()
        {
            Stage();
            var room = new Room { Id = RoomId, RoomName = "Phong kham 2", RoomType = RoomTypeConstants.GeneralTreatment };
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Tomorrow, Tomorrow, AssignedDoctorId)).ReturnsAsync(new List<StaffSchedule>
            {
                new()
                {
                    Id = 2, StaffProfileId = AssignedDoctorId, ScheduleDate = Tomorrow, ShiftStart = new TimeOnly(8, 0), ShiftEnd = new TimeOnly(10, 0),
                    Room = room, RoomId = RoomId, StaffProfile = new StaffProfile { Id = AssignedDoctorId, FullName = "BS. Khac" }
                }
            });

            var act = () => _service.BookByReceptionistAsync(Request(doctorId: DoctorId), "receptionist-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.TreatmentStageDoctorMismatch);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }
#endif
    }

    // PlanSessionWithoutVariant: a session of a plan made before its service had kinds is booked without asking for one
    [Trait("Tab", "OZ-APPT-24")]
    public class PlanSessionWithoutVariantBookingTests : BookingFlowTestBase
    {
        private const long StageId = 303;
        private const int BracesServiceId = 15;

        private Service Braces() => new()
        {
            Id = BracesServiceId,
            ServiceName = "Nieng rang",
            IsActive = true,
            RequiredRoomType = RoomTypeConstants.GeneralTreatment,
            Variants = new List<ServiceVariant> { new() { Id = 41, ServiceId = BracesServiceId, VariantName = "Mac cai kim loai", IsActive = true } }
        };

        private void Stage(int? variantId)
        {
            var plan = new TreatmentPlan { Id = 32, PatientId = _patient.Id, CreatedByDoctorId = DoctorId, PlanName = "Nieng rang", Status = TreatmentPlanConstants.Approved };
            var stage = new TreatmentPlanStage
            {
                Id = StageId,
                TreatmentPlanId = plan.Id,
                TreatmentPlan = plan,
                StageNumber = 1,
                StageName = "Gan mac cai",
                StageStatus = TreatmentPlanConstants.StageStatus.Scheduled,
                AssignedDoctorId = DoctorId,
                ServiceId = BracesServiceId,
                ServiceVariantId = variantId
            };
            plan.Stages.Add(stage);
            _appointmentRepoMock.Setup(r => r.GetPatientByIdAsync(_patient.Id)).ReturnsAsync(_patient);
            _appointmentRepoMock.Setup(r => r.GetTreatmentStageAsync(StageId)).ReturnsAsync(stage);
            _appointmentRepoMock.Setup(r => r.GetServicesByIdsAsync(It.IsAny<IReadOnlyCollection<int>>())).ReturnsAsync(new List<Service> { Braces() });
        }

        private ReceptionBookingRequest Request() =>
            new() { PatientId = _patient.Id, TreatmentPlanStageId = StageId, Date = Tomorrow, SlotStart = new TimeOnly(8, 0), ServiceId = new List<int> { BracesServiceId } };

        // the session has no kind: booked with its service alone
        // OZ-APPT-24 PlanSessionWithoutVariant UTC112
        // [UTC112] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Stage 303 is for service 15 (which has kinds) with no kind chosen
        // Input: PatientId=15
        //   TreatmentPlanStageId=303
        //   ServiceId=[15]
        //   Date=tomorrow
        //   SlotStart=08:00
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
#if !REPORT_TESTS
        [Fact]
        public async Task BookByReceptionistAsync_ShouldBookServiceAlone_WhenSessionHasNoVariant()
        {
            Stage(variantId: null);
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 502; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookByReceptionistAsync(Request(), "receptionist-user");

            saved!.TreatmentPlanStageId.Should().Be(StageId);
        }
#endif
    }
}
