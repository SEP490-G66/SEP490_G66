using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Appointments
{
    // GetWaitingList
    [Trait("Tab", "OZ-APPT-09")]
    public class GetWaitingListTests : AppointmentQueueTestBase
    {
        // OZ-APPT-09 GetWaitingList UTC036
        // [UTC036] Type: Normal
        // Pre-conditions: Can connect with server
        //   2 patients waiting today
        // Input: DoctorId=null
        //   DoctorUserId=null
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task GetWaitingListAsync_ShouldKeepNormalOrderForPatientBackFromXRay()
        {
            // Arrange:
            // Patient 1: Booked on-time patient
            var onTimePatient = new Appointment
            {
                Id = 1,
                PatientId = 101,
                Patient = new Patient { FullName = "Nguyen Van A" },
                DoctorId = DoctorId,
                AppointmentType = AppointmentConstants.BookedType,
                AppointmentDate = Today,
                TimeSlotStart = new TimeOnly(8, 0),
                Status = AppointmentConstants.CheckedInStatus,
                Priority = PriorityConstants.Normal,
                CheckInAt = DateTimeOffset.UtcNow.AddMinutes(-30)
            };

            // Patient 2: Returning patient from X-ray (has Examination record)
            var returnPatient = new Appointment
            {
                Id = 2,
                PatientId = 102,
                Patient = new Patient { FullName = "Tran Thi Return" },
                DoctorId = DoctorId,
                AppointmentType = AppointmentConstants.BookedType,
                AppointmentDate = Today,
                TimeSlotStart = new TimeOnly(8, 30),
                Status = AppointmentConstants.CheckedInStatus,
                Priority = PriorityConstants.Normal,
                CheckInAt = DateTimeOffset.UtcNow.AddMinutes(-20),
                Examination = new Examination
                {
                    Id = 50,
                    AppointmentId = 2,
                    PatientId = 102,
                    DoctorId = DoctorId,
                    ExaminationStatus = ExaminationConstants.InProgress
                }
            };

            _appointmentRepoMock
                .Setup(r => r.GetWaitingAppointmentsAsync(Today, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Appointment> { onTimePatient, returnPatient });

            // Act
            var result = await _service.GetWaitingListAsync(null, null);

            // Assert:
            result.Should().HaveCount(2);
            // Booked earlier comes first; the patient back from the X-ray is only labelled
            result[0].AppointmentId.Should().Be(1);
            result[0].IsPriorityReturn.Should().BeFalse();
            result[0].Position.Should().Be(1);

            result[1].AppointmentId.Should().Be(2);
            result[1].IsPriorityReturn.Should().BeTrue();
            result[1].Position.Should().Be(2);
        }
    }
}
