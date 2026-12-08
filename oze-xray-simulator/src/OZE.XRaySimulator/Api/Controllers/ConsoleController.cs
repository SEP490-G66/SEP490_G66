using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using OZE.XRaySimulator.Application;
using OZE.XRaySimulator.Domain.Enums;
using OZE.XRaySimulator.Infrastructure;

namespace OZE.XRaySimulator.Api.Controllers;

// The capture console (wwwroot/console.html): the technician types the patient and the exam items,
// shoots, and exports each picture as a DICOM file to upload into OZE
[ApiController]
[Route("api/v1/console")]
public sealed class ConsoleController : ControllerBase
{
    private readonly IDeviceManager _deviceManager;
    private readonly ISampleImageProvider _sampleImageProvider;
    private readonly IDicomExporter _exporter;

    public ConsoleController(IDeviceManager deviceManager, ISampleImageProvider sampleImageProvider, IDicomExporter exporter)
    {
        _deviceManager = deviceManager;
        _sampleImageProvider = sampleImageProvider;
        _exporter = exporter;
    }

    // The picture the device takes for one exam item (PNG)
    [HttpPost("shots")]
    public async Task<IActionResult> ShootAsync([FromBody] ConsoleShotRequest request, CancellationToken cancellationToken)
    {
        var error = Validate(request, out var modality);
        if (error != null)
        {
            return BadRequest(new { error });
        }

        var png = await PictureAsync(request, modality, cancellationToken);
        return File(png, "image/png");
    }

    // The same picture as a DICOM file carrying what the technician typed
    [HttpPost("dicom")]
    public async Task<IActionResult> ExportAsync([FromBody] ConsoleShotRequest request, CancellationToken cancellationToken)
    {
        var error = Validate(request, out var modality);
        if (error != null)
        {
            return BadRequest(new { error });
        }

        if (string.IsNullOrWhiteSpace(request.PatientId) || string.IsNullOrWhiteSpace(request.PatientName))
        {
            return BadRequest(new { error = "Patient ID and Patient Name are required." });
        }

        DateOnly? birthDate = null;
        if (!string.IsNullOrWhiteSpace(request.BirthDate))
        {
            if (!DateOnly.TryParseExact(request.BirthDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return BadRequest(new { error = "Birth Date must be yyyy-mm-dd." });
            }

            birthDate = parsed;
        }

        var png = await PictureAsync(request, modality, cancellationToken);
        var file = _exporter.Export(new DicomExportCommand(
            request.PatientId.Trim(),
            request.PatientName.Trim(),
            birthDate,
            string.IsNullOrWhiteSpace(request.Sex) ? null : request.Sex.Trim().ToUpperInvariant(),
            request.AccessionNumber!.Trim(),
            request.ServiceCode!.Trim(),
            string.IsNullOrWhiteSpace(request.Area) ? null : request.Area.Trim(),
            request.DeviceId!.Trim(),
            modality,
            Math.Max(1, request.SequenceNumber)), png);

        var name = $"{SafeName(request.AccessionNumber)}_{SafeName(request.PatientId)}_{Math.Max(1, request.SequenceNumber)}.dcm";
        return File(file, "application/dicom", name);
    }

    private string? Validate(ConsoleShotRequest request, out ImagingModality modality)
    {
        modality = default;
        if (string.IsNullOrWhiteSpace(request.AccessionNumber) || string.IsNullOrWhiteSpace(request.ServiceCode))
        {
            return "Accession No. and exam type are required.";
        }

        if (!Enum.TryParse(request.Modality, true, out modality))
        {
            return $"Unknown modality '{request.Modality}'.";
        }

        if (string.IsNullOrWhiteSpace(request.DeviceId) || !_deviceManager.TryGetDevice(request.DeviceId.Trim(), out var device) || device == null)
        {
            return $"Device '{request.DeviceId}' was not found.";
        }

        return device.SupportedModalities.Contains(modality) ? null : $"Device '{device.Id}' cannot take {modality}.";
    }

    // One sample picture per service code; the sequence number varies the watermark
    private Task<byte[]> PictureAsync(ConsoleShotRequest request, ImagingModality modality, CancellationToken cancellationToken) =>
        _sampleImageProvider.GetSampleImageWithWatermarkAsync(
            modality,
            request.Area,
            $"CON-{SafeName(request.AccessionNumber)}",
            Math.Max(1, request.SequenceNumber),
            request.ServiceCode,
            cancellationToken);

    private static string SafeName(string? value) =>
        new string((value ?? string.Empty).Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '_').ToArray());
}

public sealed record ConsoleShotRequest
{
    public string? PatientId { get; init; }
    public string? PatientName { get; init; }
    // yyyy-mm-dd
    public string? BirthDate { get; init; }
    // F, M or O
    public string? Sex { get; init; }
    public string? AccessionNumber { get; init; }
    // Imaging service code, e.g. PANORAMIC; picks the sample picture
    public string? ServiceCode { get; init; }
    public string? Modality { get; init; }
    public string? Area { get; init; }
    public string? DeviceId { get; init; }
    public int SequenceNumber { get; init; } = 1;
}
