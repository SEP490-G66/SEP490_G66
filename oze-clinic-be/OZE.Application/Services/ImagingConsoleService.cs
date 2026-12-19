using System.Globalization;
using System.Text.RegularExpressions;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using FellowOakDicom.IO.Buffer;
using OZE.Application.Interfaces;
using OZE.Application.Middlewares;
using OZE.Common.Constants;
using OZE.Common.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace OZE.Application.Services
{
    public class ImagingConsoleService : IImagingConsoleService
    {
        public List<ImagingConsoleDevice> GetDevices() =>
            ImagingConsoleConstants.Devices
                .Select(d => new ImagingConsoleDevice { Id = d.Id, Name = d.Name, SupportedModalities = d.Modalities.ToList() })
                .ToList();

        public async Task<byte[]> ShootAsync(ImagingConsoleShot shot, CancellationToken cancellationToken = default)
        {
            Validate(shot);
            return await SampleAsync(shot.ServiceCode!, cancellationToken);
        }

        public async Task<(byte[] Data, string FileName)> ExportDicomAsync(ImagingConsoleShot shot, CancellationToken cancellationToken = default)
        {
            var birthDate = Validate(shot);
            var png = await SampleAsync(shot.ServiceCode!, cancellationToken);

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
                { DicomTag.StudyDate, now.ToString("yyyyMMdd", CultureInfo.InvariantCulture) },
                { DicomTag.StudyTime, now.ToString("HHmmss", CultureInfo.InvariantCulture) },
                { DicomTag.Modality, ModalityCode(shot.Modality) },
                { DicomTag.Manufacturer, ImagingConsoleConstants.Manufacturer },
                { DicomTag.StationName, shot.DeviceId ?? string.Empty },
                { DicomTag.PatientID, shot.PatientId!.Trim() },
                { DicomTag.PatientName, shot.PatientName!.Trim() },
                { DicomTag.AccessionNumber, shot.AccessionNumber!.Trim() },
                // The imaging service the picture was taken for, and the area or teeth
                { DicomTag.StudyDescription, shot.ServiceCode! },
                { DicomTag.InstanceNumber, Math.Max(1, shot.SequenceNumber) },
                { DicomTag.SamplesPerPixel, (ushort)1 },
                { DicomTag.PhotometricInterpretation, PhotometricInterpretation.Monochrome2.Value },
                { DicomTag.Rows, (ushort)picture.Height },
                { DicomTag.Columns, (ushort)picture.Width },
                { DicomTag.BitsAllocated, (ushort)8 },
                { DicomTag.BitsStored, (ushort)8 },
                { DicomTag.HighBit, (ushort)7 },
                { DicomTag.PixelRepresentation, (ushort)0 }
            };
            if (birthDate.HasValue)
            {
                dataset.Add(DicomTag.PatientBirthDate, birthDate.Value.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            }

            if (!string.IsNullOrWhiteSpace(shot.Sex))
            {
                dataset.Add(DicomTag.PatientSex, shot.Sex.Trim());
            }

            if (!string.IsNullOrWhiteSpace(shot.Area))
            {
                dataset.Add(DicomTag.SeriesDescription, shot.Area.Trim());
            }

            DicomPixelData.Create(dataset, true).AddFrame(new MemoryByteBuffer(pixels));
            using var output = new MemoryStream();
            new DicomFile(dataset).Save(output);

            var name = $"{shot.AccessionNumber!.Trim()}_{shot.PatientId!.Trim()}_{Math.Max(1, shot.SequenceNumber)}.dcm";
            return (output.ToArray(), string.Concat(name.Split(Path.GetInvalidFileNameChars())));
        }

        // The typed tags a machine needs, and the device can take the service. Returns the birth date, if typed.
        private static DateOnly? Validate(ImagingConsoleShot shot)
        {
            ConditionGuard.Ensure(
                shot != null && !string.IsNullOrWhiteSpace(shot.PatientId) && !string.IsNullOrWhiteSpace(shot.PatientName)
                && !string.IsNullOrWhiteSpace(shot.AccessionNumber),
                ErrorConstants.ImagingCaptureMessage.ConsoleFieldsRequired);

            var patientId = shot!.PatientId!.Trim();
            ConditionGuard.Ensure(
                patientId.Length <= ImagingConsoleConstants.PatientIdMaxLength
                && Regex.IsMatch(patientId, ImagingConsoleConstants.PatientIdPattern, RegexOptions.IgnoreCase),
                ErrorConstants.ImagingCaptureMessage.ConsolePatientIdInvalid);
            var patientName = shot.PatientName!.Trim();
            ConditionGuard.Ensure(
                patientName.Length <= ImagingConsoleConstants.PatientNameMaxLength
                && Regex.IsMatch(patientName, ImagingConsoleConstants.PatientNamePattern),
                string.Format(ErrorConstants.ImagingCaptureMessage.ConsolePatientNameInvalid, ImagingConsoleConstants.PatientNameMaxLength));
            var accession = shot.AccessionNumber!.Trim();
            ConditionGuard.Ensure(
                accession.Length <= ImagingConsoleConstants.AccessionMaxLength
                && Regex.IsMatch(accession, ImagingConsoleConstants.AccessionPattern, RegexOptions.IgnoreCase),
                ErrorConstants.ImagingCaptureMessage.ConsoleAccessionInvalid);
            ConditionGuard.Ensure(
                (shot.Area?.Trim().Length ?? 0) <= ImagingConsoleConstants.AreaMaxLength,
                string.Format(ErrorConstants.ImagingCaptureMessage.ConsoleAreaTooLong, ImagingConsoleConstants.AreaMaxLength));

            DateOnly? birthDate = null;
            if (!string.IsNullOrWhiteSpace(shot!.BirthDate))
            {
                ConditionGuard.Ensure(
                    DateOnly.TryParseExact(shot.BirthDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date),
                    ErrorConstants.ImagingCaptureMessage.ConsoleBirthDateInvalid);
                birthDate = date;
            }

            ConditionGuard.Ensure(
                !string.IsNullOrWhiteSpace(shot.ServiceCode) && File.Exists(SamplePath(shot.ServiceCode)),
                string.Format(ErrorConstants.ImagingCaptureMessage.ConsoleServiceUnknown, shot.ServiceCode));

            var device = ImagingConsoleConstants.Devices.FirstOrDefault(d => d.Id == shot.DeviceId);
            ConditionGuard.Ensure(
                device.Id != null && device.Modalities.Contains(shot.Modality ?? string.Empty, StringComparer.OrdinalIgnoreCase),
                string.Format(ErrorConstants.ImagingCaptureMessage.ConsoleDeviceCannotTake, shot.DeviceId, shot.Modality));
            return birthDate;
        }

        // Service codes are letters and '_' only: the file name cannot leave the samples folder
        private static string SamplePath(string serviceCode)
        {
            var name = new string(serviceCode.Where(c => char.IsLetterOrDigit(c) || c == '_').ToArray()).ToLowerInvariant();
            return Path.Combine(AppContext.BaseDirectory, ImagingConsoleConstants.SamplesFolder, name + ".png");
        }

        private static Task<byte[]> SampleAsync(string serviceCode, CancellationToken cancellationToken) =>
            File.ReadAllBytesAsync(SamplePath(serviceCode), cancellationToken);

        // DICOM modality codes: panoramic PX, intraoral IO, cone beam CT, the others DX
        private static string ModalityCode(string? modality) => modality?.ToUpperInvariant() switch
        {
            "PANORAMIC" => "PX",
            "PERIAPICAL" or "BITEWING" => "IO",
            "CBCT" => "CT",
            _ => "DX"
        };
    }
}
