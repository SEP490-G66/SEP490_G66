using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    // ICD-10 codes (final diagnosis) and procedure names (treatment sessions): every staff member reads them,
    // the clinic manager adds, changes and turns them off
    [ApiController]
    [Authorize]
    [Route("api")]
    public class CatalogsController : ControllerBase
    {
        private readonly ICatalogService _catalogService;

        public CatalogsController(ICatalogService catalogService)
        {
            _catalogService = catalogService;
        }

        [HttpGet("icd10-codes")]
        [Authorize(Roles = $"{RoleConstants.DoctorRole},{RoleConstants.ReceptionistRole},{RoleConstants.DentalImagingTechnicianRole},{RoleConstants.ClinicManagerRole}")]
        public async Task<ActionResult<ApiResponse<List<Icd10CodeResponse>>>> GetIcd10CodesAsync([FromQuery] CatalogQueryRequest query, CancellationToken cancellationToken)
        {
            var codes = await _catalogService.GetIcd10CodesAsync(query, cancellationToken);
            return Ok(ApiResponse<List<Icd10CodeResponse>>.SuccessResult(codes));
        }

        [HttpPost("icd10-codes")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<Icd10CodeResponse>>> CreateIcd10CodeAsync([FromBody] SaveIcd10CodeRequest request, CancellationToken cancellationToken)
        {
            var code = await _catalogService.CreateIcd10CodeAsync(request, cancellationToken);
            return Ok(ApiResponse<Icd10CodeResponse>.SuccessResult(code, ErrorConstants.CatalogMessage.Icd10CodeSaved));
        }

        [HttpPut("icd10-codes/{id:int}")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<Icd10CodeResponse>>> UpdateIcd10CodeAsync(int id, [FromBody] SaveIcd10CodeRequest request, CancellationToken cancellationToken)
        {
            var code = await _catalogService.UpdateIcd10CodeAsync(id, request, cancellationToken);
            return Ok(ApiResponse<Icd10CodeResponse>.SuccessResult(code, ErrorConstants.CatalogMessage.Icd10CodeSaved));
        }

        [HttpGet("procedure-catalog")]
        [Authorize(Roles = $"{RoleConstants.DoctorRole},{RoleConstants.ReceptionistRole},{RoleConstants.DentalImagingTechnicianRole},{RoleConstants.ClinicManagerRole}")]
        public async Task<ActionResult<ApiResponse<List<ProcedureCatalogItemResponse>>>> GetProceduresAsync([FromQuery] CatalogQueryRequest query, CancellationToken cancellationToken)
        {
            var items = await _catalogService.GetProceduresAsync(query, cancellationToken);
            return Ok(ApiResponse<List<ProcedureCatalogItemResponse>>.SuccessResult(items));
        }

        [HttpPost("procedure-catalog")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ProcedureCatalogItemResponse>>> CreateProcedureAsync([FromBody] SaveProcedureCatalogItemRequest request, CancellationToken cancellationToken)
        {
            var item = await _catalogService.CreateProcedureAsync(request, cancellationToken);
            return Ok(ApiResponse<ProcedureCatalogItemResponse>.SuccessResult(item, ErrorConstants.CatalogMessage.ProcedureSaved));
        }

        [HttpPut("procedure-catalog/{id:int}")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ProcedureCatalogItemResponse>>> UpdateProcedureAsync(int id, [FromBody] SaveProcedureCatalogItemRequest request, CancellationToken cancellationToken)
        {
            var item = await _catalogService.UpdateProcedureAsync(id, request, cancellationToken);
            return Ok(ApiResponse<ProcedureCatalogItemResponse>.SuccessResult(item, ErrorConstants.CatalogMessage.ProcedureSaved));
        }
    }
}
