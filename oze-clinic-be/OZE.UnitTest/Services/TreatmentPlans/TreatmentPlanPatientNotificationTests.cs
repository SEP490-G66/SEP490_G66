using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    // TPIT02: the doctor saves the plan (Proposed -> Approved) and the patient is told, the notification opening that plan
    [Trait("Tab", "OZ-TP-06")]
    public class TreatmentPlanPatientNotificationTests : TreatmentPlanTestBase
    {
        private readonly Mock<INotificationService> _notifications = new();
        private readonly TreatmentPlanService _withNotifications;

        public TreatmentPlanPatientNotificationTests()
        {
            _plan.Status = TreatmentPlanConstants.Proposed;
            _plan.CreatedByDoctor = new StaffProfile { Id = 5, FullName = "Trần Minh Khoa" };
            _withNotifications = new TreatmentPlanService(_planRepo.Object, _staffRepo.Object, _medicalRecordRepo.Object, _serviceRepo.Object, _notifications.Object);
        }

        [Fact]
        public async Task ApproveAsync_ShouldTellThePatient_WithTheSessionsAgreedAndThePlan()
        {
            await _withNotifications.ApproveAsync(PlanId, new ApproveTreatmentPlanRequest { AcceptedStageIds = new List<long> { 302 } },
                DoctorUserId, canViewAll: false);

            _notifications.Verify(n => n.NotifyPatientAsync(3,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.TreatmentPlanCreatedForPatientTitle
                    && !c.Message.Contains("Trần Minh Khoa") && c.Message.StartsWith("Bác sĩ ") && c.Message.Contains("Dieu tri tuy rang 36") && c.Message.Contains("1 buổi")
                    && c.ReferenceType == NotificationConstants.Reference.TreatmentPlan && c.ReferenceId == PlanId.ToString()),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        // In-app texts name nobody: neither the patient's nor the doctor's text has a name in it
        [Fact]
        public async Task ApproveAsync_ShouldNotNameThePatientOrTheDoctor()
        {
            _plan.CreatedByDoctor = new StaffProfile { Id = 5, FullName = "BS. Lê Thu Hà" };
            _plan.Patient = new Patient { Id = 3, FullName = "Phạm Thị Hoa", PatientCode = "BN000003" };

            await _withNotifications.ApproveAsync(PlanId, new ApproveTreatmentPlanRequest { AcceptedStageIds = new List<long> { 302 } },
                DoctorUserId, canViewAll: false);

            _notifications.Verify(n => n.NotifyPatientAsync(3,
                It.Is<NotificationContent>(c => !c.Message.Contains("Lê Thu Hà") && !c.Message.Contains("BS.")),
                It.IsAny<CancellationToken>()), Times.Once);
            _notifications.Verify(n => n.NotifyStaffAsync(5,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.TreatmentPlanApprovedTitle
                    && c.Message.Contains("Dieu tri tuy rang 36") && !c.Message.Contains("Phạm Thị Hoa") && !c.Message.Contains("BN000003")),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProposeAsync_ShouldNotTellThePatient()
        {
            _plan.Status = TreatmentPlanConstants.Draft;

            await _withNotifications.ProposeAsync(PlanId, DoctorUserId);

            _notifications.Verify(n => n.NotifyPatientAsync(It.IsAny<int>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
