using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ServicesController : ControllerBase
    {
        private readonly IClinicServiceService _clinicService;

        public ServicesController(IClinicServiceService clinicService)
        {
            _clinicService = clinicService;
        }

        /// <summary>
        /// Retrieves a paginated list of clinic services with optional filtering, search, and sorting.
        /// </summary>
        [HttpGet]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<PagedResult<ServiceDto>>>> GetServicesAsync(
            [FromQuery] ServiceQueryParameters query,
            CancellationToken cancellationToken)
        {
            // Variants (also the inactive ones) are only for the manager, like GET {id}/variants
            query.IncludeVariants = query.IncludeVariants && User.IsInRole(RoleConstants.ClinicManagerRole);
            var result = await _clinicService.GetServicesAsync(query, cancellationToken);
            return Ok(result);
        }

        /// <summary>
        /// Next free "DVnnn" code for a new service. Requires ClinicManager role.
        /// </summary>
        [HttpGet("next-code")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<string>>> GetNextServiceCodeAsync(CancellationToken cancellationToken)
        {
            return Ok(await _clinicService.GetNextServiceCodeAsync(cancellationToken));
        }

        /// <summary>
        /// Retrieves all active clinic services (useful for booking forms and dropdown menus).
        /// </summary>
        [HttpGet("active")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<IReadOnlyList<ServiceDto>>>> GetActiveServicesAsync(
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.GetActiveServicesAsync(cancellationToken);
            return Ok(result);
        }

        /// <summary>
        /// Services shown on the public website (menu, home page, service pages), in menu order, with their active variants.
        /// </summary>
        [HttpGet("website")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<List<WebsiteServiceResponse>>>> GetWebsiteServicesAsync(CancellationToken cancellationToken)
        {
            return Ok(await _clinicService.GetWebsiteServicesAsync(cancellationToken));
        }

        /// <summary>
        /// Retrieves a single clinic service by its ID.
        /// </summary>
        [HttpGet("{id:int}")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<ServiceDto>>> GetServiceByIdAsync(
            [FromRoute] int id,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.GetServiceByIdAsync(id, cancellationToken);
            if (!result.Success)
            {
                return NotFound(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Retrieves a single clinic service by its unique service code.
        /// </summary>
        [HttpGet("by-code/{code}")]
        [AllowAnonymous]
        public async Task<ActionResult<ApiResponse<ServiceDto>>> GetServiceByCodeAsync(
            [FromRoute] string code,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.GetServiceByCodeAsync(code, cancellationToken);
            if (!result.Success)
            {
                return NotFound(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Creates a new clinic service. Requires ClinicManager role.
        /// </summary>
        [HttpPost]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceDto>>> CreateServiceAsync(
            [FromBody] CreateServiceRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.CreateServiceAsync(request, cancellationToken);
            if (!result.Success)
            {
                return BadRequest(result);
            }

            return CreatedAtAction(
                nameof(GetServiceByIdAsync),
                new { id = result.Data!.Id },
                result);
        }

        /// <summary>
        /// Updates an existing clinic service. Requires ClinicManager role.
        /// </summary>
        [HttpPut("{id:int}")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceDto>>> UpdateServiceAsync(
            [FromRoute] int id,
            [FromBody] UpdateServiceRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.UpdateServiceAsync(id, request, cancellationToken);
            if (!result.Success)
            {
                if (result.Message == ErrorConstants.ServiceMessage.ServiceNotFound)
                {
                    return NotFound(result);
                }
                return BadRequest(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Sets the treatment template of a clinic service (the sessions and the share of the cost collected in each),
        /// used to fill in the sessions when the doctor plans the service. Requires ClinicManager role.
        /// </summary>
        [HttpPut("{id:int}/session-template")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceDto>>> SaveSessionTemplateAsync(
            [FromRoute] int id,
            [FromBody] SaveServiceSessionTemplateRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.SaveSessionTemplateAsync(id, request, cancellationToken);
            if (!result.Success)
            {
                if (result.Message == ErrorConstants.ServiceMessage.ServiceNotFound)
                {
                    return NotFound(result);
                }
                return BadRequest(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Toggles or updates the active status of a clinic service. Requires ClinicManager role.
        /// </summary>
        [HttpPatch("{id:int}/status")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceDto>>> ToggleStatusAsync(
            [FromRoute] int id,
            [FromBody] ToggleServiceStatusRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.ToggleServiceStatusAsync(id, request.IsActive, cancellationToken);
            if (!result.Success)
            {
                if (result.Message == ErrorConstants.ServiceMessage.ServiceNotFound)
                {
                    return NotFound(result);
                }
                return BadRequest(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Number of booked (pending / confirmed) appointments of today or later that use the service, shown as a
        /// warning before it is turned off. Requires ClinicManager role.
        /// </summary>
        [HttpGet("{id:int}/deactivation-impact")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceDeactivationImpactDto>>> GetDeactivationImpactAsync(
            [FromRoute] int id,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.GetDeactivationImpactAsync(id, cancellationToken);
            return result.Success ? Ok(result) : NotFound(result);
        }

        /// <summary>
        /// Deactivates a clinic service (SDS Section 7.5). Requires ClinicManager role.
        /// </summary>
        [HttpPatch("{id:int}/deactivate")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceDto>>> DeactivateServiceAsync(
            [FromRoute] int id,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.DeactivateServiceAsync(id, cancellationToken);
            if (!result.Success)
            {
                if (result.Message == ErrorConstants.ServiceMessage.ServiceNotFound)
                {
                    return NotFound(result);
                }
                return BadRequest(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Activates a clinic service. Requires ClinicManager role.
        /// </summary>
        [HttpPatch("{id:int}/activate")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceDto>>> ActivateServiceAsync(
            [FromRoute] int id,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.ActivateServiceAsync(id, cancellationToken);
            if (!result.Success)
            {
                if (result.Message == ErrorConstants.ServiceMessage.ServiceNotFound)
                {
                    return NotFound(result);
                }
                return BadRequest(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Deletes a clinic service. If the service is referenced by invoices or treatment plans, deletion is rejected. Requires ClinicManager role.
        /// </summary>
        [HttpDelete("{id:int}")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<bool>>> DeleteServiceAsync(
            [FromRoute] int id,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.DeleteServiceAsync(id, cancellationToken);
            if (!result.Success)
            {
                if (result.Message == ErrorConstants.ServiceMessage.ServiceNotFound)
                {
                    return NotFound(result);
                }
                return BadRequest(result);
            }

            return Ok(result);
        }

        /// <summary>
        /// Lists every variant of a service, active and inactive. Requires ClinicManager role.
        /// </summary>
        [HttpGet("{serviceId:int}/variants")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<IReadOnlyList<ServiceVariantDto>>>> GetVariantsAsync(
            [FromRoute] int serviceId,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.GetVariantsAsync(serviceId, cancellationToken);
            return result.Success ? Ok(result) : NotFound(result);
        }

        /// <summary>
        /// Adds a variant to a service. Requires ClinicManager role.
        /// </summary>
        [HttpPost("{serviceId:int}/variants")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceVariantDto>>> CreateVariantAsync(
            [FromRoute] int serviceId,
            [FromBody] SaveServiceVariantRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.CreateVariantAsync(serviceId, request, cancellationToken);
            if (!result.Success)
            {
                return VariantFailure(result);
            }

            return StatusCode(StatusCodes.Status201Created, result);
        }

        /// <summary>
        /// Updates a variant of a service. Requires ClinicManager role.
        /// </summary>
        [HttpPut("{serviceId:int}/variants/{variantId:int}")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceVariantDto>>> UpdateVariantAsync(
            [FromRoute] int serviceId,
            [FromRoute] int variantId,
            [FromBody] SaveServiceVariantRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.UpdateVariantAsync(serviceId, variantId, request, cancellationToken);
            return result.Success ? Ok(result) : VariantFailure(result);
        }

        /// <summary>
        /// Sets the treatment template of one variant (the sessions and the amount collected in each). Requires ClinicManager role.
        /// </summary>
        [HttpPut("{serviceId:int}/variants/{variantId:int}/session-template")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceVariantDto>>> SaveVariantSessionTemplateAsync(
            [FromRoute] int serviceId,
            [FromRoute] int variantId,
            [FromBody] SaveServiceSessionTemplateRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.SaveVariantSessionTemplateAsync(serviceId, variantId, request, cancellationToken);
            return result.Success ? Ok(result) : VariantFailure(result);
        }

        /// <summary>
        /// Turns a variant on or off. Requires ClinicManager role.
        /// </summary>
        [HttpPatch("{serviceId:int}/variants/{variantId:int}/status")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<ServiceVariantDto>>> ToggleVariantStatusAsync(
            [FromRoute] int serviceId,
            [FromRoute] int variantId,
            [FromBody] ToggleServiceStatusRequest request,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.ToggleVariantStatusAsync(serviceId, variantId, request.IsActive, cancellationToken);
            return result.Success ? Ok(result) : VariantFailure(result);
        }

        /// <summary>
        /// Deletes a variant that was never booked. Requires ClinicManager role.
        /// </summary>
        [HttpDelete("{serviceId:int}/variants/{variantId:int}")]
        [Authorize(Roles = RoleConstants.ClinicManagerRole)]
        public async Task<ActionResult<ApiResponse<bool>>> DeleteVariantAsync(
            [FromRoute] int serviceId,
            [FromRoute] int variantId,
            CancellationToken cancellationToken)
        {
            var result = await _clinicService.DeleteVariantAsync(serviceId, variantId, cancellationToken);
            return result.Success ? Ok(result) : VariantFailure(result);
        }

        // Not found for a missing service or variant, bad request for everything else
        private ObjectResult VariantFailure<T>(ApiResponse<T> result)
        {
            return result.Message == ErrorConstants.ServiceMessage.ServiceNotFound
                || result.Message == ErrorConstants.ServiceVariantMessage.VariantNotFound
                ? NotFound(result)
                : BadRequest(result);
        }
    }
}
