using FluentAssertions;
using Moq;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Examinations
{
    // Services already on the examination: general exam (line 1) and scaling (line 2)
    public abstract class ExamServiceLinesTestBase : ExaminationWorkTestBase
    {
        protected readonly Service _exam1 = new() { Id = 1, ServiceName = "Kham tong quat", ReferencePrice = 0, EstimatedMinutes = 30, IsActive = true };
        protected readonly Service _scaling = new() { Id = 4, ServiceName = "Cao voi", ReferencePrice = 300000, EstimatedMinutes = 30, IsActive = true };
        protected readonly Service _filling = new() { Id = 5, ServiceName = "Tram rang", ReferencePrice = 500000, EstimatedMinutes = 45, IsActive = true };

        protected ExamServiceLinesTestBase()
        {
            _exam.Appointment.ServiceItems.Add(new AppointmentServiceItem { Id = 1, ServiceId = 1, Service = _exam1 });
            _exam.Appointment.ServiceItems.Add(new AppointmentServiceItem { Id = 2, ServiceId = 4, Service = _scaling, PriceAtBooking = 300000 });
            _examinationRepoMock.Setup(r => r.GetServiceAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(_exam1);
            _examinationRepoMock.Setup(r => r.GetServiceAsync(4, It.IsAny<CancellationToken>())).ReturnsAsync(_scaling);
            _examinationRepoMock.Setup(r => r.GetServiceAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(_filling);
        }
    }

    // UpdateExamService
    [Trait("Tab", "OZ-EXAM-04")]
    public class UpdateExamServiceTests : ExamServiceLinesTestBase
    {
        // the scaling line becomes a filling, with the price and time of the filling
        // OZ-EXAM-04 UpdateExamService UTC014
        // [UTC014] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has service items 1 and 2
        //   Service 5 is active
        // Input: ExaminationId=200
        //   ServiceItemId=2
        //   ServiceId=5
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateServiceAsync_ShouldChangeLineAndCopyPrice()
        {
            await _service.UpdateServiceAsync(DoctorUserId, ExaminationId, 2, new SaveExaminationServiceRequest { ServiceId = 5 });

            var line = _exam.Appointment.ServiceItems.Single(x => x.Id == 2);
            line.ServiceId.Should().Be(5);
            line.PriceAtBooking.Should().Be(500000);
            line.DurationMinutes.Should().Be(45);
            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // choosing what the line already is changes nothing
        // OZ-EXAM-04 UpdateExamService UTC015
        // [UTC015] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has service items 1 and 2
        // Input: ExaminationId=200
        //   ServiceItemId=2
        //   ServiceId=4
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task UpdateServiceAsync_ShouldDoNothing_WhenSameService()
        {
            await _service.UpdateServiceAsync(DoctorUserId, ExaminationId, 2, new SaveExaminationServiceRequest { ServiceId = 4 });

            _examinationRepoMock.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // the line is not in this appointment
        // OZ-EXAM-04 UpdateExamService UTC016
        // [UTC016] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has service items 1 and 2
        // Input: ExaminationId=200
        //   ServiceItemId=99
        //   ServiceId=5
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Service not found in this appointment"
        [Fact]
        public async Task UpdateServiceAsync_ShouldThrow_WhenLineNotFound()
        {
            var act = () => _service.UpdateServiceAsync(DoctorUserId, ExaminationId, 99, new SaveExaminationServiceRequest { ServiceId = 5 });

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ServiceItemNotFound);
        }

        // changing to a service that another line already has
        // OZ-EXAM-04 UpdateExamService UTC017
        // [UTC017] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has service items 1 and 2
        // Input: ExaminationId=200
        //   ServiceItemId=2
        //   ServiceId=1
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "This service is already in the appointment"
        [Fact]
        public async Task UpdateServiceAsync_ShouldThrow_WhenServiceAlreadyOnAnotherLine()
        {
            var act = () => _service.UpdateServiceAsync(DoctorUserId, ExaminationId, 2, new SaveExaminationServiceRequest { ServiceId = 1 });

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ServiceAlreadyAdded);
        }
    }

    // RemoveExamService
    [Trait("Tab", "OZ-EXAM-05")]
    public class RemoveExamServiceTests : ExamServiceLinesTestBase
    {
        // one of two lines is removed
        // OZ-EXAM-05 RemoveExamService UTC018
        // [UTC018] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has service items 1 and 2
        // Input: ExaminationId=200
        //   ServiceItemId=2
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task RemoveServiceAsync_ShouldRemoveLine()
        {
            var result = await _service.RemoveServiceAsync(DoctorUserId, ExaminationId, 2);

            result.Should().ContainSingle();
            _examinationRepoMock.Verify(r => r.RemoveServiceItem(It.Is<AppointmentServiceItem>(x => x.Id == 2)), Times.Once);
        }

        // the line is not in this appointment
        // OZ-EXAM-05 RemoveExamService UTC019
        // [UTC019] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   It has service items 1 and 2
        // Input: ExaminationId=200
        //   ServiceItemId=99
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Service not found in this appointment"
        [Fact]
        public async Task RemoveServiceAsync_ShouldThrow_WhenLineNotFound()
        {
            var act = () => _service.RemoveServiceAsync(DoctorUserId, ExaminationId, 99);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.ServiceItemNotFound);
        }

        // the last line cannot be removed
        // OZ-EXAM-05 RemoveExamService UTC020
        // [UTC020] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "doctor-user-1"
        //   This doctor is examining examination 200
        //   Only service item 1 is left
        // Input: ExaminationId=200
        //   ServiceItemId=1
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "An appointment must keep at least one service"
        [Fact]
        public async Task RemoveServiceAsync_ShouldThrow_WhenLastLine()
        {
            _exam.Appointment.ServiceItems.Remove(_exam.Appointment.ServiceItems.Single(x => x.Id == 2));

            var act = () => _service.RemoveServiceAsync(DoctorUserId, ExaminationId, 1);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.ExaminationMessage.CannotRemoveLastService);
        }
    }
}
