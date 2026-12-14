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
    // The minor surgery room after the examination: "Bắt đầu" -> procedures -> "Hoàn thành" (visit COMPLETED, paid once)
    [Trait("Tab", "OZ-MS-01")]
    public class MinorSurgeryServiceTests
    {
        private const string SurgeonUserId = "surgeon-user";
        private const int SurgeonId = 5;
        private const long EntryId = 40;
        private const long AppointmentId = 77;

        private readonly Mock<IMinorSurgeryRepository> _repo = new();
        private readonly Mock<IAuditLogService> _audit = new();
        private readonly Mock<ICatalogRepository> _catalog = new();
        private readonly Mock<ICashierService> _cashier = new();
        private readonly MinorSurgeryService _service;
        private readonly QueueEntry _entry;
        private readonly List<MinorSurgeryProcedure> _saved = new();
        private List<MinorSurgeryProcedure> _added = new();

        public MinorSurgeryServiceTests()
        {
            _service = new MinorSurgeryService(_repo.Object, _audit.Object, _catalog.Object, _cashier.Object);
            _entry = new QueueEntry
            {
                Id = EntryId,
                AppointmentId = AppointmentId,
                QueueType = QueueConstants.MinorSurgeryType,
                AssignedStaffId = SurgeonId,
                Status = QueueConstants.Attended,
                CreatedAt = ClinicClock.UtcNow,
                Appointment = new Appointment
                {
                    Id = AppointmentId,
                    PatientId = 3,
                    Status = AppointmentConstants.InServiceStatus,
                    AppointmentDate = DateOnly.FromDateTime(ClinicClock.Today),
                    Examination = new Examination { Id = 50, AppointmentId = AppointmentId, ExaminationStatus = "Locked" }
                }
            };
            _repo.Setup(r => r.GetStaffProfileIdByUserIdAsync(SurgeonUserId, It.IsAny<CancellationToken>())).ReturnsAsync(SurgeonId);
            _repo.Setup(r => r.GetTrackedEntryAsync(EntryId, It.IsAny<CancellationToken>())).ReturnsAsync(_entry);
            _repo.Setup(r => r.GetTrackedProceduresAsync(EntryId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _saved.ToList());
            _repo.Setup(r => r.AddProceduresAsync(It.IsAny<IEnumerable<MinorSurgeryProcedure>>(), It.IsAny<CancellationToken>()))
                .Callback<IEnumerable<MinorSurgeryProcedure>, CancellationToken>((p, _) => _added = p.ToList())
                .Returns(Task.CompletedTask);
            _catalog.Setup(c => c.GetProceduresAsync(true, It.IsAny<CancellationToken>())).ReturnsAsync(new List<ProcedureCatalogItem>
            {
                new() { Id = 1, Name = "Nhổ răng khôn", Price = 1_500_000m, IsActive = true },
                new() { Id = 2, Name = "Khâu vết thương", Price = 200_000m, IsActive = true }
            });
        }

        // UTCID01 (N): the patient marked present is taken in
        [Fact]
        public async Task StartAsync_ShouldStart_WhenAttended()
        {
            var result = await _service.StartAsync(EntryId, SurgeonUserId);

            result.Status.Should().Be(QueueConstants.InProgress);
            _entry.StartedAt.Should().NotBeNull();
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (A): "Bắt đầu" before "Có mặt"
        [Theory]
        [InlineData(QueueConstants.Waiting)]
        [InlineData(QueueConstants.Called)]
        public async Task StartAsync_ShouldThrow_WhenNotMarkedPresent(string status)
        {
            _entry.Status = status;

            var act = () => _service.StartAsync(EntryId, SurgeonUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.QueueMessage.AttendBeforeStart);
        }

        // UTCID03 (A): another doctor's patient of the surgery queue
        [Fact]
        public async Task StartAsync_ShouldThrow_WhenNotTheSurgeon()
        {
            _entry.AssignedStaffId = 99;

            var act = () => _service.StartAsync(EntryId, SurgeonUserId);

            (await act.Should().ThrowAsync<ForbiddenException>()).Which.Message.Should().Be(ErrorConstants.MinorSurgeryMessage.NotYourPatient);
        }

        // UTCID04 (A): an entry of the examination queue is not served here
        [Fact]
        public async Task StartAsync_ShouldThrow_WhenNotMinorSurgeryEntry()
        {
            _entry.QueueType = QueueConstants.ExaminationType;

            var act = () => _service.StartAsync(EntryId, SurgeonUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.MinorSurgeryMessage.NotMinorSurgery);
        }

        // UTCID05 (N): same rules as a treatment session: a name of the list takes the list's name and price, a typed one its own
        [Fact]
        public async Task SaveProceduresAsync_ShouldPriceFromCatalog_WhenNameMatches()
        {
            _entry.Status = QueueConstants.InProgress;

            var result = await _service.SaveProceduresAsync(EntryId, new SaveMinorSurgeryProceduresRequest
            {
                Procedures = new List<TreatmentProcedureRequest>
                {
                    new() { Name = "  nhổ RĂNG khôn ", UnitPrice = 1m, Description = "Răng 38" },
                    new() { Name = "Rạch áp xe", UnitPrice = 300_000m }
                }
            }, SurgeonUserId);

            _added.Should().HaveCount(2);
            _added[0].Name.Should().Be("Nhổ răng khôn");
            _added[0].UnitPrice.Should().Be(1_500_000m);
            _added[0].ProcedureCatalogItemId.Should().Be(1);
            _added[0].Description.Should().Be("Răng 38");
            _added[1].ProcedureCatalogItemId.Should().BeNull();
            _added[1].UnitPrice.Should().Be(300_000m);
            _added.Should().OnlyContain(p => p.AppointmentId == AppointmentId && p.QueueEntryId == EntryId && p.StaffProfileId == SurgeonId);
            result.Total.Should().Be(1_800_000m);
        }

        // UTCID06 (A): a procedure the list lacks needs its price
        [Fact]
        public async Task SaveProceduresAsync_ShouldThrow_WhenTypedProcedureHasNoPrice()
        {
            _entry.Status = QueueConstants.InProgress;

            var act = () => _service.SaveProceduresAsync(EntryId, new SaveMinorSurgeryProceduresRequest
            {
                Procedures = new List<TreatmentProcedureRequest> { new() { Name = "Rạch áp xe" } }
            }, SurgeonUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.TreatmentPlanMessage.ProcedurePriceRequired);
        }

        // UTCID07 (A): procedures are recorded only while the surgery is in progress
        [Fact]
        public async Task SaveProceduresAsync_ShouldThrow_WhenNotStarted()
        {
            var act = () => _service.SaveProceduresAsync(EntryId, new SaveMinorSurgeryProceduresRequest(), SurgeonUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.MinorSurgeryMessage.NotInProgress);
        }

        // UTCID08 (N): "Hoàn thành": entry COMPLETED, visit COMPLETED, the procedures go on the visit invoice, audited
        [Fact]
        public async Task CompleteAsync_ShouldCompleteVisitAndChargeProcedures()
        {
            _entry.Status = QueueConstants.InProgress;
            _saved.Add(new MinorSurgeryProcedure { Id = 1, QueueEntryId = EntryId, AppointmentId = AppointmentId, Name = "Nhổ răng khôn", UnitPrice = 1_500_000m, SortOrder = 1 });

            var result = await _service.CompleteAsync(EntryId, SurgeonUserId);

            result.Status.Should().Be(QueueConstants.Completed);
            result.AppointmentStatus.Should().Be(AppointmentConstants.CompletedStatus);
            _entry.CompletedAt.Should().NotBeNull();
            _cashier.Verify(c => c.AddMinorSurgeryChargesAsync(AppointmentId, 3,
                It.Is<IReadOnlyList<MinorSurgeryProcedure>>(p => p.Count == 1 && p[0].UnitPrice == 1_500_000m), SurgeonUserId, It.IsAny<CancellationToken>()), Times.Once);
            _audit.Verify(a => a.LogAsync(AuditConstants.MinorSurgeryCompleted, AuditConstants.AppointmentEntity, AppointmentId.ToString(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<string?>()), Times.Once);
        }

        // UTCID09 (A): nothing recorded: not finished
        [Fact]
        public async Task CompleteAsync_ShouldThrow_WhenNoProcedures()
        {
            _entry.Status = QueueConstants.InProgress;

            var act = () => _service.CompleteAsync(EntryId, SurgeonUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.MinorSurgeryMessage.NoProcedures);
            _entry.Appointment.Status.Should().Be(AppointmentConstants.InServiceStatus);
        }

        // UTCID10 (A): the surgery must be started first
        [Fact]
        public async Task CompleteAsync_ShouldThrow_WhenNotStarted()
        {
            var act = () => _service.CompleteAsync(EntryId, SurgeonUserId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.MinorSurgeryMessage.NotInProgress);
            _cashier.Verify(c => c.AddMinorSurgeryChargesAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<IReadOnlyList<MinorSurgeryProcedure>>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }

    // The surgery procedures go on the SAME visit invoice as the exam fee and imaging; the patient pays once
    [Trait("Tab", "OZ-MS-02")]
    public class MinorSurgeryChargeTests
    {
        private readonly Mock<ICashierRepository> _repo = new();
        private readonly CashierService _service;

        public MinorSurgeryChargeTests()
        {
            _service = new CashierService(_repo.Object, new Mock<ICashSessionRepository>().Object, new Mock<IAuditLogService>().Object);
        }

        private static List<MinorSurgeryProcedure> Procedures() => new()
        {
            new() { Id = 11, Name = "Nhổ răng khôn", Description = "Răng 38", UnitPrice = 1_500_000m, SortOrder = 1 },
            new() { Id = 12, Name = "Khâu vết thương", UnitPrice = 200_000m, SortOrder = 2 }
        };

        // UTCID01 (N): lines join the visit invoice opened at check-in (exam fee), totals follow
        [Fact]
        public async Task AddMinorSurgeryChargesAsync_ShouldAddLinesToVisitInvoice()
        {
            var invoice = new Invoice
            {
                Id = 1,
                AppointmentId = 77,
                Notes = CashierConstants.ExamFeeInvoiceNote,
                PaymentStatus = InvoiceConstants.Unpaid,
                Items = new List<InvoiceItem> { new() { ServiceName = "Khám", Amount = 150_000m, UnitPrice = 150_000m, Quantity = 1, SortOrder = 0 } }
            };
            _repo.Setup(r => r.GetTrackedVisitInvoiceAsync(77, It.IsAny<CancellationToken>())).ReturnsAsync(invoice);

            await _service.AddMinorSurgeryChargesAsync(77, 3, Procedures(), "surgeon");

            invoice.Items.Should().HaveCount(3);
            invoice.Items.Where(i => i.MinorSurgeryProcedureId != null).Select(i => i.MinorSurgeryProcedureId).Should().Equal(11L, 12L);
            invoice.TotalAmount.Should().Be(1_850_000m);
            invoice.FinalAmount.Should().Be(1_850_000m);
            _repo.Verify(r => r.AddInvoiceAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()), Times.Never);
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (B): no invoice yet for the visit: one is opened (a visit invoice, its booked services join it at the desk)
        [Fact]
        public async Task AddMinorSurgeryChargesAsync_ShouldOpenVisitInvoice_WhenNone()
        {
            Invoice? added = null;
            _repo.Setup(r => r.AddInvoiceAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()))
                .Callback<Invoice, CancellationToken>((i, _) => added = i)
                .Returns(Task.CompletedTask);

            await _service.AddMinorSurgeryChargesAsync(77, 3, Procedures(), "surgeon");

            added.Should().NotBeNull();
            added!.AppointmentId.Should().Be(77);
            added.Notes.Should().Be(CashierConstants.MinorSurgeryInvoiceNote);
            added.TotalAmount.Should().Be(1_700_000m);
            VisitCharges.OpenedDuringVisit(added).Should().BeTrue();
        }

        // UTCID03 (N): the booked services are still added once the visit is over (surgery lines are not booked services)
        [Fact]
        public void MissingBookedLines_ShouldIgnoreSurgeryLines()
        {
            var appointment = new Appointment
            {
                ServiceItems = new List<AppointmentServiceItem> { new() { Id = 1, ServiceId = 4, PriceAtBooking = 150_000m } }
            };
            var invoice = new Invoice
            {
                Notes = CashierConstants.MinorSurgeryInvoiceNote,
                Items = new List<InvoiceItem> { new() { ServiceId = 4, MinorSurgeryProcedureId = 11, Amount = 1m } }
            };

            VisitCharges.MissingBookedLines(appointment, invoice, null).Should().ContainSingle().Which.ServiceId.Should().Be(4);
        }
    }

    // The doctor of the minor surgery room sees the patients sent to it in the same doctor's queue
    [Trait("Tab", "OZ-MS-03")]
    public class DoctorRoomMinorSurgeryTests
    {
        private const string DoctorUserId = "surgeon-user";
        private readonly Mock<IQueueRepository> _repo = new();
        private readonly DoctorRoomService _service;

        public DoctorRoomMinorSurgeryTests()
        {
            _service = new DoctorRoomService(_repo.Object);
            _repo.Setup(r => r.GetStaffProfileIdByUserIdAsync(DoctorUserId, It.IsAny<CancellationToken>())).ReturnsAsync(5);
            _repo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.ExaminationType, null, 5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>());
            _repo.Setup(r => r.GetActiveEntriesAsync(QueueConstants.MinorSurgeryType, null, 5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<QueueEntry>
                {
                    new()
                    {
                        Id = 40, AppointmentId = 77, QueueType = QueueConstants.MinorSurgeryType, Status = QueueConstants.InProgress,
                        Appointment = new Appointment { Id = 77, Status = AppointmentConstants.InServiceStatus, Patient = new Patient { FullName = "P" } }
                    }
                });
            _repo.Setup(r => r.GetMinorSurgeryProceduresAsync(It.IsAny<IReadOnlyCollection<long>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<MinorSurgeryProcedure> { new() { Id = 1, QueueEntryId = 40, Name = "Nhổ răng khôn", UnitPrice = 1_500_000m } });
            _repo.Setup(r => r.GetCompletedTodayAsync(It.IsAny<string>(), 5, It.IsAny<CancellationToken>())).ReturnsAsync(new List<QueueEntry>());
        }

        // UTCID01 (N): the surgery patient is listed with its queue type and the procedures recorded so far
        [Fact]
        public async Task GetAsync_ShouldListSurgeryPatientsWithProcedures()
        {
            var room = await _service.GetAsync(DoctorUserId);

            var row = room.Queue.Should().ContainSingle().Subject;
            row.QueueType.Should().Be(QueueConstants.MinorSurgeryType);
            row.Procedures.Should().ContainSingle().Which.UnitPrice.Should().Be(1_500_000m);
        }
    }
}
