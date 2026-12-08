using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OZE.Application.Interfaces;
using OZE.Common.Constants;
using OZE.Common.Models;
using OZE.Common.Models.Base;

namespace OZE.Controllers
{
    // The capture software of the X-ray machines, simulated on "Chụp chiếu" (tab "Phần mềm máy chụp"). Nothing is
    // stored here: the technician uploads the exported DICOM file afterwards like one from a real machine.
    [ApiController]
    [Authorize(Roles = RoleConstants.DentalImagingTechnicianRole)]
    [Route("api/imaging-console")]
    public class ImagingConsoleController : BaseApiController
    {
        private readonly IImagingConsoleService _console;

        public ImagingConsoleController(IImagingConsoleService console)
        {
            _console = console;
        }

        /// <summary>
        /// The simulated machines and the device modalities each one can take.
        /// </summary>
        [HttpGet("devices")]
        public ActionResult<ApiResponse<List<ImagingConsoleDevice>>> GetDevices() =>
            Ok(ApiResponse<List<ImagingConsoleDevice>>.SuccessResult(_console.GetDevices()));

        /// <summary>
        /// Takes one shot: returns the PNG.
        /// </summary>
        [HttpPost("shots")]
        public async Task<IActionResult> ShootAsync([FromBody] ImagingConsoleShot shot, CancellationToken cancellationToken)
        {
            var png = await _console.ShootAsync(shot, cancellationToken);
            return File(png, ImagingConsoleConstants.PngMimeType);
        }

        /// <summary>
        /// Exports the shot as a DICOM file named {accession}_{patient}_{sequence}.dcm.
        /// </summary>
        [HttpPost("dicom")]
        public async Task<IActionResult> ExportAsync([FromBody] ImagingConsoleShot shot, CancellationToken cancellationToken)
        {
            var (data, name) = await _console.ExportDicomAsync(shot, cancellationToken);
            return File(data, ImagingConsoleConstants.DicomMimeType, name);
        }
    }
}
