using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    // The manager's side of "Quản lý phiếu thu": receipts reported as wrong after their shift closed, voided here (BR-TT-13)
    [Authorize(Roles = RoleConstants.ClinicManagerRole)]
    [Route("api/cashier-manager")]
    public class CashierManagerController : BaseApiController
    {
        private readonly ICashierService _cashierService;

        public CashierManagerController(ICashierService cashierService)
        {
            _cashierService = cashierService;
        }

        [HttpGet("receipts")]
        public async Task<ActionResult<ApiResponse<List<CashierReceiptListItem>>>> GetReceiptsAsync(
            [FromQuery] CashierReceiptQuery query,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.GetReceiptsAsync(query, cancellationToken);
            return Ok(ApiResponse<List<CashierReceiptListItem>>.SuccessResult(result));
        }

        [HttpPost("patients/{patientId:int}/receipts/{receiptId}/void")]
        public async Task<ActionResult<ApiResponse<CashierReceiptData>>> VoidReceiptAsync(
            [FromRoute] int patientId,
            [FromRoute] string receiptId,
            [FromBody] CashierReceiptReasonRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.VoidReceiptAsync(patientId, receiptId, CurrentUserId ?? string.Empty, byManager: true, request.Reason, cancellationToken);
            return Ok(ApiResponse<CashierReceiptData>.SuccessResult(result, ErrorConstants.CashierMessage.ReceiptVoided));
        }
    }
}
