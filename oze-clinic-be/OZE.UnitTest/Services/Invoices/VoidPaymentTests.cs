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
    // OZ-INV-06 VoidPayment: a confirmed payment is cancelled and the invoice is recalculated
    [Trait("Tab", "OZ-INV-06")]
    public class VoidPaymentTests
    {
        private readonly Mock<IPaymentRepository> _paymentRepo = new();
        private readonly Mock<IInvoiceRepository> _invoiceRepo = new();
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

        private PaymentService Service() =>
            new(_paymentRepo.Object, _invoiceRepo.Object, new Mock<IAuditLogService>().Object);

        // UTCID01 (N): the payment is marked failed and the invoice no longer counts it as paid
        [Fact]
        public async Task VoidAsync_ShouldFailThePayment_AndRecalculateTheInvoice()
        {
            var result = await Service().VoidAsync(5, "manager-user");

            _payment.PaymentStatus.Should().Be(PaymentConstants.Failed);
            _invoice.PaidAmount.Should().Be(0m);
            _invoice.PaymentStatus.Should().NotBe(InvoiceConstants.Paid);
            result.PaymentStatus.Should().Be(PaymentConstants.Failed);
            result.InvoiceRemainingAmount.Should().Be(400_000m);
            _invoiceRepo.Verify(r => r.Update(_invoice), Times.Once);
            _paymentRepo.Verify(r => r.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        // UTCID02 (A): the payment does not exist
        [Fact]
        public async Task VoidAsync_ShouldThrow_WhenPaymentNotFound()
        {
            var act = () => Service().VoidAsync(99, "manager-user");

            await act.Should().ThrowAsync<NotFoundException>().WithMessage(ErrorConstants.PaymentMessage.PaymentNotFound);
        }

        // UTCID03 (A): the invoice is cancelled
        [Fact]
        public async Task VoidAsync_ShouldThrow_WhenInvoiceCancelled()
        {
            _invoice.PaymentStatus = InvoiceConstants.Cancelled;

            var act = () => Service().VoidAsync(5, "manager-user");

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.PaymentMessage.InvoiceNotPayable);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }

        // UTCID04 (A): only a confirmed payment can be voided
        [Theory]
        [InlineData(PaymentConstants.Pending)]
        [InlineData(PaymentConstants.Failed)]
        public async Task VoidAsync_ShouldThrow_WhenPaymentNotConfirmed(string status)
        {
            _payment.PaymentStatus = status;

            var act = () => Service().VoidAsync(5, "manager-user");

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.PaymentMessage.PaymentNotVoidable);
        }

        // UTCID05 (A): money of a treatment session is never voided
        [Fact]
        public async Task VoidAsync_ShouldThrow_WhenPaymentBelongsToTreatmentSession()
        {
            _payment.TreatmentPlanStageId = 12;

            var act = () => Service().VoidAsync(5, "manager-user");

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.CashierMessage.ReceiptLocked);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }

        // UTCID06 (A): money of a visit with an imaging request is never voided
        [Fact]
        public async Task VoidAsync_ShouldThrow_WhenInvoiceHasImagingItem()
        {
            _invoice.Items.Add(new InvoiceItem { Id = 1, InvoiceId = 9, ImagingRequestId = 77 });

            var act = () => Service().VoidAsync(5, "manager-user");

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.CashierMessage.ReceiptLocked);
            _payment.PaymentStatus.Should().Be(PaymentConstants.Confirmed);
        }
    }
}
