using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // IPIT06: money that settles an invoice in full (a transfer confirmed by hand or by SePay) tells the patient
    // "Đã nhận thanh toán", opening that invoice; money that leaves something to pay does not
    [Trait("Tab", "Cashier-ReceiptCorrection")]
    public class CashierPaidInFullNotificationTests
    {
        private const int PatientId = 5;
        private const string ReceiptId = "PT-261201-000124";
        private const string Receptionist = "rec-1";

        private readonly Mock<ICashierRepository> _repo = new();
        private readonly Mock<ICashSessionRepository> _sessions = new();
        private readonly Mock<INotificationService> _notifications = new();
        private readonly CashierService _service;
        private readonly Invoice _invoice = new() { Id = 70, InvoiceNumber = "HD-0070", PatientId = PatientId, FinalAmount = 1000000, PaymentStatus = InvoiceConstants.PartiallyPaid };
        private readonly Payment _pending;

        public CashierPaidInFullNotificationTests()
        {
            _service = new CashierService(_repo.Object, _sessions.Object, new Mock<IAuditLogService>().Object, _notifications.Object);
            _invoice.Payments.Add(new Payment
            {
                Id = 1, Invoice = _invoice, InvoiceId = 70, Amount = 700000, PaymentMethod = PaymentConstants.Cash,
                PaymentStatus = PaymentConstants.Confirmed, ReceiptCode = "PT-261201-000100"
            });
            _pending = new Payment
            {
                Id = 2, Invoice = _invoice, InvoiceId = 70, Amount = 300000, ReceiptCode = ReceiptId, PaymentMethod = PaymentConstants.BankTransfer,
                PaymentStatus = PaymentConstants.Pending, CreatedByUserId = Receptionist
            };
            _invoice.Payments.Add(_pending);

            _repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<CashierReceiptData>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<CashierReceiptData>> action, CancellationToken _) => action());
            _repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<TransferMatchResult?>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<TransferMatchResult?>> action, CancellationToken _) => action());
            _repo.Setup(r => r.GetPatientAsync(PatientId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashierPatientInfo { Id = PatientId, Code = "BN000211", Name = "Dinh Thu Ha" });
            _repo.Setup(r => r.GetTrackedReceiptPaymentsAsync(PatientId, ReceiptId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new List<Payment> { _pending });
            _repo.Setup(r => r.GetTrackedReceiptPaymentsByCodeAsync(ReceiptId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new List<Payment> { _pending });
            _repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CashierAccountResponse>
                {
                    new() { Patient = new CashierPatientInfo { Id = PatientId }, Receipts = { new CashierReceiptData { Id = ReceiptId, PatientId = PatientId } } }
                });
            _sessions.Setup(s => s.GetOpenByUserAsync(Receptionist, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashSession { OpenedByUserId = Receptionist, OpenedAt = DateTimeOffset.UtcNow.AddHours(-2) });
        }

        private void VerifyPaidNotice(Times times) =>
            _notifications.Verify(n => n.NotifyPatientAsync(PatientId,
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.PaymentConfirmedTitle && !c.Message.Contains("HD-0070")
                    && c.ReferenceType == NotificationConstants.Reference.Invoice && c.ReferenceId == "70"),
                It.IsAny<CancellationToken>()), times);

#if !REPORT_TESTS
        [Fact]
        public async Task ConfirmReceiptAsync_ShouldTellThePatient_WhenTheInvoiceIsPaidInFull()
        {
            await _service.ConfirmReceiptAsync(PatientId, ReceiptId, Receptionist, "FT26335899999");

            VerifyPaidNotice(Times.Once());
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task ConfirmReceiptAsync_ShouldNotTellThePatient_WhenSomethingIsLeftToPay()
        {
            _invoice.FinalAmount = 1500000;

            await _service.ConfirmReceiptAsync(PatientId, ReceiptId, Receptionist, "FT26335899999");

            _notifications.Verify(n => n.NotifyPatientAsync(It.IsAny<int>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task RejectReceiptAsync_ShouldNotTellThePatient()
        {
            await _service.RejectReceiptAsync(PatientId, ReceiptId, Receptionist, "Chua thay tien ve");

            _notifications.Verify(n => n.NotifyPatientAsync(It.IsAny<int>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task ApplyBankTransactionAsync_ShouldTellThePatient_WhenSePayConfirmsTheLastPayment()
        {
            var result = await _service.ApplyBankTransactionAsync(new BankTransaction
            {
                Provider = SePayConstants.Provider, ProviderTransactionId = 9001, TransferType = SePayConstants.TransferIn,
                Amount = 300000, ReceiptCode = ReceiptId
            });

            Assert.Equal(SePayConstants.Status.Matched, result!.Status);
            VerifyPaidNotice(Times.Once());
        }
#endif
    }
}
