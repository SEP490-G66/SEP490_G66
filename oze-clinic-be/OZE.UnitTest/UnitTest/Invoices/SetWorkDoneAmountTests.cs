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
            _invoice.Payments.Add(new Payment { Id = 50, InvoiceId = 9, Amount = 400000, PaymentStatus = PaymentConstants.Confirmed });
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

        // the work done is saved on the pending request
        // OZ-INV-07 SetWorkDoneAmount UTC039
        // [UTC039] Type: Normal
        // Pre-conditions: Can connect with server
        //   Logged in as "manager-user"
        //   Refund request 60 is pending, 400,000 paid
        // Input: RefundRequestId=60
        //   WorkDoneAmount=150000
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task SetWorkDoneAsync_ShouldSaveWorkDone()
        {
            await Set(150000);

            _request.WorkDoneAmount.Should().Be(150000);
            _request.Status.Should().Be(PaymentConstants.RefundRequestStatus.Pending);
            _refundRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // no work done (0) is allowed
        // OZ-INV-07 SetWorkDoneAmount UTC040
        // [UTC040] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "manager-user"
        //   Refund request 60 is pending, 400,000 paid
        // Input: RefundRequestId=60
        //   WorkDoneAmount=0
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task SetWorkDoneAsync_ShouldAcceptZero()
        {
            await Set(0);

            _request.WorkDoneAmount.Should().Be(0);
        }

        // work done equal to the amount paid leaves nothing to refund
        // OZ-INV-07 SetWorkDoneAmount UTC041
        // [UTC041] Type: Boundary
        // Pre-conditions: Can connect with server
        //   Logged in as "manager-user"
        //   Refund request 60 is pending, 400,000 paid
        // Input: RefundRequestId=60
        //   WorkDoneAmount=400000
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Work-done amount cannot exceed confirmed paid amount."
        [Fact]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenEqualToPaid()
        {
            var act = () => Set(400000);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.WorkDoneExceedsPaid);
            _request.WorkDoneAmount.Should().BeNull();
            VerifyNotSaved();
        }

        // a negative amount
        // OZ-INV-07 SetWorkDoneAmount UTC042
        // [UTC042] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "manager-user"
        //   Refund request 60 is pending, 400,000 paid
        // Input: RefundRequestId=60
        //   WorkDoneAmount=-1
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Work-done amount is invalid."
        [Fact]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenNegative()
        {
            var act = () => Set(-1);

            (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.WorkDoneAmountInvalid);
            VerifyNotSaved();
        }

        // the request was already handled
        // OZ-INV-07 SetWorkDoneAmount UTC043
        // [UTC043] Type: Abnormal
        // Pre-conditions: Can connect with server
        //   Logged in as "manager-user"
        //   Refund request 60 is approved / rejected / processed
        // Input: RefundRequestId=60
        //   WorkDoneAmount=100000
        // Expected: Return: F
        //   Exception: BadRequestException
        //   Log Message: "Only pending refund requests can be processed."
        [Fact]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenNotPending()
        {
            foreach (var status in new[]
            {
                PaymentConstants.RefundRequestStatus.Approved,
                PaymentConstants.RefundRequestStatus.Rejected,
                PaymentConstants.RefundRequestStatus.Processed
            })
            {
                _request.Status = status;

                var act = () => Set(100000);

                (await act.Should().ThrowAsync<BadRequestException>()).Which.Message.Should().Be(ErrorConstants.RefundMessage.RequestNotPending);
            }
            VerifyNotSaved();
        }
    }
}
