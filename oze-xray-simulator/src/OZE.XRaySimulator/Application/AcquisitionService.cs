using System.Text.Json;
using OZE.XRaySimulator.Domain.Entities;
using OZE.XRaySimulator.Domain.Models;
using OZE.XRaySimulator.Infrastructure;

namespace OZE.XRaySimulator.Application;

/// <summary>
/// Service chịu trách nhiệm thu nhận hình ảnh X-quang giả lập và đóng gói metadata chuẩn DICOM cho mỗi phiên chụp.
/// </summary>
public interface IAcquisitionService
{
    /// <summary>
    /// Thực hiện thu nhận toàn bộ chuỗi ảnh X-quang mẫu cho phiên chụp và trả về tóm tắt ảnh gửi webhook.
    /// </summary>
    /// <param name="session">Phiên chụp X-quang hiện tại.</param>
    /// <param name="device">Thiết bị X-quang đang thực hiện phiên chụp.</param>
    /// <param name="cancellationToken">Token hủy tác vụ bất đồng bộ.</param>
    /// <returns>Danh sách tóm tắt hình ảnh đã thu nhận.</returns>
    Task<IReadOnlyList<WebhookImageSummary>> AcquireImagesForSessionAsync(
        CaptureSession session,
        Device device,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Cài đặt mặc định của <see cref="IAcquisitionService"/> dùng cho môi trường giả lập thiết bị X-quang.
/// </summary>
public sealed class AcquisitionService : IAcquisitionService
{
    private readonly ISampleImageProvider _sampleImageProvider;
    private readonly ILogger<AcquisitionService> _logger;

    public AcquisitionService(
        ISampleImageProvider sampleImageProvider,
        ILogger<AcquisitionService> logger)
    {
        _sampleImageProvider = sampleImageProvider;
        _logger = logger;
    }

    public async Task<IReadOnlyList<WebhookImageSummary>> AcquireImagesForSessionAsync(
        CaptureSession session,
        Device device,
        CancellationToken cancellationToken = default)
    {
        var summaries = new List<WebhookImageSummary>();
        var now = DateTimeOffset.UtcNow;

        for (int i = 1; i <= session.ImageCount; i++)
        {
            var imageBytes = await _sampleImageProvider.GetSampleImageWithWatermarkAsync(
                session.Modality,
                session.BodyRegion,
                session.SimulationId,
                i,
                session.ServiceCode,
                cancellationToken);

            var imageId = $"IMG-{session.SimulationId}-{i}";
            var fileName = $"{session.Modality.ToString().ToLowerInvariant()}_{session.SimulationId}_{i}.png";

            // DICOM-aligned simulated tag metadata
            var metadata = new Dictionary<string, object?>
            {
                ["Modality"] = session.Modality switch
                {
                    Domain.Enums.ImagingModality.PANORAMIC => "PX",
                    Domain.Enums.ImagingModality.CEPHALOMETRIC => "DX",
                    Domain.Enums.ImagingModality.CBCT => "CT",
                    _ => "IO"
                },
                ["BodyPartExamined"] = session.BodyRegion ?? "JAW",
                ["KVP"] = session.Exposure.KV ?? 70.0,
                ["XRayTubeCurrent"] = session.Exposure.MA ?? 10.0,
                ["ExposureTime"] = session.Exposure.Seconds ?? 12.0,
                ["AcquisitionDateTime"] = now.ToString("O"),
                ["Manufacturer"] = "OZE Simulated Devices Inc.",
                ["DeviceSerialNumber"] = device.SerialNumber,
                ["StationName"] = device.Name,
                ["SeriesNumber"] = 1,
                ["InstanceNumber"] = i,
                ["IsSimulated"] = true,
                ["SimulationNotice"] = "DEMO ACQUISITION ONLY - NOT FOR DIAGNOSTIC USE",
                ["OrderReference"] = session.OrderReference,
                ["SimulationId"] = session.SimulationId,
                ["PatientID"] = session.Patient?.PatientId,
                ["PatientName"] = session.Patient?.PatientName,
                ["PatientBirthDate"] = session.Patient?.BirthDate?.Replace("-", ""),
                ["PatientSex"] = session.Patient?.Sex,
                ["AccessionNumber"] = session.OrderReference
            };

            var captureImage = new CaptureImage
            {
                ImageId = imageId,
                FileName = fileName,
                ContentType = "image/png",
                SizeBytes = imageBytes.LongLength,
                Modality = session.Modality,
                BodyRegion = session.BodyRegion,
                SequenceNumber = i,
                IsSimulated = true,
                MetadataJson = JsonSerializer.Serialize(metadata, new JsonSerializerOptions { WriteIndented = true }),
                ImageBytes = imageBytes
            };

            session.AddImage(captureImage);

            summaries.Add(new WebhookImageSummary(
                ImageId: imageId,
                FileName: fileName,
                ContentType: "image/png",
                SizeBytes: imageBytes.LongLength,
                SequenceNumber: i
            ));
        }

        _logger.LogInformation("Acquisition completed for session {SimulationId}. {Count} simulated image(s) created.", session.SimulationId, summaries.Count);
        return summaries.AsReadOnly();
    }
}
