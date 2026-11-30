using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    /// <summary>
    /// Tích hợp SePay: thông tin tài khoản nhận chuyển khoản (VietQR) và webhook báo tiền về.
    /// </summary>
    public interface ISePayService
    {
        /// <summary>Tài khoản phòng khám để trang thu ngân vẽ mã VietQR.</summary>
        CashierTransferAccountResponse GetTransferAccount();

        /// <summary>Header Authorization của webhook có đúng API key đã cấu hình không.</summary>
        bool IsAuthorized(string? authorization);

        /// <summary>Ghi nhận giao dịch SePay gửi về và tự xác nhận phiếu chuyển khoản khớp.</summary>
        Task<TransferMatchResult?> HandleWebhookAsync(SePayWebhookRequest request, CancellationToken cancellationToken = default);
    }
}
