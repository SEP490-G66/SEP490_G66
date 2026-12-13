using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // OZ-CASH-03 CreateReceipt: the receptionist takes money for a walk-in visit inside an open cash session
    [Trait("Tab", "OZ-CASH-03")]
    public class CreateReceiptTests
    {
        private const int PatientId = 5;
        private const long VisitId = 100;
        private const string Receptionist = "rec-1";

        private readonly Mock<ICashierRepository> _repo = new();
        private readonly Mock<ICashSessionRepository> _sessions = new();
        private readonly Mock<IAppointmentService> _appointments = new();
        private readonly CashierService _service;
        private readonly Invoice _invoice = new()
        {
            Id = 80,
            InvoiceNumber = "INV-80",
            PatientId = PatientId,
            TotalAmount = 500_000m,
            FinalAmount = 500_000m,
            PaymentStatus = InvoiceConstants.Unpaid
        };

        public CreateReceiptTests()
        {
            _service = new CashierService(_repo.Object, _sessions.Object, new Mock<IAuditLogService>().Object, appointmentService: _appointments.Object);
            _repo.Setup(r => r.GetSessionsWaitingAtDeskAsync(PatientId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(new List<CashierWaitingSession>());
            _sessions.Setup(s => s.GetOpenByUserAsync(Receptionist, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashSession { OpenedByUserId = Receptionist, OpenedAt = DateTimeOffset.UtcNow.AddHours(-1) });
            _repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<CashierReceiptData>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<CashierReceiptData>> action, CancellationToken _) => action());
            _repo.Setup(r => r.GetPatientAsync(PatientId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashierPatientInfo { Id = PatientId, Code = "BN000211", Name = "Dinh Thu Ha" });
            _repo.Setup(r => r.GetTrackedVisitInvoiceAsync(VisitId, It.IsAny<CancellationToken>())).ReturnsAsync(_invoice);
            // The account is read again after saving: the receipt just made is then in it
            _repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() =>
                {
                    var account = new CashierAccountResponse
                    {
                        Patient = new CashierPatientInfo { Id = PatientId },
                        Visits = { new CashierVisitData { Id = VisitId, AppointmentId = VisitId, PatientId = PatientId, StartAt = "2026-12-12T09:00", Amount = 500_000m } }
                    };
                    var first = _invoice.Payments.FirstOrDefault(p => p.ReceiptCode != null);
                    if (first != null)
                    {
                        account.Receipts.Add(new CashierReceiptData
                        {
                            Id = first.ReceiptCode!,
                            PatientId = PatientId,
                            Status = first.PaymentStatus == PaymentConstants.Confirmed ? CashierConstants.ReceiptStatus.Confirmed : CashierConstants.ReceiptStatus.Pending
                        });
                    }
                    return new List<CashierAccountResponse> { account };
                });
        }

        private static CreateReceiptRequest Request(string method, params decimal[] amounts) => new()
        {
            PatientId = PatientId,
            PaymentMethod = method,
            Lines = amounts.Select(a => new CreateReceiptLineRequest { Kind = CashierConstants.LineKind.VisitService, VisitId = VisitId, Amount = a }).ToList()
        };

        // UTCID01 (N): cash is confirmed at once, counted on the invoice, and the visits waiting at the desk for a paid session are looked at
        [Fact]
        public async Task CreateReceiptAsync_ShouldConfirmCashAtOnce()
        {
            var result = await _service.CreateReceiptAsync(Request("cash ", 300_000m), Receptionist);

            var payment = _invoice.Payments.Should().ContainSingle().Subject;
            payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
            payment.PaymentMethod.Should().Be(PaymentConstants.Cash);
            payment.Purpose.Should().Be(PaymentConstants.PurposeRegular);
            payment.Amount.Should().Be(300_000m);
            payment.ReceiptCode.Should().StartWith(CashierConstants.ReceiptCodePrefix);
            payment.PaidAt.Should().NotBeNull();
            payment.ConfirmedByUserId.Should().Be(Receptionist);
            payment.CreatedByUserId.Should().Be(Receptionist);
            _invoice.PaidAmount.Should().Be(300_000m);
            _invoice.PaymentStatus.Should().Be(InvoiceConstants.PartiallyPaid);
            result.Id.Should().Be(payment.ReceiptCode);
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
            _repo.Verify(r => r.GetSessionsWaitingAtDeskAsync(PatientId, It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (N): a transfer waits for confirmation, is not counted yet, and releases nothing
        [Fact]
        public async Task CreateReceiptAsync_ShouldKeepTransferPending()
        {
            var request = Request(PaymentConstants.BankTransfer, 100_000m, 200_000m);
            request.TransactionReference = " FT123 ";
            request.Notes = " ghi chu ";

            await _service.CreateReceiptAsync(request, Receptionist);

            _invoice.Payments.Should().HaveCount(2);
            _invoice.Payments.Should().OnlyContain(p => p.PaymentStatus == PaymentConstants.Pending && p.PaidAt == null && p.ConfirmedByUserId == null);
            _invoice.Payments.Select(p => p.ReceiptCode).Distinct().Should().ContainSingle();
            // The transaction reference is unique, so only the first line carries it
            _invoice.Payments.First().TransactionReference.Should().Be("FT123");
            _invoice.Payments.First().Notes.Should().Be("ghi chu");
            _invoice.Payments.Last().TransactionReference.Should().BeNull();
            _invoice.Payments.Last().Notes.Should().BeNull();
            _invoice.PaidAmount.Should().Be(0m);
            _repo.Verify(r => r.GetSessionsWaitingAtDeskAsync(It.IsAny<int>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID03 (B): the amount equal to what is still owed is accepted
        [Fact]
        public async Task CreateReceiptAsync_ShouldAcceptAmountEqualToWhatIsOwed()
        {
            await _service.CreateReceiptAsync(Request(PaymentConstants.Cash, 500_000m), Receptionist);

            _invoice.PaymentStatus.Should().Be(InvoiceConstants.Paid);
        }

        // UTCID04 (B): one dong more than what is owed is refused and nothing is saved
        [Fact]
        public async Task CreateReceiptAsync_ShouldThrow_WhenAmountOverWhatIsOwed()
        {
            var act = () => _service.CreateReceiptAsync(Request(PaymentConstants.Cash, 500_001m), Receptionist);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.OverCeiling);
            _invoice.Payments.Should().BeEmpty();
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // UTCID05 (B): two lines of one visit together may not pass what is owed
        [Fact]
        public async Task CreateReceiptAsync_ShouldThrow_WhenLinesTogetherOverWhatIsOwed()
        {
            var act = () => _service.CreateReceiptAsync(Request(PaymentConstants.Cash, 300_000m, 200_001m), Receptionist);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.OverCeiling);
        }

        // UTCID06 (A): money is taken only in an open cash session
        [Fact]
        public async Task CreateReceiptAsync_ShouldThrow_WhenNoOpenSession()
        {
            var act = () => _service.CreateReceiptAsync(Request(PaymentConstants.Cash, 100_000m), "rec-2");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashSessionMessage.NoOpenSession);
            _invoice.Payments.Should().BeEmpty();
        }

        // UTCID07 (A): no user id means no session
        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task CreateReceiptAsync_ShouldThrow_WhenUserIdBlank(string userId)
        {
            var act = () => _service.CreateReceiptAsync(Request(PaymentConstants.Cash, 100_000m), userId);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashSessionMessage.NoOpenSession);
        }

        // UTCID08 (A): the patient does not exist
        [Fact]
        public async Task CreateReceiptAsync_ShouldThrow_WhenPatientNotFound()
        {
            var request = Request(PaymentConstants.Cash, 100_000m);
            request.PatientId = 999;

            var act = () => _service.CreateReceiptAsync(request, Receptionist);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.PatientNotFound);
        }

        // UTCID09 (A): a payment method that is not known
        [Theory]
        [InlineData("")]
        [InlineData("BITCOIN")]
        public async Task CreateReceiptAsync_ShouldThrow_WhenMethodInvalid(string method)
        {
            var act = () => _service.CreateReceiptAsync(Request(method, 100_000m), Receptionist);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.PaymentMessage.MethodInvalid);
        }

        // UTCID10 (A): a receipt with no line
        [Fact]
        public async Task CreateReceiptAsync_ShouldThrow_WhenNoLines()
        {
            var request = Request(PaymentConstants.Cash);

            var act = () => _service.CreateReceiptAsync(request, Receptionist);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.NoLines);
        }

        // UTCID11 (B): an amount must be a whole number above zero
        [Theory]
        [InlineData(0)]
        [InlineData(-1000)]
        [InlineData(1000.5)]
        public async Task CreateReceiptAsync_ShouldThrow_WhenAmountInvalid(double amount)
        {
            var act = () => _service.CreateReceiptAsync(Request(PaymentConstants.Cash, (decimal)amount), Receptionist);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.AmountInvalid);
        }

        // UTCID12 (A): a line kind that does not exist
        [Fact]
        public async Task CreateReceiptAsync_ShouldThrow_WhenKindUnknown()
        {
            var request = Request(PaymentConstants.Cash, 100_000m);
            request.Lines[0].Kind = "GIFT";

            var act = () => _service.CreateReceiptAsync(request, Receptionist);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.KindInvalid);
        }

        // UTCID13 (A): a visit that is not this patient's
        [Fact]
        public async Task CreateReceiptAsync_ShouldThrow_WhenVisitNotThePatients()
        {
            var request = Request(PaymentConstants.Cash, 100_000m);
            request.Lines[0].VisitId = 999;

            var act = () => _service.CreateReceiptAsync(request, Receptionist);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.WrongPatient);
            _invoice.Payments.Should().BeEmpty();
        }
    }
}
