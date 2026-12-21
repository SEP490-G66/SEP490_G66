namespace OZE.UnitTest.Helpers
{
    // File content for upload tests: starts with the real signature of the type the name's extension names,
    // so it passes the server's content check
    public static class TestFileBytes
    {
        public static byte[] For(string name, int size = 16)
        {
            var data = new byte[size];
            if (size == 0) return data;
            var extension = System.IO.Path.GetExtension(name).ToLowerInvariant();
            var (offset, signature) = extension switch
            {
                ".pdf" => (0, new byte[] { 0x25, 0x50, 0x44, 0x46 }),
                ".png" => (0, new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
                ".jpg" or ".jpeg" => (0, new byte[] { 0xFF, 0xD8, 0xFF }),
                ".dcm" => (128, new byte[] { 0x44, 0x49, 0x43, 0x4D }),
                _ => (0, Array.Empty<byte>())
            };
            if (data.Length < offset + signature.Length) Array.Resize(ref data, offset + signature.Length);
            signature.CopyTo(data, offset);
            return data;
        }
    }
}
