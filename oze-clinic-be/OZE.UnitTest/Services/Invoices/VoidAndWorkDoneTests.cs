using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Exceptions;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Invoices
{
    // OZ-INV-06 VoidPayment
    [Trait("Tab", "OZ-INV-06")]
    public class VoidPaymentTests
    {
        private readonly Mock<IPaymentRepository> _paymentRepo = new();
        private readonly Mock<IInvoiceRepository> _invoiceRepo = new();
        private readonly PaymentService _service;
        private readonly Invoice _invoice = new()
        {
            Id = 9,
            InvoiceNumber = "INV-9",
            TotalAmount = 400_000m,
            FinalAmount = 400_000m,
            PaidAmount = 400_000m,
            PaymentStatus = InvoiceConstants.Paid
        };
        private readonly Payment _payment;

        public VoidPaymentTests()
        {
            _service = new PaymentService(_paymentRepo.Object, _invoiceRepo.Object, new Mock<IAuditLogService>().Object);
            _payment = new Payment
            {
                Id = 5,
                InvoiceId = 9,
                Invoice = _invoice,
                Amount = 400_000m,
                PaymentMethod = PaymentConstants.Cash,
                PaymentStatus = PaymentConstants.Confirmed
            };
            _invoice.Payments.Add(_payment);
            _paymentRepo.Setup(r => r.GetByIdWithInvoiceAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(_payment);
            _paymentRepo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<PaymentResponse>>>(), It.IsAny<CancellationToken>()))
                        .Returns((Func<Task<PaymentResponse>> action, CancellationToken _) => action());
        }

        private void VerifyNotSaved() => _paymentRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

        // UTCID01 (N): a confirmed payment is voided and no longer counts as paid
        [Fact]
        public async Task VoidAsync_ShouldVoidConfirmedPayment()
        {
            var result = await _service.VoidAsync(5, "manager-user");

            result.PaymentStatus.Should().Be(PaymentConstants.Failed);
            _invoice.PaidAmount.Should().Be(0m);
            _invoice.PaymentStatus.Should().Be(InvoiceConstants.Unpaid);
            _paymentRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (A): the payment does not exist
        [Fact]
        public async Task VoidAsync_ShouldThrow_WhenPaymentNotFound()
        {
            var act = () => _service.VoidAsync(99, "manager-user");

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.PaymentMessage.PaymentNotFound);
        }

        // UTCID03 (A): the invoice is cancelled
        [Fact]
        public async Task VoidAsync_ShouldThrow_WhenInvoiceCancelled()
        {
            _invoice.PaymentStatus = InvoiceConstants.Cancelled;

            var act = () => _service.VoidAsync(5, "manager-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.PaymentMessage.InvoiceNotPayable);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
            VerifyNotSaved();
        }

        // UTCID04 (A): only a confirmed payment can be voided
        [Theory]
        [InlineData(PaymentConstants.Pending)]
        [InlineData(PaymentConstants.Failed)]
        public async Task VoidAsync_ShouldThrow_WhenPaymentNotConfirmed(string status)
        {
            _payment.PaymentStatus = status;

            var act = () => _service.VoidAsync(5, "manager-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.PaymentMessage.PaymentNotVoidable);
            VerifyNotSaved();
        }

        // UTCID05 (A): money of a treatment session is never voided
        [Fact]
        public async Task VoidAsync_ShouldThrow_WhenPaymentPaysTreatmentSession()
        {
            _payment.TreatmentPlanStageId = 12;

            var act = () => _service.VoidAsync(5, "manager-user");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.CashierMessage.ReceiptLocked);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
            VerifyNotSaved();
        }
    }

    // OZ-INV-07 SetWorkDoneAmount
    [Trait("Tab", "OZ-INV-07")]
    public class SetWorkDoneAmountTests
    {
        private readonly Mock<IRefundRepository> _refundRepo = new();
        private readonly Mock<IInvoiceRepository> _invoiceRepo = new();
        private readonly RefundService _service;
        private readonly Invoice _invoice = new()
        {
            Id = 9,
            InvoiceNumber = "INV-9",
            TotalAmount = 400000,
            FinalAmount = 400000,
            PaidAmount = 400000,
            PaymentStatus = InvoiceConstants.Paid
        };
        private readonly RefundAdjustmentRequest _request;

        public SetWorkDoneAmountTests()
        {
            _service = new RefundService(_refundRepo.Object, _invoiceRepo.Object, new Mock<IAuditLogService>().Object);
            _invoice.Payments.Add(new Payment { Id = 50, InvoiceId = 9, Amount = 400000, PaymentStatus = PaymentConstants.Confirmed, Purpose = PaymentConstants.PurposeRegular });
            _request = new RefundAdjustmentRequest
            {
                Id = 60,
                InvoiceId = 9,
                Invoice = _invoice,
                RequestType = PaymentConstants.RefundRequestType.Refund,
                Amount = 400000,
                Reason = "Benh nhan doi y",
                Status = PaymentConstants.RefundRequestStatus.Pending,
                RequestedByUserId = "receptionist-user"
            };
            _invoice.RefundAdjustmentRequests.Add(_request);
            _refundRepo.Setup(r => r.GetByIdWithInvoiceAsync(60, It.IsAny<CancellationToken>())).ReturnsAsync(_request);
            _refundRepo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<RefundRequestResponse>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<RefundRequestResponse>> action, CancellationToken _) => action());
        }

        private Task<RefundRequestResponse> Set(decimal workDone) =>
            _service.SetWorkDoneAsync(60, "manager-user", new SetWorkDoneAmountRequest { WorkDoneAmount = workDone });

        private void VerifyNotSaved() => _refundRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);

        // UTCID01 (N): the work done is saved on the pending request
        [Fact]
        public async Task SetWorkDoneAsync_ShouldSaveWorkDone()
        {
            await Set(150000);

            _request.WorkDoneAmount.Should().Be(150000);
            _request.Status.Should().Be(PaymentConstants.RefundRequestStatus.Pending);
            _refundRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (B): no work done (0) is allowed
        [Fact]
        public async Task SetWorkDoneAsync_ShouldAcceptZero()
        {
            await Set(0);

            _request.WorkDoneAmount.Should().Be(0);
        }

        // UTCID03 (B): work done equal to the amount paid leaves nothing to refund
        [Fact]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenEqualToPaid()
        {
            var act = () => Set(400000);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.WorkDoneExceedsPaid);
            _request.WorkDoneAmount.Should().BeNull();
            VerifyNotSaved();
        }

        // UTCID04 (A): a negative amount
        [Fact]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenNegative()
        {
            var act = () => Set(-1);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.WorkDoneAmountInvalid);
            VerifyNotSaved();
        }

        // UTCID05 (A): the request was already handled
        [Theory]
        [InlineData(PaymentConstants.RefundRequestStatus.Approved)]
        [InlineData(PaymentConstants.RefundRequestStatus.Rejected)]
        [InlineData(PaymentConstants.RefundRequestStatus.Processed)]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenNotPending(string status)
        {
            _request.Status = status;

            var act = () => Set(100000);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.RequestNotPending);
            VerifyNotSaved();
        }
    }
}
