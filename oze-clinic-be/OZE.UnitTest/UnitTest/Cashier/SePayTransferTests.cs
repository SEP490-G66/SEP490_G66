using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Moq;
using OZE.Application.Interfaces;
using OZE.Application.Services;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;
using Xunit;

namespace OZE.UnitTest.Services.Cashier
{
    // SePay webhook: a transfer whose content holds a waiting receipt code and exactly its total confirms the receipt
    // for the receptionist who made it; anything else is kept and the receipt stays waiting
    [Trait("Tab", "Cashier-SePay")]
    public class SePayTransferTests
    {
        private const string Code = "PT-261130-123456";
        private const string Receptionist = "receptionist-user";
        private readonly Mock<ICashierRepository> _repo = new();
        private readonly Mock<INotificationService> _notifications = new();
        private readonly SePayService _sePay;
        private readonly Invoice _invoice;
        private readonly List<Payment> _payments = new();
        private readonly List<BankTransaction> _saved = new();

        public SePayTransferTests()
        {
            var cashier = new CashierService(_repo.Object, new Mock<ICashSessionRepository>().Object, new Mock<IAuditLogService>().Object);
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                [SePayConstants.BankCodeKey] = "TPBank",
                [SePayConstants.AccountNumberKey] = "0123456789",
                [SePayConstants.AccountNameKey] = "NHA KHOA OZE",
                [SePayConstants.WebhookApiKeyKey] = "secret-key"
            }).Build();
            _sePay = new SePayService(cashier, configuration, _notifications.Object);

            _invoice = new Invoice { Id = 70, PatientId = 3, FinalAmount = 1000000, PaymentStatus = InvoiceConstants.Unpaid };
            AddLine(600000);
            AddLine(400000);
            _repo.Setup(r => r.ExecuteInTransactionAsync(It.IsAny<Func<Task<TransferMatchResult?>>>(), It.IsAny<CancellationToken>()))
                .Returns((Func<Task<TransferMatchResult?>> action, CancellationToken _) => action());
            _repo.Setup(r => r.GetTrackedReceiptPaymentsByCodeAsync(Code, It.IsAny<CancellationToken>())).ReturnsAsync(_payments);
            _repo.Setup(r => r.GetTrackedReceiptPaymentsByCodeAsync(It.Is<string>(c => c != Code), It.IsAny<CancellationToken>())).ReturnsAsync(new List<Payment>());
            _repo.Setup(r => r.AddBankTransactionAsync(It.IsAny<BankTransaction>(), It.IsAny<CancellationToken>()))
                .Callback<BankTransaction, CancellationToken>((t, _) => _saved.Add(t))
                .Returns(Task.CompletedTask);
        }

        private void AddLine(decimal amount)
        {
            var payment = new Payment
            {
                Invoice = _invoice,
                Amount = amount,
                PaymentMethod = PaymentConstants.BankTransfer,
                PaymentStatus = PaymentConstants.Pending,
                ReceiptCode = Code,
                CreatedByUserId = Receptionist
            };
            _invoice.Payments.Add(payment);
            _payments.Add(payment);
        }

        private static SePayWebhookRequest Transfer(decimal amount, string content = "CK PT261130123456 thanh toan", string type = "in") => new()
        {
            Id = 9001,
            Gateway = "TPBank",
            TransferType = type,
            TransferAmount = amount,
            Content = content,
            ReferenceCode = "FT2633400001"
        };

