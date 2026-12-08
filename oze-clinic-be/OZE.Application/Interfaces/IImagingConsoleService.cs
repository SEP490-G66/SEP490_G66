using OZE.Common.Models;

namespace OZE.Application.Interfaces
{
    // The capture software of the X-ray machines, simulated inside OZE: nothing is stored, the technician uploads the
    // exported DICOM file afterwards like one from a real machine
    public interface IImagingConsoleService
    {
        List<ImagingConsoleDevice> GetDevices();

        // The PNG of one shot
        Task<byte[]> ShootAsync(ImagingConsoleShot shot, CancellationToken cancellationToken = default);

        // The shot as a DICOM file holding the typed tags, and its file name
        Task<(byte[] Data, string FileName)> ExportDicomAsync(ImagingConsoleShot shot, CancellationToken cancellationToken = default);
    }
}
