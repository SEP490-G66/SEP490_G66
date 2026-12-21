using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    // Cashier pages of the receptionist: Thanh toán, Thanh toán theo đợt, Ghi nhận thu tiền.
    // Writes need an open cash session (api/cash-sessions).
    [Authorize(Roles = RoleConstants.ReceptionistRole)]
    [Route("api/cashier")]
    public class CashierController : BaseApiController
    {
        private readonly ICashierService _cashierService;

        public CashierController(ICashierService cashierService)
        {
            _cashierService = cashierService;
        }

        /// <summary>
        /// Danh sách Thanh toán: one row per patient with debt and status. SearchKeyword looks at every day;
        /// otherwise Date keeps patients with a session or visit that day (no Date = every day).
        /// </summary>
        [HttpGet("patients")]
        public async Task<ActionResult<ApiResponse<PagedResult<CashierPatientSummaryResponse>>>> GetPatientsAsync(
            [FromQuery] CashierPatientQuery query,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.GetPatientsAsync(query, cancellationToken);
            return Ok(ApiResponse<PagedResult<CashierPatientSummaryResponse>>.SuccessResult(result));
        }

        /// <summary>Nhắc thanh toán: tells the patient in the app how much they still owe.</summary>
        [HttpPost("debts/{patientId:int}/remind")]
        public async Task<ActionResult<ApiResponse<CashierDebtReminderResponse>>> RemindDebtAsync(int patientId, CancellationToken cancellationToken)
        {
            var result = await _cashierService.RemindDebtAsync(patientId, CurrentUserId ?? string.Empty, cancellationToken);
            return Ok(ApiResponse<CashierDebtReminderResponse>.SuccessResult(result));
        }

        /// <summary>
        /// Công nợ: one row per patient still owing confirmed money, oldest debt first.
        /// Age = lt7 | 7to30 | gt30 (days since OwedSince); TotalOwed sums every matching row.
        /// </summary>
        [HttpGet("debts")]
        public async Task<ActionResult<ApiResponse<CashierDebtListResponse>>> GetDebtsAsync(
            [FromQuery] CashierDebtQuery query,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.GetDebtsAsync(query, cancellationToken);
            return Ok(ApiResponse<CashierDebtListResponse>.SuccessResult(result));
        }

        /// <summary>
        /// Patients for the pickers of Theo đợt / Ghi nhận thu tiền.
        /// </summary>
        [HttpGet("patients/options")]
        public async Task<ActionResult<ApiResponse<List<CashierPatientOption>>>> GetPatientOptionsAsync(
            [FromQuery] string? search,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.GetPatientOptionsAsync(search, cancellationToken);
            return Ok(ApiResponse<List<CashierPatientOption>>.SuccessResult(result));
        }

        /// <summary>
        /// Plans, walk-in visits and receipts of one patient, in the shape of the FE mock data.
        /// </summary>
        [HttpGet("patients/{patientId:int}/account")]
        public async Task<ActionResult<ApiResponse<CashierAccountResponse>>> GetAccountAsync(
            [FromRoute] int patientId,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.GetAccountAsync(patientId, cancellationToken);
            return Ok(ApiResponse<CashierAccountResponse>.SuccessResult(result));
        }

        /// <summary>
        /// A receipt with one or more lines (PERIOD of a session done, VISIT_SERVICE). Cash is confirmed at once;
        /// bank transfer and QR wait for confirmation.
        /// </summary>
        [HttpPost("receipts")]
        public async Task<ActionResult<ApiResponse<CashierReceiptData>>> CreateReceiptAsync(
            [FromBody] CreateReceiptRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.CreateReceiptAsync(request, CurrentUserId ?? string.Empty, cancellationToken);
            return Ok(ApiResponse<CashierReceiptData>.SuccessResult(result, ErrorConstants.CashierMessage.ReceiptSaved));
        }

        /// <summary>Quản lý phiếu thu: phiếu thu lập trong ngày (mặc định hôm nay) kèm tổng của ngày, hoặc allDays=true để lấy các phiếu mới nhất của mọi ngày (take, mặc định 50); lọc theo trạng thái và bệnh nhân / mã phiếu.</summary>
        [HttpGet("receipts")]
        public async Task<ActionResult<ApiResponse<CashierReceiptListResponse>>> GetReceiptsAsync(
            [FromQuery] CashierReceiptQuery query,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.GetReceiptsAsync(query, cancellationToken);
            return Ok(ApiResponse<CashierReceiptListResponse>.SuccessResult(result));
        }

        /// <summary>Sửa phiếu chuyển khoản đang chờ tiền: thay các khoản, số tiền và hình thức, giữ mã phiếu (nội dung chuyển khoản).
        /// Chỉ khi mọi dòng còn chờ; đổi sang tiền mặt thì phiếu được xác nhận ngay.</summary>
        [HttpPut("patients/{patientId:int}/receipts/{receiptId}")]
        public async Task<ActionResult<ApiResponse<CashierReceiptData>>> UpdateReceiptAsync(
            [FromRoute] int patientId,
            [FromRoute] string receiptId,
            [FromBody] UpdateReceiptRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.UpdateReceiptAsync(patientId, receiptId, request, CurrentUserId ?? string.Empty, cancellationToken);
            return Ok(ApiResponse<CashierReceiptData>.SuccessResult(result, ErrorConstants.CashierMessage.ReceiptEdited));
        }

        /// <summary>Xác nhận tay một phiếu chuyển khoản (dự phòng khi SePay không báo về): cần mã giao dịch trên sao kê.</summary>
        [HttpPost("patients/{patientId:int}/receipts/{receiptId}/confirm")]
        public async Task<ActionResult<ApiResponse<CashierReceiptData>>> ConfirmReceiptAsync(
            [FromRoute] int patientId,
            [FromRoute] string receiptId,
            [FromBody] CashierConfirmReceiptRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.ConfirmReceiptAsync(patientId, receiptId, CurrentUserId ?? string.Empty, request.TransactionReference, cancellationToken);
            return Ok(ApiResponse<CashierReceiptData>.SuccessResult(result, ErrorConstants.CashierMessage.ReceiptConfirmed));
        }

        [HttpPost("patients/{patientId:int}/receipts/{receiptId}/reject")]
        public async Task<ActionResult<ApiResponse<CashierReceiptData>>> RejectReceiptAsync(
            [FromRoute] int patientId,
            [FromRoute] string receiptId,
            [FromBody] CashierReceiptReasonRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.RejectReceiptAsync(patientId, receiptId, CurrentUserId ?? string.Empty, request.Reason, cancellationToken);
            return Ok(ApiResponse<CashierReceiptData>.SuccessResult(result, ErrorConstants.CashierMessage.ReceiptRejected));
        }

        /// <summary>Hoàn tác phiếu đã thu ghi sai (sai bệnh nhân, sai số tiền), khi ca thu phiếu của lễ tân còn mở; bắt buộc có lý do.
        /// Chỉ sửa dữ liệu, không trả tiền cho bệnh nhân; lễ tân lập lại phiếu đúng sau đó.</summary>
        [HttpPost("patients/{patientId:int}/receipts/{receiptId}/undo")]
        public async Task<ActionResult<ApiResponse<CashierReceiptData>>> UndoReceiptAsync(
            [FromRoute] int patientId,
            [FromRoute] string receiptId,
            [FromBody] CashierReceiptReasonRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.UndoReceiptAsync(patientId, receiptId, CurrentUserId ?? string.Empty, request.Reason, cancellationToken);
            return Ok(ApiResponse<CashierReceiptData>.SuccessResult(result, ErrorConstants.CashierMessage.ReceiptUndone));
        }

        /// <summary>Báo quản lý một phiếu ghi sai khi ca thu đã đóng.</summary>
        [HttpPost("patients/{patientId:int}/receipts/{receiptId}/report")]
        public async Task<ActionResult<ApiResponse<CashierReceiptData>>> ReportReceiptAsync(
            [FromRoute] int patientId,
            [FromRoute] string receiptId,
            [FromBody] CashierReceiptReasonRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.ReportReceiptAsync(patientId, receiptId, CurrentUserId ?? string.Empty, request.Reason, cancellationToken);
            return Ok(ApiResponse<CashierReceiptData>.SuccessResult(result, ErrorConstants.CashierMessage.ReceiptReported));
        }
    }
}
