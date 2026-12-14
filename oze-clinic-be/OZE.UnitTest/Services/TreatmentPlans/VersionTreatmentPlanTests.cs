using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    // OZ-TP-07 VersionTreatmentPlan — CreateNewVersionAsync: an agreed plan is changed during a visit. Done sessions stay
    // in the old version, the sessions still to come move to the new one (agreed at once) with the plan invoice.
    [Trait("Tab", "OZ-TP-07")]
    public class VersionTreatmentPlanTests : TreatmentPlanTestBase
    {
        private const int ServiceId = 4;
        private const long NewPlanId = 31;
        private TreatmentPlan? _added;
        private readonly List<Invoice> _invoices = new();
        private readonly List<Appointment> _booked = new();

        public VersionTreatmentPlanTests()
        {
            _plan.PlanVersion = 1;
            _stage1.ServiceId = ServiceId;
            _stage2.ServiceId = ServiceId;
            _serviceRepo.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Service>
                {
                    new() { Id = ServiceId, ServiceName = "Cao voi", ReferencePrice = 300000m, IsActive = true }
                });
            _planRepo.Setup(r => r.AddAsync(It.IsAny<TreatmentPlan>(), It.IsAny<CancellationToken>()))
                .Callback<TreatmentPlan, CancellationToken>((p, _) =>
                {
                    p.Id = NewPlanId;
                    _added = p;
                })
                .Returns(Task.CompletedTask);
            _planRepo.Setup(r => r.GetByIdWithStagesAsync(NewPlanId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _added);
            _planRepo.Setup(r => r.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _planRepo.Setup(r => r.GetInvoicedStageIdsAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<long>());
            _planRepo.Setup(r => r.GetTrackedPlanInvoicesAsync(PlanId, It.IsAny<CancellationToken>())).ReturnsAsync(_invoices);
            _planRepo.Setup(r => r.GetOpenSessionAppointmentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(_booked);
            Examining(true);
        }

        private void Examining(bool open) =>
            _medicalRecordRepo.Setup(r => r.GetExaminationsAsync(3)).ReturnsAsync(new List<Examination>
            {
                new() { Id = 40, PatientId = 3, DoctorId = 5, ExaminationStatus = open ? ExaminationConstants.InProgress : ExaminationConstants.Completed }
            });

        private static UpdateTreatmentPlanRequest Request(params UpdateTreatmentPlanStageRequest[] stages) => new()
        {
            PlanName = " Dieu tri nha chu v2 ",
            Description = "  cap nhat ",
            Stages = stages.ToList()
        };

        private static UpdateTreatmentPlanStageRequest Stage(long? id, decimal cost) => new() { Id = id, ServiceId = ServiceId };

        // UTCID01 (N): the done session stays in the old version, the next one moves and changes, a new one is added
        [Fact]
        public async Task CreateNewVersionAsync_ShouldKeepDoneSessionsAndMoveTheRest()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            var result = await _service.CreateNewVersionAsync(PlanId, Request(Stage(302, 2500000m), Stage(null, 900000m)), DoctorUserId);

            _plan.Status.Should().Be(TreatmentPlanConstants.Superseded);
            _plan.Stages.Should().ContainSingle().Which.Id.Should().Be(301);
            result.Status.Should().Be(TreatmentPlanConstants.Approved);
            result.PlanName.Should().Be("Dieu tri nha chu v2");
            _added!.PlanVersion.Should().Be(2);
            _added.ApprovedAt.Should().NotBeNull();
            _added.Stages.Should().HaveCount(2);
            _added.Stages.Should().Contain(_stage2);
            // One service line of two sessions: the service price split over both
            _stage2.EstimatedCost.Should().Be(150000m);
            _added.Stages.Select(s => s.StageNumber).Should().Equal(2, 3);
            _added.EstimatedTotalCost.Should().Be(300000m);
            _planRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (N): a session being treated moves as it is (its past date is not checked) and the new version is in progress
        [Fact]
        public async Task CreateNewVersionAsync_ShouldMoveInProgressSessionUnchanged()
        {
            InProgress(_stage1);
            _stage1.ScheduledDate = Today.AddDays(-30);
            var pastDated = Stage(301, 5000000m);
            pastDated.ScheduledDate = Today.AddDays(-30);

            var result = await _service.CreateNewVersionAsync(PlanId, Request(pastDated, Stage(302, 2000000m)), DoctorUserId);

            result.Status.Should().Be(TreatmentPlanConstants.InProgress);
            _stage1.EstimatedCost.Should().Be(1000000);
            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.InProgress);
            _plan.Stages.Should().BeEmpty();
        }

        // UTCID03 (N): a session left out is cancelled in the old version together with its booked visit
        [Fact]
        public async Task CreateNewVersionAsync_ShouldCancelLeftOutSessionAndItsVisit()
        {
            var booked = new Appointment { Id = 900, TreatmentPlanStageId = 302, Status = AppointmentConstants.ConfirmedStatus };
            _booked.Add(booked);

            await _service.CreateNewVersionAsync(PlanId, Request(Stage(301, 1000000m)), DoctorUserId);

            _stage2.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Cancelled);
            _plan.Stages.Should().ContainSingle().Which.Should().Be(_stage2);
            booked.Status.Should().Be(AppointmentConstants.CancelledStatus);
            booked.CancellationReason.Should().Be(TreatmentPlanConstants.SessionAppointmentCancelReason);
        }

        // UTCID04 (N): the plan invoice moves to the new version
        [Fact]
        public async Task CreateNewVersionAsync_ShouldMoveInvoice()
        {
            var invoice = new Invoice { Id = 70, TreatmentPlanId = PlanId };
            _invoices.Add(invoice);

            await _service.CreateNewVersionAsync(PlanId, Request(Stage(301, 1000000m), Stage(302, 2000000m)), DoctorUserId);

            invoice.TreatmentPlan.Should().BeSameAs(_added);
        }

        // UTCID05 (A): outside the doctor's examination the agreed plan cannot change
        [Fact]
        public async Task CreateNewVersionAsync_ShouldThrow_WhenNotExamining()
        {
            Examining(false);

            var act = () => _service.CreateNewVersionAsync(PlanId, Request(Stage(301, 1000000m)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanEditOnlyInExamination);
            _planRepo.Verify(r => r.AddAsync(It.IsAny<TreatmentPlan>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID06 (A): a draft or proposed plan is edited directly, not versioned
        [Theory]
        [InlineData(TreatmentPlanConstants.Draft)]
        [InlineData(TreatmentPlanConstants.Proposed)]
        [InlineData(TreatmentPlanConstants.Completed)]
        public async Task CreateNewVersionAsync_ShouldThrow_WhenNotAgreed(string status)
        {
            _plan.Status = status;

            var act = () => _service.CreateNewVersionAsync(PlanId, Request(Stage(301, 1000000m)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.CannotCreateNewVersion);
        }

        // UTCID07 (A): a done session cannot be moved to the new version
        [Fact]
        public async Task CreateNewVersionAsync_ShouldThrow_WhenDoneSessionSent()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            var act = () => _service.CreateNewVersionAsync(PlanId, Request(Stage(301, 1000000m), Stage(302, 2000000m)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.StageNotMovable);
        }

        // UTCID08 (A): a session being treated cannot be left out
        [Fact]
        public async Task CreateNewVersionAsync_ShouldThrow_WhenInProgressSessionLeftOut()
        {
            InProgress(_stage1);

            var act = () => _service.CreateNewVersionAsync(PlanId, Request(Stage(302, 2000000m)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.LockedStageChanged);
        }

        // UTCID09 (A): plan not found
        [Fact]
        public async Task CreateNewVersionAsync_ShouldThrow_WhenPlanNotFound()
        {
            var act = () => _service.CreateNewVersionAsync(99, Request(Stage(null, 1000000m)), DoctorUserId);

            (await act.Should().ThrowAsync<NotFoundException>())
                .Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotFound);
        }

        // UTCID10 (A): doctor without access
        [Fact]
        public async Task CreateNewVersionAsync_ShouldThrow_WhenNoAccess()
        {
            _plan.CreatedByDoctorId = 9;
            _medicalRecordRepo.Setup(r => r.HasDoctorAccessAsync(5, _plan.PatientId)).ReturnsAsync(false);

            var act = () => _service.CreateNewVersionAsync(PlanId, Request(Stage(null, 1000000m)), DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>())
                .Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.NoAccess);
        }

        // UTCID11 (A): an agreed plan is no longer edited directly
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenPlanAgreed()
        {
            var act = () => _service.UpdateAsync(PlanId, Request(Stage(301, 1000000m)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>())
                .Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotEditable);
        }

        // The patient agreed in the visit and is still told, the notification opening the new version
        [Fact]
        public async Task CreateNewVersionAsync_ShouldTellThePatient_WithTheNewVersion()
        {
            var notifications = new Mock<OZE.Application.Interfaces.INotificationService>();
            _staffRepo.Setup(r => r.GetByUserIdAsync(DoctorUserId)).ReturnsAsync(new StaffProfile { Id = 5, UserId = DoctorUserId, FullName = "Trần Minh Khoa" });
            var service = new OZE.Application.Services.TreatmentPlanService(_planRepo.Object, _staffRepo.Object, _medicalRecordRepo.Object, _serviceRepo.Object, notifications.Object);

            await service.CreateNewVersionAsync(PlanId, Request(Stage(301, 0m), Stage(302, 0m)), DoctorUserId);

            notifications.Verify(n => n.NotifyPatientAsync(3,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.TreatmentPlanUpdatedForPatientTitle
                    && c.Message.StartsWith("BS. Trần Minh Khoa ") && c.Message.Contains("Dieu tri nha chu v2")
                    && c.Message.Contains("phiên bản 2") && c.Message.Contains("2 buổi")
                    && c.ReferenceType == NotificationConstants.Reference.TreatmentPlan && c.ReferenceId == NewPlanId.ToString()),
                It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
