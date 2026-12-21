using FluentAssertions;
using Microsoft.Extensions.Configuration;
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
    // Sửa phiếu: a transfer receipt still waiting for the money gets new items, amounts and method and keeps its code.
    // Only while every line is pending, only with an open cash shift, same checks as a new receipt; cash confirms it;
    // the SePay matcher then matches the new total.
    [Trait("Tab", "Cashier-ReceiptEdit")]
    public class CashierReceiptEditTests
    {
        private const int PatientId = 5;
        private const string Code = "PT-261214-475955";
        private const string Maker = "rec-1";
        private const string Editor = "rec-2";

        private readonly Mock<ICashierRepository> _repo = new();
        private readonly Mock<ICashSessionRepository> _sessions = new();
        private readonly Mock<IAuditLogService> _audit = new();
        private readonly CashierService _service;
        private readonly Invoice _visitA = new() { Id = 70, PatientId = PatientId, AppointmentId = 40, FinalAmount = 2_000_000, PaymentStatus = InvoiceConstants.PendingConfirmation };
        private readonly Invoice _visitB = new() { Id = 71, PatientId = PatientId, AppointmentId = 41, FinalAmount = 500_000, PaymentStatus = InvoiceConstants.Unpaid };
        // The lines of the receipt as the database would read them: every payment with its code on the two invoices
        private List<Payment> _payments => _visitA.Payments.Concat(_visitB.Payments).Where(p => p.ReceiptCode == Code).ToList();

        public CashierReceiptEditTests()
        {
            _service = new CashierService(_repo.Object, _sessions.Object, _audit.Object);
            AddLine(_visitA, 2_000_000, id: 1);

            _repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<CashierReceiptData>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<CashierReceiptData>> action, CancellationToken _) => action());
            _repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<TransferMatchResult?>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<TransferMatchResult?>> action, CancellationToken _) => action());
            _repo.Setup(r => r.GetPatientAsync(PatientId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashierPatientInfo { Id = PatientId, Code = "BN000999", Name = "TEST" });
            _repo.Setup(r => r.GetTrackedReceiptPaymentsAsync(PatientId, Code, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => _payments);
            _repo.Setup(r => r.GetTrackedReceiptPaymentsByCodeAsync(Code, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => _payments);
            _repo.Setup(r => r.GetTrackedVisitInvoiceAsync(40, It.IsAny<CancellationToken>())).ReturnsAsync(_visitA);
            _repo.Setup(r => r.GetTrackedVisitInvoiceAsync(41, It.IsAny<CancellationToken>())).ReturnsAsync(_visitB);
            // The account as the database has it now: the two visits and this receipt, built from its lines
            _repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new List<CashierAccountResponse> { Account() });
            OpenShift(Editor, true);
        }

        private void AddLine(Invoice invoice, decimal amount, long id)
        {
            var payment = new Payment
            {
                Id = id,
                Invoice = invoice,
                InvoiceId = invoice.Id,
                Amount = amount,
                PaymentMethod = PaymentConstants.BankTransfer,
                PaymentStatus = PaymentConstants.Pending,
                ReceiptCode = Code,
                CreatedByUserId = Maker,
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-5)
            };
            invoice.Payments.Add(payment);
        }

        private void OpenShift(string userId, bool open) =>
            _sessions.Setup(s => s.GetOpenByUserAsync(userId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(open ? new CashSession { OpenedByUserId = userId, OpenedAt = DateTimeOffset.UtcNow.AddHours(-1) } : null);

        private CashierAccountResponse Account()
        {
            var account = new CashierAccountResponse
            {
                Patient = new CashierPatientInfo { Id = PatientId, Code = "BN000999", Name = "TEST" },
                Visits =
                {
                    new CashierVisitData { Id = 40, PatientId = PatientId, AppointmentId = 40, StartAt = "2026-12-14T09:00", Amount = 2_000_000, Finished = true },
                    new CashierVisitData { Id = 41, PatientId = PatientId, AppointmentId = 41, StartAt = "2026-12-14T10:00", Amount = 500_000, Finished = true }
                }
            };
            if (_payments.Count > 0)
            {
                account.Receipts.Add(new CashierReceiptData
                {
                    Id = Code,
                    PatientId = PatientId,
                    Method = _payments[0].PaymentMethod,
                    Status = _payments[0].PaymentStatus == PaymentConstants.Confirmed ? CashierConstants.ReceiptStatus.Confirmed : CashierConstants.ReceiptStatus.Pending,
                    Lines = _payments.Select(p => new CashierReceiptLineData
                    {
                        Kind = CashierConstants.LineKind.VisitService,
                        VisitId = p.Invoice.AppointmentId,
                        Amount = p.Amount
                    }).ToList()
                });
            }
            return account;
        }

        private static CreateReceiptLineRequest Visit(long visitId, decimal amount) =>
            new() { Kind = CashierConstants.LineKind.VisitService, VisitId = visitId, Amount = amount };

        private Task<CashierReceiptData> Edit(string method, params CreateReceiptLineRequest[] lines) =>
            _service.UpdateReceiptAsync(PatientId, Code, new UpdateReceiptRequest { PaymentMethod = method, Lines = lines.ToList() }, Editor);

#if !REPORT_TESTS
        // UTCID01 (N): new amounts and one more item; the receipt keeps its code, still waits, the old amount is no longer held
        [Fact]
        public async Task UpdateReceiptAsync_ShouldRewriteLines_AndKeepTheCode()
        {
            var result = await Edit(PaymentConstants.BankTransfer, Visit(40, 1_500_000), Visit(41, 500_000));

            result.Id.Should().Be(Code);
            _payments.Should().HaveCount(2).And.OnlyContain(p => p.ReceiptCode == Code && p.PaymentStatus == PaymentConstants.Pending);
            _payments.Select(p => p.Amount).Should().Equal(1_500_000m, 500_000m);
            _payments[1].Invoice.Should().BeSameAs(_visitB);
            _payments.Should().OnlyContain(p => p.CreatedByUserId == Maker);
            _visitB.PaymentStatus.Should().Be(InvoiceConstants.PendingConfirmation);
            _repo.Verify(r => r.LockReceiptAsync(Code, It.IsAny<CancellationToken>()), Times.Once);
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // Edited at the same time as another receipt of the patient: the patient's account is locked first, then the
        // receipt (the SePay matcher locks the receipt only), so the two never wait for each other in a circle
        [Fact]
        public async Task UpdateReceiptAsync_ShouldLockThePatientAccount_BeforeTheReceipt()
        {
            var order = new List<string>();
            _repo.Setup(r => r.LockPatientAccountAsync(PatientId, It.IsAny<CancellationToken>())).Callback(() => order.Add("patient")).Returns(Task.CompletedTask);
            _repo.Setup(r => r.LockReceiptAsync(Code, It.IsAny<CancellationToken>())).Callback(() => order.Add("receipt")).Returns(Task.CompletedTask);

            await Edit(PaymentConstants.BankTransfer, Visit(40, 1_500_000), Visit(41, 500_000));

            order.Should().Equal("patient", "receipt");
        }
#endif

#if !REPORT_TESTS
        // UTCID02 (N): fewer items: the line left over is removed
        [Fact]
        public async Task UpdateReceiptAsync_ShouldRemoveLinesLeftOver()
        {
            AddLine(_visitB, 500_000, id: 2);

            await Edit(PaymentConstants.BankTransfer, Visit(41, 300_000));

            _payments.Should().ContainSingle().Which.Amount.Should().Be(300_000);
            _payments[0].Invoice.Should().BeSameAs(_visitB);
            _visitA.Payments.Should().BeEmpty();
            _visitA.PaymentStatus.Should().Be(InvoiceConstants.Unpaid);
            _repo.Verify(r => r.RemovePayment(It.IsAny<Payment>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // UTCID03 (A): the money already arrived (SePay or a colleague confirmed it) → refused, nothing changes
        [Fact]
        public async Task UpdateReceiptAsync_ShouldRefuse_WhenTheReceiptIsNoLongerPending()
        {
            _payments[0].PaymentStatus = PaymentConstants.Confirmed;

            var act = () => Edit(PaymentConstants.BankTransfer, Visit(40, 1_500_000));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReceiptNotEditable);
            _payments[0].Amount.Should().Be(2_000_000);
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        // UTCID04 (A): no open cash shift → refused
        [Fact]
        public async Task UpdateReceiptAsync_ShouldRefuse_WithoutAnOpenShift()
        {
            OpenShift(Editor, false);

            var act = () => Edit(PaymentConstants.BankTransfer, Visit(40, 1_500_000));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashSessionMessage.NoOpenSession);
            _payments[0].Amount.Should().Be(2_000_000);
        }
#endif

#if !REPORT_TESTS
        // UTCID05 (A): more than is owed, no item, or a bad amount → the same messages as a new receipt
        [Theory]
        [InlineData(2_000_001, ErrorConstants.CashierMessage.OverCeiling)]
        [InlineData(0, ErrorConstants.CashierMessage.AmountInvalid)]
        [InlineData(10.5, ErrorConstants.CashierMessage.AmountInvalid)]
        public async Task UpdateReceiptAsync_ShouldValidateLikeANewReceipt(decimal amount, string message)
        {
            var act = () => Edit(PaymentConstants.BankTransfer, Visit(40, amount));

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(message);
            _payments[0].Amount.Should().Be(2_000_000);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task UpdateReceiptAsync_ShouldRefuse_WithoutItems()
        {
            var act = () => Edit(PaymentConstants.BankTransfer);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.NoLines);
        }
#endif

#if !REPORT_TESTS
        // UTCID06 (N): switched to cash → confirmed at once for the receptionist editing it, like a cash receipt
        [Fact]
        public async Task UpdateReceiptAsync_ShouldConfirm_WhenSwitchedToCash()
        {
            var result = await Edit(PaymentConstants.Cash, Visit(40, 2_000_000));

            result.Id.Should().Be(Code);
            var payment = _payments.Single();
            payment.PaymentMethod.Should().Be(PaymentConstants.Cash);
            payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
            payment.ConfirmedByUserId.Should().Be(Editor);
            payment.CreatedByUserId.Should().Be(Editor);
            payment.PaidAt.Should().NotBeNull();
            _visitA.PaidAmount.Should().Be(2_000_000);
            _visitA.PaymentStatus.Should().Be(InvoiceConstants.Paid);
        }
#endif

#if !REPORT_TESTS
        // UTCID07 (N): the audit keeps what the receipt was and what it became
        [Fact]
        public async Task UpdateReceiptAsync_ShouldAudit_OldAndNewValues()
        {
            await Edit(PaymentConstants.BankTransfer, Visit(40, 1_500_000));

            _audit.Verify(a => a.LogAsync(AuditConstants.ReceiptEdited, AuditConstants.ReceiptEntity, Code,
                It.Is<object>(o => o != null && o.ToString()!.Contains("2000000")),
                It.Is<object>(o => o != null && o.ToString()!.Contains("1500000")),
                It.IsAny<string?>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // UTCID08 (N): after the edit SePay matches the new total, not the old one
        [Theory]
        [InlineData(1_500_000, SePayConstants.Status.Matched)]
        [InlineData(2_000_000, SePayConstants.Status.AmountMismatch)]
        public async Task SePay_ShouldMatchTheNewAmount_AfterTheEdit(decimal transferred, string expected)
        {
            await Edit(PaymentConstants.BankTransfer, Visit(40, 1_500_000));
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();
            var sePay = new SePayService(_service, configuration);

            var result = await sePay.HandleWebhookAsync(new SePayWebhookRequest
            {
                Id = 9101,
                TransferType = "in",
                TransferAmount = transferred,
                Content = "CK PT261214475955"
            });

            result!.Status.Should().Be(expected);
            _payments.Single().PaymentStatus.Should().Be(expected == SePayConstants.Status.Matched ? PaymentConstants.Confirmed : PaymentConstants.Pending);
            if (expected == SePayConstants.Status.Matched)
            {
                _payments.Single().ConfirmedByUserId.Should().Be(Maker);
            }
            _repo.Verify(r => r.LockReceiptAsync(Code, It.IsAny<CancellationToken>()), Times.Exactly(2));
        }
#endif
    }
}
