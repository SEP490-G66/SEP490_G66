using OZE.Common.Models;
using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    // Data access for customer care (follow-up calls), patient debts and end-of-day reconciliation
    public interface ICareRepository
    {
        // ----- follow-up calls -----
        Task<Examination?> GetExaminationForContactAsync(long examinationId, CancellationToken cancellationToken = default);
        Task<List<FollowUpContact>> GetContactsAsync(long examinationId, CancellationToken cancellationToken = default);

        // ----- debts -----
        // Invoices still owing money (UNPAID, PARTIALLY_PAID, PENDING_CONFIRMATION), with the patient
        Task<List<Invoice>> GetOpenInvoicesAsync(string? keyword, CancellationToken cancellationToken = default);

        // ----- reconciliation -----
        Task<List<CashSession>> GetSessionsOpenedBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
        Task<List<ConfirmedPaymentRow>> GetConfirmedPaymentsBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
        Task<List<PendingTransferItem>> GetPendingTransfersBeforeAsync(DateTimeOffset to, CancellationToken cancellationToken = default);
        Task<List<RefundOfDayItem>> GetRefundsProcessedBetweenAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
        Task<DailyReconciliation?> GetReconciliationAsync(DateOnly date, CancellationToken cancellationToken = default);
        Task AddReconciliationAsync(DailyReconciliation reconciliation, CancellationToken cancellationToken = default);

        // ----- payment history -----
        Task<(List<PaymentHistoryItem> Items, int Total, decimal Cash, decimal Transfer, decimal Pending)> GetPaymentHistoryAsync(
            PaymentHistoryQuery query, CancellationToken cancellationToken = default);

        Task<Dictionary<string, string>> GetStaffNamesAsync(IEnumerable<string?> userIds, CancellationToken cancellationToken = default);
        Task SaveChangesAsync(CancellationToken cancellationToken = default);
    }
}
