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
    // OZ-INV-07 SetWorkDoneAmount: the manager says how much of the paid money was already worked off, before approving the refund
    [Trait("Tab", "OZ-INV-07")]
    public class SetWorkDoneTests
    {
        private readonly Mock<IRefundRepository> _refundRepo = new();
        private readonly Mock<IInvoiceRepository> _invoiceRepo = new();
        private readonly RefundService _service;
        private readonly Invoice _invoice = new()
        {
            Id = 9,
            InvoiceNumber = "INV-9",
            TotalAmount = 400_000m,
            FinalAmount = 400_000m,
            PaidAmount = 400_000m,
            PaymentStatus = InvoiceConstants.Paid
        };
        private readonly RefundAdjustmentRequest _request;

        public SetWorkDoneTests()
        {
            _service = new RefundService(_refundRepo.Object, _invoiceRepo.Object, new Mock<IAuditLogService>().Object);
            _invoice.Payments.Add(new Payment { Id = 50, InvoiceId = 9, Amount = 400_000m, PaymentStatus = PaymentConstants.Confirmed, Purpose = PaymentConstants.PurposeRegular });
            _request = new RefundAdjustmentRequest
            {
                Id = 60,
                InvoiceId = 9,
                Invoice = _invoice,
                RequestType = PaymentConstants.RefundRequestType.Refund,
                Amount = 400_000m,
                Reason = "Benh nhan doi y",
                Status = PaymentConstants.RefundRequestStatus.Pending,
                RequestedByUserId = "receptionist-user"
            };
            _invoice.RefundAdjustmentRequests.Add(_request);
            _refundRepo.Setup(r => r.GetByIdWithInvoiceAsync(60, It.IsAny<CancellationToken>())).ReturnsAsync(_request);
            _refundRepo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<RefundRequestResponse>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<RefundRequestResponse>> action, CancellationToken _) => action());
        }

        // UTCID01 (N): the work-done amount is saved on the pending request
        [Fact]
        public async Task SetWorkDoneAsync_ShouldSaveTheAmount()
        {
            await _service.SetWorkDoneAsync(60, "manager-user", new SetWorkDoneAmountRequest { WorkDoneAmount = 150_000m });

            _request.WorkDoneAmount.Should().Be(150_000m);
            _request.UpdatedAt.Should().NotBeNull();
            _request.Status.Should().Be(PaymentConstants.RefundRequestStatus.Pending);
            _invoiceRepo.Verify(r => r.Update(_invoice), Times.Once);
            _refundRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (B): zero work done is allowed, so the whole payment can be refunded
        [Fact]
        public async Task SetWorkDoneAsync_ShouldAcceptZero()
        {
            await _service.SetWorkDoneAsync(60, "manager-user", new SetWorkDoneAmountRequest { WorkDoneAmount = 0m });

            _request.WorkDoneAmount.Should().Be(0m);
        }

        // UTCID03 (B): one dong less than the net paid amount still leaves something to refund
        [Fact]
        public async Task SetWorkDoneAsync_ShouldAcceptAmountJustBelowNetPaid()
        {
            await _service.SetWorkDoneAsync(60, "manager-user", new SetWorkDoneAmountRequest { WorkDoneAmount = 399_999m });

            _request.WorkDoneAmount.Should().Be(399_999m);
        }

        // UTCID04 (B): work done equal to the net paid amount leaves nothing to refund
        [Fact]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenAmountEqualsNetPaid()
        {
            var act = () => _service.SetWorkDoneAsync(60, "manager-user", new SetWorkDoneAmountRequest { WorkDoneAmount = 400_000m });

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.RefundMessage.WorkDoneExceedsPaid);
            _request.WorkDoneAmount.Should().BeNull();
        }

        // UTCID05 (A): a negative amount
        [Fact]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenAmountNegative()
        {
            var act = () => _service.SetWorkDoneAsync(60, "manager-user", new SetWorkDoneAmountRequest { WorkDoneAmount = -1m });

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.RefundMessage.WorkDoneAmountInvalid);
        }

        // UTCID06 (A): the request does not exist
        [Fact]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenRequestNotFound()
        {
            var act = () => _service.SetWorkDoneAsync(99, "manager-user", new SetWorkDoneAmountRequest { WorkDoneAmount = 100_000m });

            await act.Should().ThrowAsync<NotFoundException>().WithMessage(ErrorConstants.RefundMessage.RequestNotFound);
        }

        // UTCID07 (A): only a pending request can be changed
        [Theory]
        [InlineData("Approved")]
        [InlineData("Rejected")]
        [InlineData("Processed")]
        public async Task SetWorkDoneAsync_ShouldThrow_WhenRequestNotPending(string status)
        {
            _request.Status = status;

            var act = () => _service.SetWorkDoneAsync(60, "manager-user", new SetWorkDoneAmountRequest { WorkDoneAmount = 100_000m });

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.RefundMessage.RequestNotPending);
        }
    }
}
