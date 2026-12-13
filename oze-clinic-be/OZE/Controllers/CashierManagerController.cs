using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    // The manager's side of "Quản lý phiếu thu" (read only): receipts undone at the desk and receipts reported as wrong after
    // their shift closed (BR-TT-13). Managers do not undo receipts.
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
        public async Task<ActionResult<ApiResponse<CashierReceiptListResponse>>> GetReceiptsAsync(
            [FromQuery] CashierReceiptQuery query,
            CancellationToken cancellationToken)
        {
            var result = await _cashierService.GetReceiptsAsync(query, cancellationToken);
            return Ok(ApiResponse<CashierReceiptListResponse>.SuccessResult(result));
        }
    }
}
