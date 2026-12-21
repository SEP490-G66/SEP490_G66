using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.TreatmentPlans
{
    [Trait("Tab", "OZ-TP-08")]
    public class AssignedDoctorTests : TreatmentPlanTestBase
    {
        private const int ServiceId = 12;
        private const int SurgeonId = 7;

        public AssignedDoctorTests()
        {
            _plan.Status = TreatmentPlanConstants.Draft;
            _plan.CreatedByDoctor = new StaffProfile { Id = 5, FullName = "BS. Le Thu Ha" };
            _stage1.ServiceId = ServiceId;
            _stage2.ServiceId = ServiceId;
            _planRepo.Setup(r => r.IsInvoicedAsync(PlanId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
            _serviceRepo.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Service> { new() { Id = ServiceId, ServiceName = "Nho rang khon", IsActive = true, ReferencePrice = 500000, RequiredRoomType = RoomTypeConstants.MinorSurgery } });
        }

        private static UpdateTreatmentPlanRequest Request(int? firstDoctorId, int? secondDoctorId) => new()
        {
            PlanName = "Dieu tri",
            Stages = new List<UpdateTreatmentPlanStageRequest>
            {
                new() { Id = 301, ServiceId = ServiceId, AssignedDoctorId = firstDoctorId },
                new() { Id = 302, ServiceId = ServiceId, AssignedDoctorId = secondDoctorId }
            }
        };

        // a session with no doctor chosen is done by the planning doctor
        // OZ-TP-08 AssignedDoctor UTC034
        // [UTC034] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is a draft
        //   Its stages use service 12 (minor surgery)
        // Input: TreatmentPlanId=30
        //   Stage 301: AssignedDoctorId=null
        //   Stage 302: AssignedDoctorId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateAsync_ShouldAssignPlanningDoctor_WhenNoneChosen()
        {
            var result = await _service.UpdateAsync(PlanId, Request(null, null), DoctorUserId);

            _stage1.AssignedDoctorId.Should().Be(5);
            _stage2.AssignedDoctorId.Should().Be(5);
            result.Stages.Should().OnlyContain(s => s.AssignedDoctorId == 5 && s.AssignedDoctorName == "BS. Le Thu Ha");
        }

        // one session is given to another active doctor
        // OZ-TP-08 AssignedDoctor UTC035
        // [UTC035] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is a draft
        //   Doctor 7 is an active doctor
        // Input: TreatmentPlanId=30
        //   Stage 301: AssignedDoctorId=null
        //   Stage 302: AssignedDoctorId=7
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateAsync_ShouldKeepChosenDoctor_WhenDoctorIsActive()
        {
            _planRepo.Setup(r => r.GetActiveDoctorIdsAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<int> { SurgeonId });

            await _service.UpdateAsync(PlanId, Request(null, SurgeonId), DoctorUserId);

            _stage1.AssignedDoctorId.Should().Be(5);
            _stage2.AssignedDoctorId.Should().Be(SurgeonId);
        }

        // the chosen doctor is not an active doctor
        // OZ-TP-08 AssignedDoctor UTC036
        // [UTC036] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Plan 30 of this doctor is a draft
        //   Doctor 7 is not an active doctor
        // Input: TreatmentPlanId=30
        //   Stage 301: AssignedDoctorId=null
        //   Stage 302: AssignedDoctorId=7
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "The doctor chosen for a session is not an active doctor"
        [Fact]
        public async Task UpdateAsync_ShouldThrow_WhenChosenDoctorNotActive()
        {
            _planRepo.Setup(r => r.GetActiveDoctorIdsAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<int>());

            var act = () => _service.UpdateAsync(PlanId, Request(null, SurgeonId), DoctorUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.AssignedDoctorInvalid);
        }

        // a session saved before a doctor could be chosen shows the planning doctor
        // OZ-TP-08 AssignedDoctor UTC037
        // [UTC037] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   No doctor is assigned to the stages of plan 30
        // Input: TreatmentPlanId=30
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetDetailAsync_ShouldFallBackToPlanningDoctor_WhenSessionHasNoDoctor()
        {
            var result = await _service.GetDetailAsync(PlanId, "receptionist-user", canViewAll: true);

            result.Stages.Should().OnlyContain(s => s.AssignedDoctorId == 5 && s.AssignedDoctorName == "BS. Le Thu Ha");
        }

        // an unknown service
        // OZ-TP-08 AssignedDoctor UTC038
        // [UTC038] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user"
        //   Service 999 does not exist
        // Input: ServiceId=999
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Service not found"
        [Fact]
        public async Task GetDoctorOptionsAsync_ShouldThrow_WhenServiceNotFound()
        {
            _serviceRepo.Setup(r => r.GetByIdsAsync(It.IsAny<IEnumerable<int>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Service>());

            var act = () => _service.GetDoctorOptionsAsync(999);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.AppointmentMessage.ServiceNotFound);
        }
    }
}
