using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Queue
{
    // The receptionist changes the priority of a patient waiting in a queue (examination, imaging, minor surgery)
    [Trait("Tab", "OZ-Q-PRIORITY")]
    public class ChangePriorityTests
    {
        private readonly Mock<IQueueRepository> _repo = new();
        private readonly Mock<IAuditLogService> _audit = new();
        private readonly QueueService _service;

        public ChangePriorityTests()
        {
            var rooms = new Mock<IRoomRepository>();
            _service = new QueueService(_repo.Object, rooms.Object, new Mock<ILogger<QueueService>>().Object, auditLogService: _audit.Object);
            _repo.Setup(r => r.TryUpdatePriorityAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
        }

        private QueueEntry Given(string queueType = QueueConstants.ExaminationType, string status = QueueConstants.Waiting, int priority = 0)
        {
            var entry = new QueueEntry
            {
                Id = 7, AppointmentId = 70, QueueType = queueType, QueueNumber = 3, Status = status, Priority = priority,
                CreatedAt = ClinicClock.UtcNow,
                Appointment = new Appointment { Id = 70, Patient = new Patient { FullName = "Nguyen Van A", PatientCode = "BN001" } }
            };
            _repo.Setup(r => r.GetByIdAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(entry);
            return entry;
        }

        private static SetPriorityRequest Request(int? priority, string? reason) => new() { Priority = priority, Reason = reason };

        // UTCID01 (N): a waiting patient of the examination queue becomes Ưu tiên; the visit follows and the change is audited
        [Fact]
        public async Task ShouldRaisePriority_OfWaitingExamPatient_AndAudit()
        {
            Given();

            var result = await _service.ChangePriorityAsync(7, Request(PriorityConstants.High, "  Người cao tuổi  "), byReceptionist: true);

            result.Priority.Should().Be(PriorityConstants.High);
            result.PriorityReason.Should().Be("Người cao tuổi");
            _repo.Verify(r => r.TryUpdatePriorityAsync(7, PriorityConstants.High, "Người cao tuổi", It.IsAny<CancellationToken>()), Times.Once);
            _repo.Verify(r => r.UpdateAppointmentPriorityAsync(70, PriorityConstants.High, "Người cao tuổi", It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Once);
            _audit.Verify(a => a.LogAsync(AuditConstants.QueuePriorityChanged, AuditConstants.QueueEntryEntity, "7",
                It.IsAny<object?>(), It.IsAny<object?>(), "Người cao tuổi"), Times.Once);
        }

        // UTCID02 (N): a skipped patient of the minor surgery queue can be made Khẩn cấp; the visit's priority is left alone
        [Fact]
        public async Task ShouldChangeSkippedSurgeryEntry_WithoutTouchingTheVisit()
        {
            Given(QueueConstants.MinorSurgeryType, QueueConstants.Skipped);

            var result = await _service.ChangePriorityAsync(7, Request(PriorityConstants.Urgent, "Chảy máu"), byReceptionist: true);

            result.Priority.Should().Be(PriorityConstants.Urgent);
            _repo.Verify(r => r.UpdateAppointmentPriorityAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTimeOffset>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID03 (N): the imaging queue holds one entry per order: every waiting entry of the visit moves together
        [Fact]
        public async Task ShouldMoveEveryWaitingImagingEntryOfTheVisit()
        {
            Given(QueueConstants.ImagingType);
            _repo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ImagingType, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>
                {
                    new() { Id = 7, AppointmentId = 70, Status = QueueConstants.Waiting },
                    new() { Id = 8, AppointmentId = 70, Status = QueueConstants.Waiting },
                    new() { Id = 9, AppointmentId = 71, Status = QueueConstants.Waiting }
                });

            await _service.ChangePriorityAsync(7, Request(PriorityConstants.High, "Trẻ nhỏ"), byReceptionist: true);

            _repo.Verify(r => r.TryUpdatePriorityAsync(8, PriorityConstants.High, "Trẻ nhỏ", It.IsAny<CancellationToken>()), Times.Once);
            _repo.Verify(r => r.TryUpdatePriorityAsync(9, It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID04 (N): back to Thường still needs a reason (audited), and the row keeps no reason
        [Fact]
        public async Task ShouldLowerToNormal_KeepingNoReasonOnTheRow()
        {
            Given(priority: PriorityConstants.High);

            var result = await _service.ChangePriorityAsync(7, Request(PriorityConstants.Normal, "Nhập nhầm"), byReceptionist: true);

            result.Priority.Should().Be(PriorityConstants.Normal);
            result.PriorityReason.Should().BeNull();
            _repo.Verify(r => r.TryUpdatePriorityAsync(7, PriorityConstants.Normal, null, It.IsAny<CancellationToken>()), Times.Once);
            _audit.Verify(a => a.LogAsync(AuditConstants.QueuePriorityChanged, It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), "Nhập nhầm"), Times.Once);
        }

        // UTCID05 (A): only the receptionist changes the priority
        [Fact]
        public async Task ShouldRefuse_WhenNotReceptionist()
        {
            Given();

            var act = () => _service.ChangePriorityAsync(7, Request(PriorityConstants.High, "Người cao tuổi"), byReceptionist: false);

            await act.Should().ThrowAsync<ForbiddenException>().WithMessage(ErrorConstants.QueueMessage.PriorityOnlyReceptionist);
            _repo.Verify(r => r.TryUpdatePriorityAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID06 (A): called, in the room, being served, at imaging or done: no place in line to change
        [Theory]
        [InlineData(QueueConstants.Called)]
        [InlineData(QueueConstants.Attended)]
        [InlineData(QueueConstants.InProgress)]
        [InlineData(QueueConstants.Paused)]
        [InlineData(QueueConstants.Completed)]
        public async Task ShouldRefuse_WhenNotWaiting(string status)
        {
            Given(status: status);

            var act = () => _service.ChangePriorityAsync(7, Request(PriorityConstants.High, "Người cao tuổi"), byReceptionist: true);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.QueueMessage.PriorityOnlyWaiting);
        }

        // UTCID07 (A): called by the doctor at the same moment: the update finds no waiting entry
        [Fact]
        public async Task ShouldRefuse_WhenCalledMeanwhile()
        {
            Given();
            _repo.Setup(r => r.TryUpdatePriorityAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            var act = () => _service.ChangePriorityAsync(7, Request(PriorityConstants.High, "Người cao tuổi"), byReceptionist: true);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.QueueMessage.PriorityOnlyWaiting);
            _audit.Verify(a => a.LogAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Never);
        }

        // UTCID08 (A): a reason is required, whatever the level
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task ShouldRefuse_WithoutReason(string? reason)
        {
            Given();

            var act = () => _service.ChangePriorityAsync(7, Request(PriorityConstants.High, reason), byReceptionist: true);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.QueueMessage.PriorityChangeReasonRequired);
        }

        // UTCID09 (A): a reason longer than 500 characters
        [Fact]
        public async Task ShouldRefuse_ReasonTooLong()
        {
            Given();

            var act = () => _service.ChangePriorityAsync(7, Request(PriorityConstants.High, new string('a', 501)), byReceptionist: true);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.QueueMessage.PriorityReasonTooLong);
        }

        // UTCID10 (A): only Thường (0), Ưu tiên (1) and Khẩn cấp (2)
        [Theory]
        [InlineData(null)]
        [InlineData(-1)]
        [InlineData(3)]
        public async Task ShouldRefuse_UnknownLevel(int? priority)
        {
            Given();

            var act = () => _service.ChangePriorityAsync(7, Request(priority, "Người cao tuổi"), byReceptionist: true);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.AppointmentMessage.PriorityInvalid);
        }

        // UTCID11 (A): a number of an earlier day is history
        [Fact]
        public async Task ShouldRefuse_EntryOfAnotherDay()
        {
            var entry = Given();
            entry.CreatedAt = ClinicClock.UtcNow.AddDays(-1);

            var act = () => _service.ChangePriorityAsync(7, Request(PriorityConstants.High, "Người cao tuổi"), byReceptionist: true);

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.QueueMessage.NotInTodayQueue);
        }

        // UTCID12 (A): unknown number
        [Fact]
        public async Task ShouldRefuse_UnknownEntry()
        {
            var act = () => _service.ChangePriorityAsync(99, Request(PriorityConstants.High, "Người cao tuổi"), byReceptionist: true);

            await act.Should().ThrowAsync<NotFoundException>();
        }

        // UTCID13 (N): imaging and minor surgery queues: higher priority first, then missed calls, then the queue number
        [Fact]
        public async Task GetQueueEntriesAsync_ShouldOrderByPriorityThenNumber()
        {
            _repo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ImagingType, null, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>
                {
                    new() { Id = 1, QueueNumber = 1, Status = QueueConstants.Waiting, Priority = 0 },
                    new() { Id = 2, QueueNumber = 2, Status = QueueConstants.Skipped, Priority = 1, SkipCount = 1 },
                    new() { Id = 3, QueueNumber = 3, Status = QueueConstants.Waiting, Priority = 2 },
                    new() { Id = 4, QueueNumber = 4, Status = QueueConstants.Waiting, Priority = 1 },
                    new() { Id = 5, QueueNumber = 0, Status = QueueConstants.Waiting, Priority = 0 }
                });

            var result = await _service.GetQueueEntriesAsync(QueueConstants.ImagingType, null, includePatientDetails: true);

            result.Select(x => x.Id).Should().Equal(3, 4, 2, 5, 1);
        }

        // UTCID14 (N): the examination queue (call next, waiting list) also puts the higher priority first
        [Fact]
        public void WaitingOrder_ShouldPutHigherPriorityFirst()
        {
            var today = DateOnly.FromDateTime(ClinicClock.Today);
            Appointment WalkIn(long id, int priority, int minute) => new()
            {
                Id = id, AppointmentType = AppointmentConstants.WalkInType, AppointmentDate = today, Priority = priority,
                CheckInAt = ClinicClock.UtcNow.AddMinutes(minute)
            };
            var list = new List<Appointment> { WalkIn(1, 0, 1), WalkIn(2, 2, 3), WalkIn(3, 1, 2), WalkIn(4, 0, 0) };

            var sorted = WaitingOrder.Sort(list, a => a, _ => 0, 15);

            sorted.Select(a => a.Id).Should().Equal(2, 3, 4, 1);
        }

        // UTCID15 (N): the reason shown is the entry's own, or the visit's when the entry took the visit's priority
        [Fact]
        public void PriorityReasonOf_ShouldPreferTheEntryReason()
        {
            var visit = new Appointment { Priority = 1, PriorityReason = "Thai phụ" };

            QueueOrder.PriorityReasonOf(new QueueEntry { Priority = 1, PriorityReason = "Đau nhiều", Appointment = visit }).Should().Be("Đau nhiều");
            QueueOrder.PriorityReasonOf(new QueueEntry { Priority = 1, Appointment = visit }).Should().Be("Thai phụ");
            QueueOrder.PriorityReasonOf(new QueueEntry { Priority = 2, Appointment = visit }).Should().BeNull();
            QueueOrder.PriorityReasonOf(new QueueEntry { Priority = 0, PriorityReason = "x", Appointment = visit }).Should().BeNull();
        }
    }
}
