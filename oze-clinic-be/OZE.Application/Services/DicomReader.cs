using System.Globalization;
using FellowOakDicom;
using FellowOakDicom.Imaging;
using Microsoft.Extensions.Logging;
using OZE.Application.Interfaces;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace OZE.Application.Services
{
    // Reads DICOM files with fo-dicom. Drawing needs the ImageSharp image manager (and the native codecs for
    // compressed files), registered at start-up in Program.cs.
    public class DicomReader : IDicomReader
    {
        private readonly ILogger<DicomReader> _logger;

        public DicomReader(ILogger<DicomReader> logger)
        {
            _logger = logger;
        }

        public DicomFileInfo? Read(byte[] data)
        {
            var file = Open(data);
            if (file == null)
            {
                return null;
            }

            var dataset = file.Dataset;
            var birth = Text(dataset, DicomTag.PatientBirthDate);
            return new DicomFileInfo
            {
                AccessionNumber = Text(dataset, DicomTag.AccessionNumber),
                PatientId = Text(dataset, DicomTag.PatientID),
                // DICOM person names separate their parts with '^'
                PatientName = Text(dataset, DicomTag.PatientName)?.Replace('^', ' ').Trim(),
                BirthDate = DateOnly.TryParseExact(birth, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null,
                BirthDateText = birth,
                Sex = Text(dataset, DicomTag.PatientSex)?.ToUpperInvariant(),
                StudyDescription = Text(dataset, DicomTag.StudyDescription),
                Area = Text(dataset, DicomTag.SeriesDescription) ?? Text(dataset, DicomTag.BodyPartExamined),
                SopInstanceUid = Text(dataset, DicomTag.SOPInstanceUID),
                Modality = Text(dataset, DicomTag.Modality)
            };
        }

        public byte[]? RenderPng(byte[] data, int? maxSize = null)
        {
            var file = Open(data);
            if (file == null || !file.Dataset.Contains(DicomTag.PixelData))
            {
                return null;
            }

            try
            {
                using var rendered = new DicomImage(file.Dataset).RenderImage();
                using var picture = rendered.AsSharpImage();
                if (maxSize.HasValue && Math.Max(picture.Width, picture.Height) > maxSize.Value)
                {
                    picture.Mutate(x => x.Resize(new ResizeOptions { Mode = ResizeMode.Max, Size = new Size(maxSize.Value, maxSize.Value) }));
                }

                using var output = new MemoryStream();
                picture.SaveAsPng(output);
                return output.ToArray();
            }
            catch (Exception ex)
            {
                // A compressed file whose codec is missing, or broken pixel data
                _logger.LogWarning(ex, "A DICOM picture could not be drawn");
                return null;
            }
        }

        private static DicomFile? Open(byte[] data)
        {
            if (data == null || data.Length == 0)
            {
                return null;
            }

            try
            {
                using var stream = new MemoryStream(data, writable: false);
                // Read the whole file now: the stream is closed when this method returns
                return DicomFile.Open(stream, FileReadOption.ReadAll);
            }
            catch (Exception ex) when (ex is DicomFileException or DicomDataException or DicomException or EndOfStreamException or InvalidOperationException)
            {
                return null;
            }
        }

        private static string? Text(DicomDataset dataset, DicomTag tag)
        {
            if (!dataset.TryGetString(tag, out var value))
            {
                return null;
            }

            var trimmed = value?.Trim().TrimEnd('\0');
            return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
        }
    }
}
