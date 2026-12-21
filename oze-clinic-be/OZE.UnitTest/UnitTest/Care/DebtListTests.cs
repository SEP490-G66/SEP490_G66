using FluentAssertions;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Care
{
    // OZ-PAY-07 Debts (công nợ): view only
    [Trait("Tab", "OZ-PAY-07")]
    public class DebtListTests
    {
        private readonly Mock<ICareRepository> _repo = new();
        private readonly DebtService _service;

        public DebtListTests()
        {
            _service = new DebtService(_repo.Object);
        }

        // the list shows what is left on each invoice, oldest first, with the total of every open invoice
        // OZ-PAY-07 DebtAndReminder UTC001
        // [UTC001] Type: Normal
        // Pre-conditions: Can connect with server
        //   Invoice A: 1,000 unpaid, created today
        //   Invoice B: 300, 100 paid, created 30 days ago
        // Input: PageNumber=1
        //   PageSize=10
        // Expected: Return: T
        //   Exception: N/A
        //   Log Message: N/A
        [Fact]
        public async Task Debts_OldestFirst_WithTotal()
        {
            var recent = new Invoice
            {
                Id = 1, InvoiceNumber = "A", FinalAmount = 1000, PaidAmount = 0, PaymentStatus = InvoiceConstants.Unpaid,
                CreatedAt = DateTimeOffset.UtcNow, Patient = new Patient { FullName = "A" }
            };
            var old = new Invoice
            {
                Id = 2, InvoiceNumber = "B", FinalAmount = 300, PaidAmount = 100, PaymentStatus = InvoiceConstants.PartiallyPaid,
                CreatedAt = DateTimeOffset.UtcNow.AddDays(-30), Patient = new Patient { FullName = "B" }
            };
            _repo.Setup(r => r.GetOpenInvoicesAsync(null, It.IsAny<CancellationToken>())).ReturnsAsync(new List<Invoice> { recent, old });

            var result = await _service.GetDebtsAsync(new DebtQuery());

            result.Items.Select(x => x.InvoiceId).Should().Equal(2, 1);
            result.Items[0].RemainingAmount.Should().Be(200);
            result.TotalRemaining.Should().Be(1200);
        }
    }
}
