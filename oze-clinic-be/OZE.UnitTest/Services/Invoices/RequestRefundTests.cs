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
    // OZ-INV-04 RequestRefund
    [Trait("Tab", "OZ-INV-04")]
    public class RequestRefundTests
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

        public RequestRefundTests()
        {
            _service = new RefundService(_refundRepo.Object, _invoiceRepo.Object, new Mock<IAuditLogService>().Object);
            _invoice.Payments.Add(new Payment { Id = 50, InvoiceId = 9, Amount = 400000, PaymentStatus = PaymentConstants.Confirmed });
            _invoiceRepo.Setup(r => r.GetByIdWithDetailsAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(_invoice);
            _refundRepo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<RefundRequestResponse>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<RefundRequestResponse>> action, CancellationToken _) => action());
        }

        private Task<RefundRequestResponse> Request(string reason = "Benh nhan doi y", long? paymentId = null, long invoiceId = 9) =>
            _service.RequestAsync(invoiceId, "receptionist-user", new CreateRefundRequest { Reason = reason, PaymentId = paymentId });

        // a pending request for the full amount paid
        // OZ-INV-04 RequestRefund UTC024
        [Fact]
        public async Task RequestAsync_ShouldCreatePendingRequest()
        {
            var result = await Request(paymentId: 50);

            result.Amount.Should().Be(400000);
            result.Status.Should().Be(PaymentConstants.RefundRequestStatus.Pending);
            _refundRepo.Verify(r => r.AddAsync(It.Is<RefundAdjustmentRequest>(x => x.PaymentId == 50 && x.Reason == "Benh nhan doi y"), It.IsAny<CancellationToken>()), Times.Once);
        }

        // no reason
        // OZ-INV-04 RequestRefund UTC025
        [Fact]
        public async Task RequestAsync_ShouldThrow_WhenReasonMissing()
        {
            var act = () => Request(reason: "  ");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.ReasonRequired);
        }

        // the invoice does not exist
        // OZ-INV-04 RequestRefund UTC026
        [Fact]
        public async Task RequestAsync_ShouldThrow_WhenInvoiceNotFound()
        {
            var act = () => Request(invoiceId: 99);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.InvoiceNotFound);
        }

        // a cancelled invoice
        // OZ-INV-04 RequestRefund UTC027
        [Fact]
        public async Task RequestAsync_ShouldThrow_WhenInvoiceCancelled()
        {
            _invoice.PaymentStatus = InvoiceConstants.Cancelled;

            var act = () => Request();

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.InvoiceNotRefundable);
        }

        // a payment that is not of this invoice
        // OZ-INV-04 RequestRefund UTC028
        [Fact]
        public async Task RequestAsync_ShouldThrow_WhenPaymentInvalid()
        {
            var act = () => Request(paymentId: 77);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.PaymentInvalid);
        }
    }
}
