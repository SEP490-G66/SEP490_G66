using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using OZE.XRaySimulator.Domain.Enums;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace OZE.XRaySimulator.Application;

/// <summary>
/// Thông tin kỹ thuật viên nhập trên bảng điều khiển để xuất một tệp ảnh chuẩn DICOM.
/// </summary>
public sealed record DicomExportCommand(
    string PatientId,
    string PatientName,
    DateOnly? BirthDate,
    string? Sex,
    string AccessionNumber,
    string ServiceCode,
    string? Area,
    string DeviceId,
    ImagingModality Modality,
    int SequenceNumber);

/// <summary>
/// Trình chuyển đổi và đóng gói ảnh PNG kèm metadata bệnh nhân sang định dạng chuẩn y tế DICOM.
/// </summary>
public interface IDicomExporter
{
    /// <summary>
    /// Xuất tệp DICOM 8-bit grayscale không nén chứa dữ liệu ảnh PNG và các thẻ thông tin DICOM.
    /// </summary>
    byte[] Export(DicomExportCommand command, byte[] png);
}

/// <summary>
/// Cài đặt xuất tệp DICOM sử dụng thư viện FellowOakDicom (hỗ trợ bảng mã UTF-8 cho tiếng Việt).
/// </summary>
public sealed class DicomExporter : IDicomExporter
{
    public byte[] Export(DicomExportCommand command, byte[] png)
    {
        using var picture = Image.Load<L8>(png);
        var pixels = new byte[picture.Width * picture.Height];
        picture.CopyPixelDataTo(pixels);

        var now = DateTime.Now;
        var dataset = new DicomDataset(DicomTransferSyntax.ExplicitVRLittleEndian)
        {
            // UTF-8, so Vietnamese names keep their accents
            { DicomTag.SpecificCharacterSet, "ISO_IR 192" },
            { DicomTag.SOPClassUID, DicomUID.DigitalXRayImageStorageForPresentation },
            { DicomTag.SOPInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID() },
            { DicomTag.StudyInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID() },
            { DicomTag.SeriesInstanceUID, DicomUIDGenerator.GenerateDerivedFromUUID() },
            { DicomTag.StudyDate, now.ToString("yyyyMMdd") },
            { DicomTag.StudyTime, now.ToString("HHmmss") },
            { DicomTag.Modality, ModalityCode(command.Modality) },
            { DicomTag.Manufacturer, "OZE X-Ray Simulator" },
            { DicomTag.StationName, command.DeviceId },
            { DicomTag.PatientID, command.PatientId },
            { DicomTag.PatientName, command.PatientName },
            { DicomTag.AccessionNumber, command.AccessionNumber },
            // The imaging service the picture was taken for, and the area or teeth
            { DicomTag.StudyDescription, command.ServiceCode },
            { DicomTag.InstanceNumber, command.SequenceNumber },
            { DicomTag.SamplesPerPixel, (ushort)1 },
            { DicomTag.PhotometricInterpretation, PhotometricInterpretation.Monochrome2.Value },
            { DicomTag.Rows, (ushort)picture.Height },
            { DicomTag.Columns, (ushort)picture.Width },
            { DicomTag.BitsAllocated, (ushort)8 },
            { DicomTag.BitsStored, (ushort)8 },
            { DicomTag.HighBit, (ushort)7 },
            { DicomTag.PixelRepresentation, (ushort)0 }
        };
        if (command.BirthDate.HasValue)
        {
            dataset.Add(DicomTag.PatientBirthDate, command.BirthDate.Value.ToString("yyyyMMdd"));
        }

        if (!string.IsNullOrWhiteSpace(command.Sex))
        {
            dataset.Add(DicomTag.PatientSex, command.Sex);
        }

        if (!string.IsNullOrWhiteSpace(command.Area))
        {
            dataset.Add(DicomTag.SeriesDescription, command.Area);
        }

        var pixelData = DicomPixelData.Create(dataset, true);
        pixelData.AddFrame(new MemoryByteBuffer(pixels));

        using var output = new MemoryStream();
        new DicomFile(dataset).Save(output);
        return output.ToArray();
    }

    // DICOM modality codes: panoramic PX, intraoral IO, cephalometric DX, cone beam CT
    private static string ModalityCode(ImagingModality modality) => modality switch
    {
        ImagingModality.PANORAMIC => "PX",
        ImagingModality.PERIAPICAL or ImagingModality.BITEWING => "IO",
        ImagingModality.CBCT => "CT",
        _ => "DX"
    };
}
