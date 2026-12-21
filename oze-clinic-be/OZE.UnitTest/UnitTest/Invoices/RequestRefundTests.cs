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
        // [UTC024] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Invoice 9 is paid in full by payment 50
        // Input: InvoiceId=9
        //   Reason="Benh nhan doi y"
        //   PaymentId=50
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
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
        // [UTC025] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Invoice 9 is paid in full
        // Input: InvoiceId=9
        //   Reason="  "
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Please enter a reason."
        [Fact]
        public async Task RequestAsync_ShouldThrow_WhenReasonMissing()
        {
            var act = () => Request(reason: "  ");

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.ReasonRequired);
        }

        // the invoice does not exist
        // OZ-INV-04 RequestRefund UTC026
        // [UTC026] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Invoice 99 does not exist
        // Input: InvoiceId=99
        //   Reason="Benh nhan doi y"
        // Expected: Return: F
        //   Exception: NotFoundException
        //   Log Message: "Invoice not found."
        [Fact]
        public async Task RequestAsync_ShouldThrow_WhenInvoiceNotFound()
        {
            var act = () => Request(invoiceId: 99);

            (await act.Should().ThrowAsync<NotFoundException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.InvoiceNotFound);
        }

        // a cancelled invoice
        // OZ-INV-04 RequestRefund UTC027
        // [UTC027] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Invoice 9 is cancelled
        // Input: InvoiceId=9
        //   Reason="Benh nhan doi y"
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Refunds cannot be requested on this invoice."
        [Fact]
        public async Task RequestAsync_ShouldThrow_WhenInvoiceCancelled()
        {
            _invoice.PaymentStatus = InvoiceConstants.Cancelled;

            var act = () => Request();

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.InvoiceNotRefundable);
        }

        // a payment that is not of this invoice
        // OZ-INV-04 RequestRefund UTC028
        // [UTC028] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "receptionist-user"
        //   Invoice 9 is paid by payment 50
        //   Payment 77 is not of invoice 9
        // Input: InvoiceId=9
        //   Reason="Benh nhan doi y"
        //   PaymentId=77
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Payment does not belong to this invoice or is not confirmed."
        [Fact]
        public async Task RequestAsync_ShouldThrow_WhenPaymentInvalid()
        {
            var act = () => Request(paymentId: 77);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.PaymentInvalid);
        }
    }
}
