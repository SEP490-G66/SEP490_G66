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
    // undoing (Hoàn tác) only by the receptionist who took it while that shift is open (BR-TT-09), otherwise report it (BR-TT-13)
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

#if !REPORT_TESTS
        [Fact]
        public async Task UndoReceiptAsync_ShouldUndo_WhileTheShiftIsOpen()
        {
            ShiftOpen(true);

            await _service.UndoReceiptAsync(PatientId, ReceiptId, Receptionist, " Ghi nham so tien ");

            _payment.PaymentStatus.Should().Be(PaymentConstants.Voided);
            _payment.StatusReason.Should().Be("Ghi nham so tien");
            _payment.VoidedByUserId.Should().Be(Receptionist);
            _payment.VoidedAt.Should().NotBeNull();
            _invoice.PaidAmount.Should().Be(0);
            _invoice.PaymentStatus.Should().Be(InvoiceConstants.Unpaid);
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task UndoReceiptAsync_ShouldBeRefused_WhenTheShiftIsClosed()
        {
            ShiftOpen(false);

            var act = () => _service.UndoReceiptAsync(PatientId, ReceiptId, Receptionist, "Ghi nham");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ShiftClosed);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }
#endif

#if !REPORT_TESTS
        // Taken in an earlier shift of the same receptionist (now closed), even though a new shift is open
        [Fact]
        public async Task UndoReceiptAsync_ShouldBeRefused_ForAReceiptOfAnEarlierShift()
        {
            ShiftOpen(true);
            _payment.PaidAt = _openedAt.AddHours(-3);

            var act = () => _service.UndoReceiptAsync(PatientId, ReceiptId, Receptionist, "Ghi nham");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ShiftClosed);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }
#endif

#if !REPORT_TESTS
        // Taken by another receptionist whose shift is still open: the money is in their drawer, not this one's
        [Fact]
        public async Task UndoReceiptAsync_ShouldBeRefused_ForAReceiptOfAnotherReceptionist()
        {
            _repo.Setup(r => r.GetOpenSessionStartsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Dictionary<string, DateTimeOffset> { [Receptionist] = _openedAt, ["rec-2"] = _openedAt });
            _sessions.Setup(s => s.GetOpenByUserAsync("rec-2", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new CashSession { OpenedByUserId = "rec-2", OpenedAt = _openedAt });

            var act = () => _service.UndoReceiptAsync(PatientId, ReceiptId, "rec-2", "Ghi nham");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.NotYourReceipt);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }
#endif

#if !REPORT_TESTS
        // Managers no longer undo receipts: without a cash shift of their own the undo is refused
        [Fact]
        public async Task UndoReceiptAsync_ShouldBeRefused_ForAManager()
        {
            ShiftOpen(false);

            var act = () => _service.UndoReceiptAsync(PatientId, ReceiptId, "manager-1", "Le tan bao ghi sai");

            await act.Should().ThrowAsync<BadRequestException>();
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
            _repo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void ManagerController_ShouldHaveNoUndoOrVoidAction()
        {
            var actions = typeof(OZE.Controllers.CashierManagerController).GetMethods()
                .Where(m => m.DeclaringType == typeof(OZE.Controllers.CashierManagerController))
                .Select(m => m.Name);

            actions.Should().NotContain(name => name.Contains("Void") || name.Contains("Undo"));
            typeof(ICashierService).GetMethods().Select(m => m.Name).Should().NotContain("VoidReceiptAsync");
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task UndoReceiptAsync_ShouldNotifyManagers_WithoutCodeOrNames()
        {
            ShiftOpen(true);
            var notifications = new Mock<INotificationService>();
            var service = new CashierService(_repo.Object, _sessions.Object, new Mock<IAuditLogService>().Object, notifications.Object);
            NotificationContent? sent = null;
            notifications.Setup(n => n.NotifyRolesAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<NotificationContent>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback((IReadOnlyCollection<string> _, NotificationContent content, string? _, CancellationToken _) => sent = content)
                .Returns(Task.CompletedTask);

            await service.UndoReceiptAsync(PatientId, ReceiptId, Receptionist, "Nhap sai so tien");

            sent.Should().NotBeNull();
            sent!.Message.Should().Be(string.Format(NotificationConstants.Text.ReceiptUndoneMessage, "Nhap sai so tien"));
            (sent.Title + sent.Message).Should().NotContain(ReceiptId).And.NotContain("Dinh Thu Ha");
            // The receipt is only the link target (opens Đối soát cuối ngày), never shown in the text
            sent.ReferenceId.Should().Be(ReceiptId);
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        public async Task UndoReceiptAsync_ShouldNeedAReason(string? reason)
        {
            ShiftOpen(true);

            var act = () => _service.UndoReceiptAsync(PatientId, ReceiptId, Receptionist, reason);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReasonRequired);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task UndoReceiptAsync_ShouldBeRefused_ForAPendingReceipt()
        {
            ShiftOpen(true);
            _payment.PaymentStatus = PaymentConstants.Pending;

            var act = () => _service.UndoReceiptAsync(PatientId, ReceiptId, Receptionist, "Ghi nham");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReceiptNotVoidable);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task ReportReceiptAsync_ShouldKeepTheNote_WhenTheShiftIsClosed()
        {
            ShiftOpen(false);

            await _service.ReportReceiptAsync(PatientId, ReceiptId, Receptionist, "Benh nhan chuyen khoan, ghi nham tien mat");

            _payment.ReportNote.Should().Be("Benh nhan chuyen khoan, ghi nham tien mat");
            _payment.ReportedByUserId.Should().Be(Receptionist);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task ReportReceiptAsync_ShouldBeRefused_WhileTheShiftIsOpen()
        {
            ShiftOpen(true);

            var act = () => _service.ReportReceiptAsync(PatientId, ReceiptId, Receptionist, "Ghi nham");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ShiftStillOpen);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task ConfirmReceiptAsync_ShouldNeedTheBankCode()
        {
            var act = () => _service.ConfirmReceiptAsync(PatientId, ReceiptId, Receptionist, "  ");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReferenceRequired);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task ConfirmReceiptAsync_ShouldRefuseABankCodeAlreadyUsed()
        {
            _repo.Setup(r => r.TransactionReferenceExistsAsync("FT26335812345", It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var act = () => _service.ConfirmReceiptAsync(PatientId, ReceiptId, Receptionist, "FT26335812345");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReferenceUsed);
        }
#endif

#if !REPORT_TESTS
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
#endif

#if !REPORT_TESTS
        [Fact]
        public async Task RejectReceiptAsync_ShouldKeepTheReason()
        {
            _payment.PaymentStatus = PaymentConstants.Pending;

            await _service.RejectReceiptAsync(PatientId, ReceiptId, Receptionist, "Chua thay tien ve");

            _payment.PaymentStatus.Should().Be(PaymentConstants.Failed);
            _payment.StatusReason.Should().Be("Chua thay tien ve");
        }
#endif
    }
}
