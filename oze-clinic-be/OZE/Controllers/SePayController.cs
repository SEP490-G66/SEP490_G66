using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    // SePay bank transfers: the clinic account for the VietQR on the cashier page, and the webhook SePay calls
    // for every transaction on that account (set on the SePay dashboard: URL .../api/webhooks/sepay, auth "API Key").
    [ApiController]
    public class SePayController : ControllerBase
    {
        private readonly ISePayService _sePay;
        private readonly ILogger<SePayController> _logger;

        public SePayController(ISePayService sePay, ILogger<SePayController> logger)
        {
            _sePay = sePay;
            _logger = logger;
        }

        /// <summary>
        /// Clinic account to transfer to (bank code, account number, name) and the SePay QR image URL.
        /// Enabled = false when the "SePay" settings are not filled in.
        /// </summary>
        [Authorize(Roles = RoleConstants.ReceptionistRole)]
        [HttpGet("api/cashier/transfer-account")]
        public ActionResult<ApiResponse<CashierTransferAccountResponse>> GetTransferAccountAsync()
        {
            return Ok(ApiResponse<CashierTransferAccountResponse>.SuccessResult(_sePay.GetTransferAccount()));
        }

        /// <summary>
        /// SePay webhook. Header "Authorization: Apikey {SePay:WebhookApiKey}". A transfer whose content holds a waiting
        /// receipt code (PT-yyMMdd-nnnnnn, dashes optional) and exactly its total confirms the receipt. SePay retries
        /// until it gets HTTP 200 with { "success": true }; a transaction sent again is answered the same way.
        /// </summary>
        [AllowAnonymous]
        [HttpPost("api/webhooks/sepay")]
        public async Task<IActionResult> ReceiveWebhookAsync(
            [FromHeader(Name = "Authorization")] string? authorization,
            [FromBody] SePayWebhookRequest request,
            CancellationToken cancellationToken)
        {
            if (!_sePay.IsAuthorized(authorization))
            {
                return Unauthorized(new { success = false });
            }

            var result = await _sePay.HandleWebhookAsync(request, cancellationToken);
            _logger.LogInformation("SePay transaction {TransactionId}: {Status} {ReceiptCode}",
                request.Id, result?.Status ?? "DUPLICATE", result?.ReceiptCode);
            return Ok(new { success = true });
        }
    }
}