#if !REPORT_TESTS
        // UTCID01 (N): exact amount, code without dashes → every line confirmed for the receptionist, who is told
        [Fact]
        public async Task HandleWebhookAsync_ShouldConfirmReceipt_WhenCodeAndAmountMatch()
        {
            var result = await _sePay.HandleWebhookAsync(Transfer(1000000));

            result!.Status.Should().Be(SePayConstants.Status.Matched);
            _payments.Should().OnlyContain(p => p.PaymentStatus == PaymentConstants.Confirmed && p.ConfirmedByUserId == Receptionist && p.PaidAt != null);
            _invoice.PaymentStatus.Should().Be(InvoiceConstants.Paid);
            _saved.Should().ContainSingle().Which.ReceiptCode.Should().Be(Code);
            _notifications.Verify(n => n.NotifyUsersAsync(It.Is<IEnumerable<string?>>(ids => ids.Contains(Receptionist)),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.TransferReceivedTitle), It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // UTCID02 (A): less money than the receipt → stays waiting, the receptionist is asked to check
        [Fact]
        public async Task HandleWebhookAsync_ShouldKeepPending_WhenAmountDiffers()
        {
            var result = await _sePay.HandleWebhookAsync(Transfer(900000));

            result!.Status.Should().Be(SePayConstants.Status.AmountMismatch);
            _payments.Should().OnlyContain(p => p.PaymentStatus == PaymentConstants.Pending);
            _saved.Single().Status.Should().Be(SePayConstants.Status.AmountMismatch);
            _notifications.Verify(n => n.NotifyUsersAsync(It.IsAny<IEnumerable<string?>>(),
                It.Is<NotificationContent>(c => c.Title == NotificationConstants.Text.TransferCheckTitle), It.IsAny<CancellationToken>()), Times.Once);
        }
#endif

#if !REPORT_TESTS
        // UTCID03 (A): the receipt was already confirmed by hand
        [Fact]
        public async Task HandleWebhookAsync_ShouldNotTouchReceipt_WhenNotPending()
        {
            _payments.ForEach(p => p.PaymentStatus = PaymentConstants.Confirmed);

            var result = await _sePay.HandleWebhookAsync(Transfer(1000000));

            result!.Status.Should().Be(SePayConstants.Status.ReceiptNotPending);
        }
#endif

#if !REPORT_TESTS
        // UTCID04 (B): no receipt code in the content → only kept
        [Fact]
        public async Task HandleWebhookAsync_ShouldKeepUnmatched_WhenNoCode()
        {
            var result = await _sePay.HandleWebhookAsync(Transfer(1000000, "chuyen tien"));

            result!.Status.Should().Be(SePayConstants.Status.Unmatched);
            _saved.Single().ReceiptCode.Should().BeNull();
            _notifications.Verify(n => n.NotifyUsersAsync(It.IsAny<IEnumerable<string?>>(), It.IsAny<NotificationContent>(), It.IsAny<CancellationToken>()), Times.Never);
        }
#endif

#if !REPORT_TESTS
        // UTCID05 (B): money going out is ignored
        [Fact]
        public async Task HandleWebhookAsync_ShouldIgnore_MoneyOut()
        {
            var result = await _sePay.HandleWebhookAsync(Transfer(1000000, type: "out"));

            result!.Status.Should().Be(SePayConstants.Status.Ignored);
            _payments.Should().OnlyContain(p => p.PaymentStatus == PaymentConstants.Pending);
        }
#endif

#if !REPORT_TESTS
        // UTCID06 (B): SePay sends the same transaction again → nothing more happens
        [Fact]
        public async Task HandleWebhookAsync_ShouldDoNothing_WhenSentAgain()
        {
            _repo.Setup(r => r.BankTransactionExistsAsync(SePayConstants.Provider, 9001, It.IsAny<CancellationToken>())).ReturnsAsync(true);

            var result = await _sePay.HandleWebhookAsync(Transfer(1000000));

            result.Should().BeNull();
            _saved.Should().BeEmpty();
            _payments.Should().OnlyContain(p => p.PaymentStatus == PaymentConstants.Pending);
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData("PT-261130-123456", Code)]
        [InlineData("NGUYEN VAN A CK pt261130123456", Code)]
        [InlineData("PT 261130 123456", Code)]
        [InlineData("PT26113012345", null)]
        [InlineData(null, null)]
        public void ReceiptCodeOf_ShouldFindCode(string? text, string? expected)
        {
            SePayService.ReceiptCodeOf(text).Should().Be(expected);
        }
#endif

#if !REPORT_TESTS
        [Theory]
        [InlineData("Apikey secret-key", true)]
        [InlineData("Apikey wrong", false)]
        [InlineData("secret-key", false)]
        [InlineData(null, false)]
        public void IsAuthorized_ShouldCheckApiKey(string? header, bool expected)
        {
            _sePay.IsAuthorized(header).Should().Be(expected);
        }
#endif

#if !REPORT_TESTS
        [Fact]
        public void GetTransferAccount_ShouldReturnConfiguredAccount()
        {
            var account = _sePay.GetTransferAccount();

            account.Enabled.Should().BeTrue();
            account.BankCode.Should().Be("TPBank");
            account.AccountNumber.Should().Be("0123456789");
        }
#endif
    }
}
