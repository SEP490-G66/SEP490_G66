using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // PlanSessionDoctor: a treatment plan session is booked with the doctor chosen for it in the plan
    [Trait("Tab", "OZ-APPT-24")]
    public class PlanSessionDoctorBookingTests : BookingFlowTestBase
    {
        private const long StageId = 301;
        private const int OtherDoctorId = 9;

        private TreatmentPlanStage Stage(int? assignedDoctorId)
        {
            var plan = new TreatmentPlan { Id = 30, PatientId = _patient.Id, CreatedByDoctorId = DoctorId, PlanName = "Boc rang su", Status = TreatmentPlanConstants.Approved };
            var stage = new TreatmentPlanStage
            {
                Id = StageId,
                TreatmentPlanId = plan.Id,
                TreatmentPlan = plan,
                StageNumber = 1,
                StageName = "Mai rang",
                StageStatus = TreatmentPlanConstants.StageStatus.Scheduled,
                AssignedDoctorId = assignedDoctorId
            };
            plan.Stages.Add(stage);
            _appointmentRepoMock.Setup(r => r.GetPatientByIdAsync(_patient.Id)).ReturnsAsync(_patient);
            _appointmentRepoMock.Setup(r => r.GetTreatmentStageAsync(StageId)).ReturnsAsync(stage);
            return stage;
        }

        private ReceptionBookingRequest Request(int? doctorId) =>
            new() { PatientId = _patient.Id, TreatmentPlanStageId = StageId, Date = Tomorrow, SlotStart = new TimeOnly(8, 0), DoctorId = doctorId };

        // no doctor sent, the session's doctor is used
        // OZ-APPT-24 PlanSessionDoctor UTC100
        // [UTC100] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Stage 301 is assigned to doctor 5
        // Input: PatientId=15
        //   TreatmentPlanStageId=301
        //   Date=07/11/2026
        //   SlotStart=08:00
        //   DoctorId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task BookByReceptionistAsync_ShouldBookWithSessionDoctor_WhenNoDoctorSent()
        {
            Stage(assignedDoctorId: DoctorId);
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookByReceptionistAsync(Request(doctorId: null), "receptionist-user");

            saved!.DoctorId.Should().Be(DoctorId);
            saved.TreatmentPlanStageId.Should().Be(StageId);
            _appointmentRepoMock.Verify(r => r.GetDoctorShiftsInRangeAsync(Tomorrow, Tomorrow, DoctorId), Times.AtLeastOnce);
        }

        // a session saved before a doctor could be chosen goes to the planning doctor
        // OZ-APPT-24 PlanSessionDoctor UTC101
        // [UTC101] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Stage 301 has no doctor, plan by doctor 5
        // Input: PatientId=15
        //   TreatmentPlanStageId=301
        //   Date=07/11/2026
        //   SlotStart=08:00
        //   DoctorId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task BookByReceptionistAsync_ShouldUsePlanningDoctor_WhenSessionHasNoDoctor()
        {
            Stage(assignedDoctorId: null);
            Appointment? saved = null;
            _appointmentRepoMock.Setup(r => r.AddAsync(It.IsAny<Appointment>())).Callback<Appointment>(a => { a.Id = 500; saved = a; }).Returns(Task.CompletedTask);

            await _service.BookByReceptionistAsync(Request(doctorId: null), "receptionist-user");

            saved!.DoctorId.Should().Be(DoctorId);
        }

        // the front desk cannot book the session with another doctor
        // OZ-APPT-24 PlanSessionDoctor UTC102
        // [UTC102] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Stage 301 is assigned to doctor 5
        // Input: PatientId=15
        //   TreatmentPlanStageId=301
        //   Date=07/11/2026
        //   SlotStart=08:00
        //   DoctorId=9
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "A treatment plan session is booked with the doctor chosen for it in the plan"
        [Fact]
        public async Task BookByReceptionistAsync_ShouldThrow_WhenAnotherDoctorSent()
        {
            Stage(assignedDoctorId: DoctorId);

            var act = () => _service.BookByReceptionistAsync(Request(doctorId: OtherDoctorId), "receptionist-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.TreatmentStageDoctorMismatch);
            _appointmentRepoMock.Verify(r => r.AddAsync(It.IsAny<Appointment>()), Times.Never);
        }

        // a session given to another doctor is booked with that doctor, not with the planning doctor
        // OZ-APPT-24 PlanSessionDoctor UTC103
        // [UTC103] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Stage 301 is assigned to doctor 9, no shift that day
        // Input: PatientId=15
        //   TreatmentPlanStageId=301
        //   Date=07/11/2026
        //   SlotStart=08:00
        //   DoctorId=null
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This time slot is no longer available. Please choose another time"
        [Fact]
        public async Task BookByReceptionistAsync_ShouldSearchAssignedDoctor_WhenSessionGivenToAnotherDoctor()
        {
            Stage(assignedDoctorId: OtherDoctorId);
            _appointmentRepoMock.Setup(r => r.GetDoctorShiftsInRangeAsync(Tomorrow, Tomorrow, OtherDoctorId)).ReturnsAsync(new List<StaffSchedule>());

            var act = () => _service.BookByReceptionistAsync(Request(doctorId: null), "receptionist-user");

            // The other doctor has no shift that day, so there is no slot, even though the planning doctor is free
            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.SlotNotAvailable);
            _appointmentRepoMock.Verify(r => r.GetDoctorShiftsInRangeAsync(Tomorrow, Tomorrow, OtherDoctorId), Times.AtLeastOnce);
        }
    }
}
