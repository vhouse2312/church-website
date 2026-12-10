namespace Church.Core.Imaging;

public enum UploadImageFormat
{
    Jpeg,
    Png,
    WebP,
}

/// <summary>Identifies uploads by their magic bytes, never by file name or Content-Type.</summary>
public static class ImageFormatDetector
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public static UploadImageFormat? Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return UploadImageFormat.Jpeg;
        }

        if (header.Length >= PngSignature.Length && header[..PngSignature.Length].SequenceEqual(PngSignature))
        {
            return UploadImageFormat.Png;
        }

        if (header.Length >= 12
            && header[..4].SequenceEqual("RIFF"u8)
            && header.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return UploadImageFormat.WebP;
        }

        return null;
    }
}
