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
    // Quản lý phiếu thu: confirming by hand needs the bank code (BR-TT-07a), rejecting needs a reason (BR-TT-08),
    // voiding only while the shift that took the money is open (BR-TT-09), otherwise report it (BR-TT-13)
    [Trait("Tab", "Cashier-ReceiptCorrection")]
    public class CashierReceiptCorrectionTests
    {
        private const int PatientId = 5;
        private const string ReceiptId = "PT-261201-000124";
        private const string Receptionist = "rec-1";

        private readonly Mock<ICashierRepository> _repo = new();
        private readonly Mock<ICashSessionRepository> _sessions = new();
        private readonly CashierService _service;
        private readonly Invoice _invoice = new() { Id = 70, PatientId = PatientId, FinalAmount = 1000000, PaymentStatus = InvoiceConstants.PartiallyPaid };
        private readonly Payment _payment;
        private readonly DateTimeOffset _openedAt = DateTimeOffset.UtcNow.AddHours(-2);

        public CashierReceiptCorrectionTests()
        {
            _service = new CashierService(_repo.Object, _sessions.Object, new Mock<IAuditLogService>().Object);
            _payment = new Payment
            {
                Id = 1, Invoice = _invoice, InvoiceId = 70, Amount = 300000, ReceiptCode = ReceiptId, PaymentMethod = PaymentConstants.Cash,
                PaymentStatus = PaymentConstants.Confirmed, ConfirmedByUserId = Receptionist, PaidAt = DateTimeOffset.UtcNow.AddHours(-1)
            };
            _invoice.Payments.Add(_payment);

            _repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<CashierReceiptData>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<CashierReceiptData>> action, CancellationToken _) => action());
            _repo.Setup(r => r.GetPatientAsync(PatientId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashierPatientInfo { Id = PatientId, Code = "BN000211", Name = "Dinh Thu Ha" });
            _repo.Setup(r => r.GetTrackedReceiptPaymentsAsync(PatientId, ReceiptId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new List<Payment> { _payment });
            _repo.Setup(r => r.GetAccountsAsync(It.IsAny<IReadOnlyCollection<CashierPatientInfo>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CashierAccountResponse>
                {
                    new() { Patient = new CashierPatientInfo { Id = PatientId }, Receipts = { new CashierReceiptData { Id = ReceiptId, PatientId = PatientId } } }
                });
            _sessions.Setup(s => s.GetOpenByUserAsync(Receptionist, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashSession { OpenedByUserId = Receptionist, OpenedAt = _openedAt });
        }

        private void ShiftOpen(bool open) =>
            _repo.Setup(r => r.GetOpenSessionStartsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(open ? new Dictionary<string, DateTimeOffset> { [Receptionist] = _openedAt } : new Dictionary<string, DateTimeOffset>());

        [Fact]
        public async Task VoidReceiptAsync_ShouldVoid_WhileTheShiftIsOpen()
        {
            ShiftOpen(true);

            await _service.VoidReceiptAsync(PatientId, ReceiptId, Receptionist, byManager: false, " Ghi nham so tien ");

            _payment.PaymentStatus.Should().Be(PaymentConstants.Voided);
            _payment.StatusReason.Should().Be("Ghi nham so tien");
            _payment.VoidedByUserId.Should().Be(Receptionist);
            _payment.VoidedAt.Should().NotBeNull();
            _invoice.PaidAmount.Should().Be(0);
            _invoice.PaymentStatus.Should().Be(InvoiceConstants.Unpaid);
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task VoidReceiptAsync_ShouldBeRefused_WhenTheShiftIsClosed()
        {
            ShiftOpen(false);

            var act = () => _service.VoidReceiptAsync(PatientId, ReceiptId, Receptionist, byManager: false, "Ghi nham");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ShiftClosed);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }

        [Fact]
        public async Task VoidReceiptAsync_ByManager_ShouldVoid_AfterTheShiftClosed()
        {
            ShiftOpen(false);

            await _service.VoidReceiptAsync(PatientId, ReceiptId, "manager-1", byManager: true, "Le tan bao ghi sai");

            _payment.PaymentStatus.Should().Be(PaymentConstants.Voided);
            _payment.VoidedByUserId.Should().Be("manager-1");
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task VoidReceiptAsync_ShouldNeedAReason(string reason)
        {
            var act = () => _service.VoidReceiptAsync(PatientId, ReceiptId, Receptionist, byManager: false, reason);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReasonRequired);
        }

        [Fact]
        public async Task VoidReceiptAsync_ShouldBeRefused_ForAPendingReceipt()
        {
            ShiftOpen(true);
            _payment.PaymentStatus = PaymentConstants.Pending;

            var act = () => _service.VoidReceiptAsync(PatientId, ReceiptId, Receptionist, byManager: false, "Ghi nham");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReceiptNotVoidable);
        }

        [Fact]
        public async Task ReportReceiptAsync_ShouldKeepTheNote_WhenTheShiftIsClosed()
        {
            ShiftOpen(false);

            await _service.ReportReceiptAsync(PatientId, ReceiptId, Receptionist, "Benh nhan chuyen khoan, ghi nham tien mat");

            _payment.ReportNote.Should().Be("Benh nhan chuyen khoan, ghi nham tien mat");
            _payment.ReportedByUserId.Should().Be(Receptionist);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }

        [Fact]
        public async Task ReportReceiptAsync_ShouldBeRefused_WhileTheShiftIsOpen()
        {
            ShiftOpen(true);

            var act = () => _service.ReportReceiptAsync(PatientId, ReceiptId, Receptionist, "Ghi nham");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ShiftStillOpen);
        }

        [Fact]
        public async Task ConfirmReceiptAsync_ShouldNeedTheBankCode()
        {
            var act = () => _service.ConfirmReceiptAsync(PatientId, ReceiptId, Receptionist, "  ");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReferenceRequired);
        }

        [Fact]
        public async Task ConfirmReceiptAsync_ShouldRefuseABankCodeAlreadyUsed()
        {
            _repo.Setup(r => r.TransactionReferenceExistsAsync("FT26335812345", It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var act = () => _service.ConfirmReceiptAsync(PatientId, ReceiptId, Receptionist, "FT26335812345");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReferenceUsed);
        }

        [Fact]
        public async Task ConfirmReceiptAsync_ShouldKeepTheBankCode()
        {
            _payment.PaymentStatus = PaymentConstants.Pending;
            _payment.PaymentMethod = PaymentConstants.BankTransfer;
            _payment.ConfirmedByUserId = null;

            await _service.ConfirmReceiptAsync(PatientId, ReceiptId, Receptionist, " FT26335899999 ");

            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
            _payment.TransactionReference.Should().Be("FT26335899999");
            _payment.ConfirmedByUserId.Should().Be(Receptionist);
        }

        [Fact]
        public async Task RejectReceiptAsync_ShouldKeepTheReason()
        {
            _payment.PaymentStatus = PaymentConstants.Pending;

            await _service.RejectReceiptAsync(PatientId, ReceiptId, Receptionist, "Chua thay tien ve");

            _payment.PaymentStatus.Should().Be(PaymentConstants.Failed);
            _payment.StatusReason.Should().Be("Chua thay tien ve");
        }
    }
}
