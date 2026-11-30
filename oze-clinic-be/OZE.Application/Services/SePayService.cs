using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using OZE.Application.Helpers;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Services
{
    // SePay watches the clinic bank account and posts every transaction to api/webhooks/sepay. The patient transfers
    // with the receipt code as content (the VietQR on the cashier page fills it in), so the receipt is found from it.
    public class SePayService : ISePayService
    {
        // PT-261130-123456 written without the dashes (banks often drop or change them): PT261130123456
        private static readonly Regex ReceiptCodePattern = new($"{CashierConstants.ReceiptCodePrefix}(\\d{{6}})(\\d{{6}})", RegexOptions.CultureInvariant);

        private readonly ICashierService _cashier;
        private readonly IConfiguration _configuration;
        private readonly INotificationService? _notifications;

        public SePayService(ICashierService cashier, IConfiguration configuration, INotificationService? notifications = null)
        {
            _cashier = cashier;
            _configuration = configuration;
            _notifications = notifications;
        }

        public CashierTransferAccountResponse GetTransferAccount()
        {
            var bank = Setting(SePayConstants.BankCodeKey);
            var account = Setting(SePayConstants.AccountNumberKey);
            return new CashierTransferAccountResponse
            {
                Enabled = bank != null && account != null,
                BankCode = bank,
                AccountNumber = account,
                AccountName = Setting(SePayConstants.AccountNameKey),
                QrImageUrl = SePayConstants.QrImageUrl
            };
        }

        public bool IsAuthorized(string? authorization)
        {
            var key = Setting(SePayConstants.WebhookApiKeyKey);
            if (key == null || string.IsNullOrWhiteSpace(authorization))
            {
                return false;
            }

            var expected = $"{SePayConstants.AuthorizationScheme} {key}";
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(authorization.Trim()), Encoding.UTF8.GetBytes(expected));
        }

        public async Task<TransferMatchResult?> HandleWebhookAsync(SePayWebhookRequest request, CancellationToken cancellationToken = default)
        {
            var transaction = new BankTransaction
            {
                Provider = SePayConstants.Provider,
                ProviderTransactionId = request.Id,
                Gateway = Cut(request.Gateway, 100),
                AccountNumber = Cut(request.AccountNumber, 50),
                TransactionDate = Cut(request.TransactionDate, 30),
                TransferType = (request.TransferType ?? string.Empty).Trim().ToLowerInvariant(),
                Amount = MoneyHelper.Round(request.TransferAmount),
                Content = Cut(request.Content, 500),
                ReferenceCode = Cut(request.ReferenceCode, 100),
                ReceiptCode = ReceiptCodeOf(request.Code) ?? ReceiptCodeOf(request.Content) ?? ReceiptCodeOf(request.Description),
                CreatedAt = ClinicClock.UtcNow
            };

            var result = await _cashier.ApplyBankTransactionAsync(transaction, cancellationToken);
            if (result != null)
            {
                await NotifyAsync(result, transaction.Amount, cancellationToken);
            }

            return result;
        }

        // "CK PT261130123456 thanh toan" -> "PT-261130-123456"
        public static string? ReceiptCodeOf(string? text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var compact = new string(text.ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
            var match = ReceiptCodePattern.Match(compact);
            return match.Success ? $"{CashierConstants.ReceiptCodePrefix}-{match.Groups[1].Value}-{match.Groups[2].Value}" : null;
        }

        // The receptionist who made the receipt hears what the money did to it
        private async Task NotifyAsync(TransferMatchResult result, decimal amount, CancellationToken cancellationToken)
        {
            if (_notifications == null || result.ReceivedByUserId == null)
            {
                return;
            }

            var content = result.Status switch
            {
                SePayConstants.Status.Matched => new NotificationContent(NotificationConstants.Text.TransferReceivedTitle,
                    string.Format(NotificationConstants.Text.TransferReceivedMessage, result.ReceiptCode, Money(amount))),
                SePayConstants.Status.AmountMismatch => new NotificationContent(NotificationConstants.Text.TransferCheckTitle,
                    string.Format(NotificationConstants.Text.TransferAmountMismatchMessage, result.ReceiptCode, Money(amount), Money(result.ReceiptAmount))),
                SePayConstants.Status.ReceiptNotPending => new NotificationContent(NotificationConstants.Text.TransferCheckTitle,
                    string.Format(NotificationConstants.Text.TransferNotPendingMessage, result.ReceiptCode, Money(amount))),
                _ => null
            };
            if (content == null)
            {
                return;
            }

            try
            {
                await _notifications.NotifyUsersAsync(new[] { result.ReceivedByUserId },
                    content with { ReferenceType = NotificationConstants.Reference.Payment, ReferenceId = result.ReceiptCode }, cancellationToken);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // The money is already recorded; a lost notification must not make SePay send the transaction again
            }
        }

        private static string Money(decimal amount) => string.Format(CultureInfo.GetCultureInfo("vi-VN"), "{0:N0} ₫", amount);

        private string? Setting(string key)
        {
            var value = _configuration[key];
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static string? Cut(string? value, int max)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var trimmed = value.Trim();
            return trimmed.Length <= max ? trimmed : trimmed[..max];
        }
    }
}
