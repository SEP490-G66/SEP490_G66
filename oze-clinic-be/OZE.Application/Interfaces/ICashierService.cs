using OZE.Common.Models;
using OZE.Common.Models.Base;
using OZE.Domain.Entities;

namespace OZE.Application.Interfaces
{
    /// <summary>
    /// Service quản lý các nghiệp vụ thu ngân của Lễ tân: Thanh toán, Thanh toán theo đợt,
    /// Ghi nhận thu tiền và đồng bộ chi phí kế hoạch điều trị. Bệnh nhân luôn thanh toán sau khi làm.
    /// </summary>
    public interface ICashierService
    {
        /// <summary>Lấy danh sách bệnh nhân phân trang phục vụ màn hình danh sách thu ngân.</summary>
        Task<PagedResult<CashierPatientSummaryResponse>> GetPatientsAsync(CashierPatientQuery query, CancellationToken cancellationToken = default);

        /// <summary>Truy vấn danh sách công nợ và các khoản cần thanh toán của bệnh nhân theo bộ lọc.</summary>
        Task<CashierDebtListResponse> GetDebtsAsync(CashierDebtQuery query, CancellationToken cancellationToken = default);
        // Tells the patient (in the app) how much they still owe
        Task<CashierDebtReminderResponse> RemindDebtAsync(int patientId, string userId, CancellationToken cancellationToken = default);

        /// <summary>Lấy chi tiết tài khoản thu ngân, số dư tạm ứng và lịch sử thanh toán của một bệnh nhân.</summary>
        Task<CashierAccountResponse> GetAccountAsync(int patientId, CancellationToken cancellationToken = default);

        /// <summary>Tìm kiếm danh sách gợi ý bệnh nhân phục vụ chức năng chọn nhanh tại quầy thu ngân.</summary>
        Task<List<CashierPatientOption>> GetPatientOptionsAsync(string? search, CancellationToken cancellationToken = default);

        /// <summary>Đưa tiền chụp của một chỉ định chụp vào hóa đơn lượt khám (bệnh nhân thanh toán sau lượt khám).</summary>
        Task AddImagingChargeAsync(long imagingRequestId, string userId, CancellationToken cancellationToken = default);

        /// <summary>Gỡ tiền chụp của một chỉ định chưa thanh toán khỏi hóa đơn lượt khám; báo lỗi khi đã thu tiền cho nó.</summary>
        Task RemoveImagingChargeAsync(long imagingRequestId, CancellationToken cancellationToken = default);

        /// <summary>Đưa tiền các thủ thuật tiểu phẫu (đã lưu) vào hóa đơn lượt khám; bệnh nhân thanh toán một lần sau lượt khám.</summary>
        Task AddMinorSurgeryChargesAsync(long appointmentId, int patientId, IReadOnlyList<MinorSurgeryProcedure> procedures, string userId, CancellationToken cancellationToken = default);

        /// <summary>Tạo biên lai / phiếu thu tiền mới cho bệnh nhân.</summary>
        Task<CashierReceiptData> CreateReceiptAsync(CreateReceiptRequest request, string userId, CancellationToken cancellationToken = default);

        // A transfer receipt still waiting: its items, amounts and method are replaced, its code stays (cash confirms it)
        Task<CashierReceiptData> UpdateReceiptAsync(int patientId, string receiptId, UpdateReceiptRequest request, string userId, CancellationToken cancellationToken = default);

        /// <summary>Xác nhận phiếu thu tiền đã hoàn tất giao dịch.</summary>
        Task<CashierReceiptData> ConfirmReceiptAsync(int patientId, string receiptId, string userId, string? transactionReference, CancellationToken cancellationToken = default);

        /// <summary>Hủy hoặc từ chối phiếu thu tiền với lý do cụ thể.</summary>
        Task<CashierReceiptData> RejectReceiptAsync(int patientId, string receiptId, string userId, string? reason, CancellationToken cancellationToken = default);

        /// <summary>Quản lý phiếu thu: phiếu thu lập trong một ngày (kèm tổng của ngày) hoặc các phiếu mới nhất của mọi ngày,
        /// kèm nội dung từng dòng và ca thu còn mở hay không.</summary>
        Task<CashierReceiptListResponse> GetReceiptsAsync(CashierReceiptQuery query, CancellationToken cancellationToken = default);

        /// <summary>Hoàn tác phiếu đã thu ghi sai: chỉ lễ tân đã thu phiếu, khi ca thu của họ còn mở; bắt buộc có lý do.</summary>
        Task<CashierReceiptData> UndoReceiptAsync(int patientId, string receiptId, string userId, string? reason, CancellationToken cancellationToken = default);

        /// <summary>Báo quản lý một phiếu ghi sai khi ca thu đã đóng.</summary>
        Task<CashierReceiptData> ReportReceiptAsync(int patientId, string receiptId, string userId, string? note, CancellationToken cancellationToken = default);

        /// <summary>
        /// Đồng bộ chi phí và hóa đơn kế hoạch điều trị sau khi hoàn tất một phiên thực hiện dịch vụ.
        /// </summary>
        Task OnSessionChangedAsync(long planId, long stageId, int? doctorId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Đồng bộ hóa đơn kế hoạch sau khi bác sĩ tạo phiên bản mới của kế hoạch.
        /// </summary>
        Task OnPlanChangedAsync(long planId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Ghi nhận giao dịch ngân hàng từ cổng thanh toán (SePay) và tự xác nhận phiếu chuyển khoản khớp mã và số tiền.
        /// Trả về null khi giao dịch đã được ghi nhận trước đó.
        /// </summary>
        Task<TransferMatchResult?> ApplyBankTransactionAsync(BankTransaction transaction, CancellationToken cancellationToken = default);
    }
}

