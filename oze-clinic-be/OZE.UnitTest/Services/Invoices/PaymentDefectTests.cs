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
    // Defects of PaymentService found while preparing Report 5.1
    [Trait("Tab", "OZ-INV-03")]
    public class PaymentDefectTests
    {
        private readonly Mock<IPaymentRepository> _paymentRepo = new();
        private readonly Mock<IInvoiceRepository> _invoiceRepo = new();
        private readonly Mock<ICashSessionRepository> _sessions = new();
        private readonly Invoice _invoice = new()
        {
            Id = 9,
            InvoiceNumber = "INV-9",
            TotalAmount = 400_000m,
            FinalAmount = 400_000m,
            PaymentStatus = InvoiceConstants.Unpaid
        };

        public PaymentDefectTests()
        {
            _invoiceRepo.Setup(r => r.GetByIdWithDetailsAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(_invoice);
            _paymentRepo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<PaymentResponse>>>(), It.IsAny<CancellationToken>()))
                        .Returns((Func<Task<PaymentResponse>> action, CancellationToken _) => action());
            _paymentRepo.Setup(r => r.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                        .Callback<Payment, CancellationToken>((p, _) => _invoice.Payments.Add(p));
        }

        // The cashier "lt" has no open cash session: GetOpenByUserAsync returns null
        private PaymentService Service() =>
            new(_paymentRepo.Object, _invoiceRepo.Object, new Mock<IAuditLogService>().Object, null, _sessions.Object);

        // Cash is taken only inside an open cash session (CashSessionMessage.NoOpenSession), as ConfirmAsync already checks
        [Theory]
        [InlineData(200_000)]
        [InlineData(400_000)]
        public async Task RecordAsync_CashWithoutOpenSession_ShouldBeRejected(int amount)
        {
            var act = () => Service().RecordAsync(9, "lt", new RecordPaymentRequest { Amount = amount, PaymentMethod = PaymentConstants.Cash });

            await act.Should().ThrowAsync<BadRequestException>().WithMessage(ErrorConstants.CashSessionMessage.NoOpenSession);
            _invoice.Payments.Should().BeEmpty();
        }
    }
}
