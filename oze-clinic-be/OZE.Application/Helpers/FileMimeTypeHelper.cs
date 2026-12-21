using OZE.Common.Constants;

namespace OZE.Application.Helpers
{
    public static class FileMimeTypeHelper
    {
        public const string Default = "application/octet-stream";

        // The MIME type of a lower-case extension such as ".pdf"; fallback when it is not a known one
        public static string Of(string extension, string fallback = Default) => extension switch
        {
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".dcm" => ImagingRequestConstants.DicomMimeType,
            _ => fallback
        };

        // Whether the first bytes are those of the file type the extension names, so a renamed file
        // (for example an .html saved as .pdf) is refused. An extension with no known signature passes.
        public static bool MatchesContent(string extension, byte[]? data)
        {
            if (data == null) return false;
            return extension switch
            {
                ".pdf" => StartsWith(data, 0, 0x25, 0x50, 0x44, 0x46),
                ".png" => StartsWith(data, 0, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A),
                ".jpg" or ".jpeg" => StartsWith(data, 0, 0xFF, 0xD8, 0xFF),
                ".dcm" => StartsWith(data, 128, 0x44, 0x49, 0x43, 0x4D),
                _ => true
            };
        }

        private static bool StartsWith(byte[] data, int offset, params byte[] signature)
        {
            if (data.Length < offset + signature.Length) return false;
            for (var i = 0; i < signature.Length; i++)
            {
                if (data[offset + i] != signature[i]) return false;
            }
            return true;
        }
    }
}
