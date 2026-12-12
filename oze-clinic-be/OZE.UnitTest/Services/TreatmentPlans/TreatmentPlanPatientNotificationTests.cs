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
                    && c.Message.Contains("BS. Trần Minh Khoa") && c.Message.Contains("Dieu tri tuy rang 36") && c.Message.Contains("1 buổi")
                    && c.ReferenceType == NotificationConstants.Reference.TreatmentPlan && c.ReferenceId == PlanId.ToString()),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ApproveAsync_ShouldNotRepeatTheTitle_WhenTheDoctorNameAlreadyHasIt()
        {
            _plan.CreatedByDoctor = new StaffProfile { Id = 5, FullName = "BS. Lê Thu Hà" };

            await _withNotifications.ApproveAsync(PlanId, new ApproveTreatmentPlanRequest { AcceptedStageIds = new List<long> { 302 } },
                DoctorUserId, canViewAll: false);

            _notifications.Verify(n => n.NotifyPatientAsync(3,
                It.Is<NotificationContent>(c => c.Message.StartsWith("BS. Lê Thu Hà ") && !c.Message.Contains("BS. BS.")),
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
