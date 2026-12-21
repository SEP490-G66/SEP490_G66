using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // SetExamFee: the doctor of a plan session visit chooses whether its exam fee is collected
    [Trait("Tab", "OZ-APPT-25")]
    public class SetExamFeeTests : AppointmentQueueTestBase
    {
        public SetExamFeeTests()
        {
            _appointmentRepoMock
                .Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId))
                .ReturnsAsync(DoctorId);
        }

        private Appointment Given(long? stageId = 5, string status = AppointmentConstants.InServiceStatus, int doctorId = DoctorId, bool charge = false)
        {
            var appointment = new Appointment
            {
                Id = 300,
                PatientId = 66,
                DoctorId = doctorId,
                Status = status,
                AppointmentDate = Today,
                TreatmentPlanStageId = stageId,
                ChargeExamFee = charge,
                Patient = new Patient { Id = 66, FullName = "Mai Thi Lan", PatientCode = "BN000204" }
            };
            _appointmentRepoMock
                .Setup(r => r.GetByIdWithDetailsAsync(300, It.IsAny<CancellationToken>()))
                .ReturnsAsync(appointment);
            return appointment;
        }

#if !REPORT_TESTS
        // OZ-APPT-25 SetExamFee UTC001: ticking saves it and writes the audit log
        [Fact]
        public async Task SetExamFeeAsync_ShouldSaveTheChoice_AndLogIt()
        {
            var appointment = Given();

            var response = await _service.SetExamFeeAsync(300, true, DoctorUserId);

            response.ChargeExamFee.Should().BeTrue();
            appointment.ChargeExamFee.Should().BeTrue();
            _appointmentRepoMock.Verify(r => r.UpdateAsync(appointment), Times.Once);
            _auditLogMock.Verify(a => a.LogAsync(AuditConstants.AppointmentExamFeeChanged, AuditConstants.AppointmentEntity, "300",
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // OZ-APPT-25 SetExamFee UTC002: the same choice again saves nothing
        [Fact]
        public async Task SetExamFeeAsync_ShouldDoNothing_WhenUnchanged()
        {
            Given(charge: true);

            await _service.SetExamFeeAsync(300, true, DoctorUserId);

            _appointmentRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Appointment>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        // OZ-APPT-25 SetExamFee UTC003: a visit outside a plan always charges its exam fee
        [Fact]
        public async Task SetExamFeeAsync_ShouldReject_WhenNotAPlanSession()
        {
            Given(stageId: null);

            var act = () => _service.SetExamFeeAsync(300, false, DoctorUserId);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.AppointmentMessage.ExamFeeOnlyPlanSession);
        }
#endif

#if !REPORT_TESTS
        // OZ-APPT-25 SetExamFee UTC004: once the visit is over the desk has the amount; it cannot change
        [Fact]
        public async Task SetExamFeeAsync_ShouldReject_WhenVisitIsOver()
        {
            Given(status: AppointmentConstants.CompletedStatus);

            var act = () => _service.SetExamFeeAsync(300, true, DoctorUserId);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.AppointmentMessage.ExamFeeOnlyInService);
        }
#endif

#if !REPORT_TESTS
        // OZ-APPT-25 SetExamFee UTC005: another doctor's visit
        [Fact]
        public async Task SetExamFeeAsync_ShouldReject_WhenAnotherDoctorsVisit()
        {
            Given(doctorId: 99);

            var act = () => _service.SetExamFeeAsync(300, true, DoctorUserId);

            await act.Should().ThrowAsync<ForbiddenException>();
        }
#endif
    }
}
