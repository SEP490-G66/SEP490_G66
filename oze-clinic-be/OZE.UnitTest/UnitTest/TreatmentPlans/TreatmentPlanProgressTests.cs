using FluentAssertions;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    // Plan 30 of patient 3 made by doctor 5 ("doctor-user"): stage 301 then stage 302
    public abstract class TreatmentPlanTestBase
    {
        protected const string DoctorUserId = "doctor-user";
        protected const long PlanId = 30;
        protected readonly Mock<ITreatmentPlanRepository> _planRepo = new();
        protected readonly Mock<IStaffRepository> _staffRepo = new();
        protected readonly Mock<IMedicalRecordRepository> _medicalRecordRepo = new();
        protected readonly Mock<IServiceRepository> _serviceRepo = new();
        protected readonly TreatmentPlanService _service;
        protected readonly TreatmentPlan _plan;
        protected readonly TreatmentPlanStage _stage1;
        protected readonly TreatmentPlanStage _stage2;
        protected static readonly DateOnly Today = DateOnly.FromDateTime(ClinicClock.Now);

        protected TreatmentPlanTestBase()
        {
            _service = new TreatmentPlanService(_planRepo.Object, _staffRepo.Object, _medicalRecordRepo.Object, _serviceRepo.Object);
            _staffRepo.Setup(r => r.GetByUserIdAsync(DoctorUserId)).ReturnsAsync(new StaffProfile { Id = 5, UserId = DoctorUserId });
            _stage1 = new TreatmentPlanStage { Id = 301, StageNumber = 1, StageName = "Lay tuy", EstimatedCost = 1000000, StageStatus = TreatmentPlanConstants.StageStatus.Scheduled };
            _stage2 = new TreatmentPlanStage { Id = 302, StageNumber = 2, StageName = "Boc su", EstimatedCost = 2000000, StageStatus = TreatmentPlanConstants.StageStatus.Scheduled };
            _plan = new TreatmentPlan { Id = PlanId, PatientId = 3, CreatedByDoctorId = 5, PlanName = "Dieu tri tuy rang 36", Status = TreatmentPlanConstants.Approved };
            _plan.Stages.Add(_stage1);
            _plan.Stages.Add(_stage2);
            _planRepo.Setup(r => r.GetByIdWithStagesAsync(PlanId, It.IsAny<CancellationToken>())).ReturnsAsync(_plan);
            _planRepo.Setup(r => r.GetTrackedByIdWithStagesAsync(PlanId, It.IsAny<CancellationToken>())).ReturnsAsync(_plan);
        }

        protected void InProgress(TreatmentPlanStage stage)
        {
            _plan.Status = TreatmentPlanConstants.InProgress;
            stage.StageStatus = TreatmentPlanConstants.StageStatus.InProgress;
        }
    }

    [Trait("Tab", "OZ-TP-01")]
    public class GetTpProgressTests : TreatmentPlanTestBase
    {
        // one of two stages done gives 50% with the next stage shown
        // OZ-TP-01 GetTpProgress UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor has 2 stages
        //   Stage 301 is done
        // Input: TreatmentPlanId=30
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetProgressAsync_ShouldReturnProgress()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;
            _stage1.ActualCost = 1200000;

            var result = await _service.GetProgressAsync(PlanId, DoctorUserId);

            result.CompletedStages.Should().Be(1);
            result.ProgressPercent.Should().Be(50m);
            result.CompletedCost.Should().Be(1200000);
            result.NextStage!.Id.Should().Be(302);
        }

        // cancelled stages are not counted
        // OZ-TP-01 GetTpProgress UTC002
        // [UTC002] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor has 2 stages
        //   Stage 302 is cancelled
        // Input: TreatmentPlanId=30
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetProgressAsync_ShouldIgnoreCancelledStages()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;
            _stage2.StageStatus = TreatmentPlanConstants.StageStatus.Cancelled;

            var result = await _service.GetProgressAsync(PlanId, DoctorUserId);

            result.ProgressPercent.Should().Be(100m);
            result.NextStage.Should().BeNull();
        }

        // the plan does not exist
        // OZ-TP-01 GetTpProgress UTC003
        // [UTC003] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 99 does not exist
        // Input: TreatmentPlanId=99
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Treatment plan not found."
        [Fact]
        public async Task GetProgressAsync_ShouldThrow_WhenPlanNotFound()
        {
            var act = () => _service.GetProgressAsync(99, DoctorUserId);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotFound);
        }

        // the user has no doctor profile
        // OZ-TP-01 GetTpProgress UTC004
        // [UTC004] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "unknown-user"
        //   This user is not a doctor
        // Input: TreatmentPlanId=30
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Doctor profile not found"
        [Fact]
        public async Task GetProgressAsync_ShouldThrow_WhenDoctorNotFound()
        {
            var act = () => _service.GetProgressAsync(PlanId, "unknown-user");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.DoctorScheduleMessage.DoctorNotFound);
        }
    }

    [Trait("Tab", "OZ-TP-02")]
    public class StartTpStageTests : TreatmentPlanTestBase
    {
        // the first stage of an approved plan starts and the plan is in progress
        // OZ-TP-02 StartTpStage UTC005
        // [UTC005] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is approved
        //   Stage 301 has not started
        // Input: StageId=301
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task StartStageAsync_ShouldStartFirstStage()
        {
            var result = await _service.StartStageAsync(PlanId, 301, DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.InProgress);
            _plan.Status.Should().Be(TreatmentPlanConstants.InProgress);
            result.NextStage!.Id.Should().Be(301);
        }

        // a stage after a cancelled one can start
        // OZ-TP-02 StartTpStage UTC006
        // [UTC006] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is approved
        //   Stage 301 is cancelled
        // Input: StageId=302
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task StartStageAsync_ShouldStart_WhenEarlierStageCancelled()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Cancelled;

            await _service.StartStageAsync(PlanId, 302, DoctorUserId);

            _stage2.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.InProgress);
        }

        // the plan is not approved yet
        // OZ-TP-02 StartTpStage UTC007
        // [UTC007] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is a draft
        // Input: StageId=301
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Cannot start treatment because the plan is not approved."
        [Fact]
        public async Task StartStageAsync_ShouldThrow_WhenPlanNotApproved()
        {
            _plan.Status = TreatmentPlanConstants.Draft;

            var act = () => _service.StartStageAsync(PlanId, 301, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotApproved);
        }

        // the stage is already done
        // OZ-TP-02 StartTpStage UTC008
        // [UTC008] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is approved
        //   Stage 301 is done
        // Input: StageId=301
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Cannot start this stage because it is not scheduled."
        [Fact]
        public async Task StartStageAsync_ShouldThrow_WhenStageNotScheduled()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;

            var act = () => _service.StartStageAsync(PlanId, 301, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.StageNotScheduled);
        }
    }

    [Trait("Tab", "OZ-TP-03")]
    public class UpdateTpStageTests : TreatmentPlanTestBase
    {
        public UpdateTpStageTests() => InProgress(_stage1);

        // a different actual cost is saved with its note
        // OZ-TP-03 UpdateTpStage UTC009
        // [UTC009] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Stage 301 of this doctor's plan is in progress
        //   Its estimated cost is 1,000,000
        // Input: StageId=301
        //   ActualCost=1200000
        //   Notes=" Them 1 ong tuy "
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateStageAsync_ShouldSaveCostAndNote()
        {
            await _service.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest { ActualCost = 1200000, Notes = " Them 1 ong tuy " }, DoctorUserId);

            _stage1.ActualCost.Should().Be(1200000);
            _stage1.Notes.Should().Be("Them 1 ong tuy");
        }

        // the date of the next stage is booked
        // OZ-TP-03 UpdateTpStage UTC010
        // [UTC010] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Stage 301 of this doctor's plan is in progress
        //   Today is 14/11/2026
        // Input: StageId=301
        //   NextStageScheduledDate=21/11/2026
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateStageAsync_ShouldScheduleNextStage()
        {
            await _service.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest { NextStageScheduledDate = Today.AddDays(7) }, DoctorUserId);

            _stage2.ScheduledDate.Should().Be(Today.AddDays(7));
        }

        // the stage has not started
        // OZ-TP-03 UpdateTpStage UTC011
        // [UTC011] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Stage 301 of this doctor's plan is in progress
        //   Stage 302 has not started
        // Input: StageId=302
        //   Notes="x"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Cannot update or complete this stage because it is not in progress."
        [Fact]
        public async Task UpdateStageAsync_ShouldThrow_WhenStageNotInProgress()
        {
            var act = () => _service.UpdateStageAsync(PlanId, 302, new UpdateTreatmentStageRequest { Notes = "x" }, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.StageNotInProgress);
        }

        // a negative actual cost
        // OZ-TP-03 UpdateTpStage UTC012
        // [UTC012] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Stage 301 of this doctor's plan is in progress
        // Input: StageId=301
        //   ActualCost=-1
        //   Notes="x"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Actual cost is invalid. Please check again."
        [Fact]
        public async Task UpdateStageAsync_ShouldThrow_WhenCostNegative()
        {
            var act = () => _service.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest { ActualCost = -1, Notes = "x" }, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.InvalidActualCost);
        }

        // there is no later stage to book
        // OZ-TP-03 UpdateTpStage UTC013
        // [UTC013] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Stage 301 of this doctor's plan is in progress
        //   Stage 302 is cancelled
        // Input: StageId=301
        //   NextStageScheduledDate=21/11/2026
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Next treatment stage not found."
        [Fact]
        public async Task UpdateStageAsync_ShouldThrow_WhenNoNextStage()
        {
            _stage2.StageStatus = TreatmentPlanConstants.StageStatus.Cancelled;

            var act = () => _service.UpdateStageAsync(PlanId, 301, new UpdateTreatmentStageRequest { NextStageScheduledDate = Today.AddDays(7) }, DoctorUserId);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.NextStageNotFound);
        }
    }

    [Trait("Tab", "OZ-TP-04")]
    public class CompleteTpStageTests : TreatmentPlanTestBase
    {
        // the stage is done by this doctor, the plan goes on
        // OZ-TP-04 CompleteTpStage UTC014
        // [UTC014] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is in progress
        //   Stage 301 is in progress
        // Input: StageId=301
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CompleteStageAsync_ShouldCompleteStage()
        {
            InProgress(_stage1);

            var result = await _service.CompleteStageAsync(PlanId, 301, null, DoctorUserId);

            _stage1.StageStatus.Should().Be(TreatmentPlanConstants.StageStatus.Completed);
            _stage1.PerformedByDoctorId.Should().Be(5);
            _stage1.ActualDate.Should().Be(Today);
            _plan.Status.Should().Be(TreatmentPlanConstants.InProgress);
            result.ProgressPercent.Should().Be(50m);
        }

        // finishing the last stage completes the plan
        // OZ-TP-04 CompleteTpStage UTC015
        // [UTC015] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is in progress
        //   Stage 301 is done, stage 302 is in progress
        //   Stage 302 is estimated at 2,000,000
        // Input: StageId=302
        //   ActualCost=2500000
        //   Notes="Doi loai su"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CompleteStageAsync_ShouldCompletePlan_WhenLastStage()
        {
            _stage1.StageStatus = TreatmentPlanConstants.StageStatus.Completed;
            InProgress(_stage2);

            await _service.CompleteStageAsync(PlanId, 302, new CompleteTreatmentStageRequest { ActualCost = 2500000, Notes = "Doi loai su" }, DoctorUserId);

            _plan.Status.Should().Be(TreatmentPlanConstants.Completed);
            _stage2.ActualCost.Should().Be(2500000);
        }

        // the plan is not in progress
        // OZ-TP-04 CompleteTpStage UTC016
        // [UTC016] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is approved
        //   No stage has started
        // Input: StageId=301
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Cannot complete this stage because the plan is not in progress."
        [Fact]
        public async Task CompleteStageAsync_ShouldThrow_WhenPlanNotInProgress()
        {
            var act = () => _service.CompleteStageAsync(PlanId, 301, null, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.PlanNotInProgress);
        }

        // the stage has not started
        // OZ-TP-04 CompleteTpStage UTC017
        // [UTC017] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is in progress
        //   Stage 301 is in progress, stage 302 has not started
        // Input: StageId=302
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Cannot update or complete this stage because it is not in progress."
        [Fact]
        public async Task CompleteStageAsync_ShouldThrow_WhenStageNotInProgress()
        {
            InProgress(_stage1);

            var act = () => _service.CompleteStageAsync(PlanId, 302, null, DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.StageNotInProgress);
        }
    }

    [Trait("Tab", "OZ-TP-05")]
    public class CreateTreatmentPlanTests : TreatmentPlanTestBase
    {
        private const long ExaminationId = 200;
        private readonly Examination _exam = new() { Id = ExaminationId, DoctorId = 5, PatientId = 3, ExaminationStatus = ExaminationConstants.InProgress };
        private TreatmentPlan? _saved;

        public CreateTreatmentPlanTests()
        {
            _planRepo.Setup(r => r.GetExaminationAsync(ExaminationId, It.IsAny<CancellationToken>())).ReturnsAsync(_exam);
            _serviceRepo.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Service>
            {
                new() { Id = 4, ServiceName = "Cao voi", ReferencePrice = 300000, IsActive = true },
                new() { Id = 5, ServiceName = "Tram rang", ReferencePrice = 500000, IsActive = true },
                new() { Id = 6, ServiceName = "Tay trang", ReferencePrice = 1500000, IsActive = false }
            });
            _planRepo.Setup(r => r.AddAsync(It.IsAny<TreatmentPlan>(), It.IsAny<CancellationToken>()))
                .Callback<TreatmentPlan, CancellationToken>((p, _) => _saved = p);
            _planRepo.Setup(r => r.GetByIdWithStagesAsync(0, It.IsAny<CancellationToken>())).ReturnsAsync(() => _saved);
        }

        private static CreateTreatmentPlanRequest Plan(params CreateTreatmentPlanStageRequest[] stages) => new()
        {
            PlanName = " Dieu tri nha chu ",
            Stages = stages.ToList()
        };

        private static CreateTreatmentPlanStageRequest Stage(int serviceId, decimal? cost = null, DateOnly? date = null) => new()
        {
            ServiceId = serviceId,
            ScheduledDate = date
        };

        // a draft plan with two stages; the cost comes from the price list, a content left out stays empty
        // OZ-TP-05 CreateTreatmentPlan UTC018
        // [UTC018] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 200
        //   Services 4 and 5 are active
        //   Today is 14/11/2026
        // Input: ExaminationId=200
        //   PlanName=" Dieu tri nha chu "
        //   Stage 1: ServiceId=4
        //   Stage 2: ServiceId=5, ScheduledDate=21/11/2026
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateAsync_ShouldCreateDraftPlan()
        {
            var result = await _service.CreateAsync(ExaminationId, Plan(Stage(4), Stage(5, 450000, Today.AddDays(7))), DoctorUserId);

            result.Status.Should().Be(TreatmentPlanConstants.Draft);
            result.PlanName.Should().Be("Dieu tri nha chu");
            result.TotalStages.Should().Be(2);
            result.EstimatedTotalCost.Should().Be(800000);
            result.Stages[0].StageName.Should().BeNull();
            result.Stages[0].EstimatedCost.Should().Be(300000);
        }

        // the examination does not exist
        // OZ-TP-05 CreateTreatmentPlan UTC019
        // [UTC019] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Examination 999 does not exist
        // Input: ExaminationId=999
        //   Stage 1: ServiceId=4
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Examination not found"
        [Fact]
        public async Task CreateAsync_ShouldThrow_WhenExaminationNotFound()
        {
            var act = () => _service.CreateAsync(999, Plan(Stage(4)), DoctorUserId);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.MedicalRecordMessage.ExaminationNotFound);
        }

        // another doctor's examination
        // OZ-TP-05 CreateTreatmentPlan UTC020
        // [UTC020] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Examination 200 is done by another doctor
        // Input: ExaminationId=200
        //   Stage 1: ServiceId=4
        // Expected: Return: F
        //   Exception: ForbiddenException
        //   Log Message: "You can only work on the examinations you are performing"
        [Fact]
        public async Task CreateAsync_ShouldThrow_WhenNotExaminingDoctor()
        {
            _exam.DoctorId = 8;

            var act = () => _service.CreateAsync(ExaminationId, Plan(Stage(4)), DoctorUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.NotExaminingDoctor);
        }

        // a service that does not exist
        // OZ-TP-05 CreateTreatmentPlan UTC021
        // [UTC021] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 200
        //   Service 77 does not exist
        // Input: ExaminationId=200
        //   Stage 1: ServiceId=77
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Service not found"
        [Fact]
        public async Task CreateAsync_ShouldThrow_WhenServiceNotFound()
        {
            var act = () => _service.CreateAsync(ExaminationId, Plan(Stage(77)), DoctorUserId);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ServiceNotFound);
        }

        // a service no longer offered
        // OZ-TP-05 CreateTreatmentPlan UTC022
        // [UTC022] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 200
        //   Service 6 is inactive
        // Input: ExaminationId=200
        //   Stage 1: ServiceId=6
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This service is not available for booking"
        [Fact]
        public async Task CreateAsync_ShouldThrow_WhenServiceInactive()
        {
            var act = () => _service.CreateAsync(ExaminationId, Plan(Stage(6)), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ServiceInactive);
        }

        // OZ-TP-05 CreateTreatmentPlan UTC023
        // [UTC023] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 200
        //   Service 4 is in the price list at 300,000
        // Input: ExaminationId=200
        //   Stage 1: ServiceId=4 (no cost sent, the system takes it from the price list)
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CreateAsync_ShouldTakeCostFromPriceList_WhenClientSendsNoValidCost()
        {
            // The request has no estimated cost field: a cost of -1 cannot be sent, the server prices the stage itself
            var result = await _service.CreateAsync(ExaminationId, Plan(Stage(4, -1)), DoctorUserId);

            result.Stages.Should().ContainSingle().Which.EstimatedCost.Should().Be(300000);
        }

        // a later stage dated before the earlier one
        // OZ-TP-05 CreateTreatmentPlan UTC024
        // [UTC024] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   This doctor is examining examination 200
        //   Today is 14/11/2026
        // Input: ExaminationId=200
        //   Stage 1: ServiceId=4, ScheduledDate=21/11/2026
        //   Stage 2: ServiceId=5, ScheduledDate=20/11/2026
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Scheduled date is invalid. Please check again."
        [Fact]
        public async Task CreateAsync_ShouldThrow_WhenDatesGoBack()
        {
            var act = () => _service.CreateAsync(ExaminationId, Plan(Stage(4, null, Today.AddDays(7)), Stage(5, null, Today.AddDays(6))), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.ScheduledDateInvalid);
        }
    }

    // CancelTreatmentPlan: cancelling the plan frees the patient to book a new visit
    [Trait("Tab", "OZ-TP-CANCEL")]
    public class CancelTreatmentPlanTests : TreatmentPlanTestBase
    {
        private static readonly CancelTreatmentPlanRequest Request = new() { Reason = "Benh nhan doi y" };

        // the scheduled sessions and the visits booked for them are cancelled
        // OZ-TP-CANCEL CancelTreatmentPlan UTC049
        // [UTC049] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is approved
        //   Stages 301 and 302 have not started
        //   Stage 302 has a booked visit
        // Input: TreatmentPlanId=30
        //   Reason="Benh nhan doi y"
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task CancelAsync_ShouldCancelSessionAppointments()
        {
            var booked = new Appointment { Id = 900, TreatmentPlanStageId = _stage2.Id, Status = AppointmentConstants.ConfirmedStatus };
            IReadOnlyCollection<long>? asked = null;
            _planRepo.Setup(r => r.GetOpenSessionAppointmentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .Callback<IReadOnlyCollection<long>, CancellationToken>((ids, _) => asked = ids)
                .ReturnsAsync(new List<Appointment> { booked });

            await _service.CancelAsync(PlanId, Request, DoctorUserId, canViewAll: true);

            _plan.Status.Should().Be(TreatmentPlanConstants.Cancelled);
            asked.Should().BeEquivalentTo(new[] { _stage1.Id, _stage2.Id });
            booked.Status.Should().Be(AppointmentConstants.CancelledStatus);
            booked.CancellationReason.Should().Be(TreatmentPlanConstants.SessionAppointmentCancelReason);
            booked.CancelledByUserId.Should().Be(DoctorUserId);
            _planRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // a session being treated cannot be stopped, and no visit is touched
        // OZ-TP-CANCEL CancelTreatmentPlan UTC050
        // [UTC050] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is in progress
        //   Stage 301 is in progress
        // Input: TreatmentPlanId=30
        //   Reason="Benh nhan doi y"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "A treatment stage is still in progress. Please complete it before cancelling the plan."
        [Fact]
        public async Task CancelAsync_ShouldThrow_WhenStageInProgress()
        {
            InProgress(_stage1);

            var act = () => _service.CancelAsync(PlanId, Request, DoctorUserId, canViewAll: true);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.StageStillInProgress);
            _planRepo.Verify(r => r.GetOpenSessionAppointmentsAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
