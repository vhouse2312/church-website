using SkiaSharp;

namespace Church.Core.Imaging;

public sealed record ProcessedPhoto(byte[] Full, byte[] Thumbnail);

public sealed record PhotoProcessingResult(ProcessedPhoto? Photo, string? Error)
{
    public static PhotoProcessingResult Fail(string error) => new(null, error);
}

/// <summary>
/// Validates an uploaded photo (JPEG/PNG/WebP by magic bytes, size limit, a tiny-image floor; smaller photos are enlarged),
/// applies EXIF orientation, crops a centered square and re-encodes as WebP. Re-encoding drops all
/// metadata, so EXIF/GPS never survives.
/// </summary>
public static class ProfilePhotoProcessor
{
    public const long MaxBytes = 5 * 1024 * 1024;
    public const int ThumbnailSize = 160;

    /// <summary>Shortest side below this is refused: enlarging it any further would only show a blur.</summary>
    public const int MinSide = 100;
    private const int WebPQuality = 85;

    public static async Task<PhotoProcessingResult> ProcessAsync(Stream upload, CancellationToken cancellationToken)
    {
        var bytes = await ReadLimitedAsync(upload, MaxBytes, cancellationToken);
        if (bytes is null)
        {
            return PhotoProcessingResult.Fail("The photo must be 5 MB or smaller.");
        }

        return Process(bytes);
    }

    public static PhotoProcessingResult Process(byte[] bytes)
    {
        if (bytes.Length == 0)
        {
            return PhotoProcessingResult.Fail("Choose a photo to upload.");
        }

        if (bytes.Length > MaxBytes)
        {
            return PhotoProcessingResult.Fail("The photo must be 5 MB or smaller.");
        }

        if (ImageFormatDetector.Detect(bytes) is null)
        {
            return PhotoProcessingResult.Fail("Only JPEG, PNG or WebP photos are accepted.");
        }

        using var codec = SKCodec.Create(new SKMemoryStream(bytes));
        if (codec is null)
        {
            return PhotoProcessingResult.Fail("That file couldn't be read as a photo.");
        }

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
        {
            return PhotoProcessingResult.Fail("That file couldn't be read as a photo.");
        }

        using var oriented = ApplyOrigin(decoded, codec.EncodedOrigin);
        var slot = ImageSlots.ProfilePhoto;
        var side = Math.Min(oriented.Width, oriented.Height);
        // Smaller photos are enlarged to fit; only tiny images (icons, thumbnails) are refused.
        if (side < MinSide)
        {
            return PhotoProcessingResult.Fail(
                $"The photo is too small to use. Please choose one at least {MinSide} pixels on each side.");
        }

        using var image = SKImage.FromBitmap(oriented);
        var crop = SKRect.Create((oriented.Width - side) / 2f, (oriented.Height - side) / 2f, side, side);
        var full = RenderSquare(image, crop, slot.Width);
        var thumb = RenderSquare(image, crop, ThumbnailSize);
        return new PhotoProcessingResult(new ProcessedPhoto(full, thumb), null);
    }

    private static byte[] RenderSquare(SKImage source, SKRect crop, int size)
    {
        var info = new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        var sampling = new SKSamplingOptions(SKCubicResampler.Mitchell);
        canvas.DrawImage(source, crop, SKRect.Create(size, size), sampling);
        canvas.Flush();
        using var snapshot = surface.Snapshot();
        using var data = snapshot.Encode(SKEncodedImageFormat.Webp, WebPQuality);
        return data.ToArray();
    }

    internal static SKBitmap ApplyOrigin(SKBitmap source, SKEncodedOrigin origin)
    {
        float w = source.Width;
        float h = source.Height;
        var swap = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

        // x' = ScaleX*x + SkewX*y + TransX ; y' = SkewY*x + ScaleY*y + TransY
        SKMatrix? matrix = origin switch
        {
            SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
            SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
            SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
            SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
            SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
            _ => null,
        };

        if (matrix is null)
        {
            return source.Copy();
        }

        var result = new SKBitmap(swap ? source.Height : source.Width, swap ? source.Width : source.Height);
        using var canvas = new SKCanvas(result);
        canvas.SetMatrix(matrix.Value);
        using var image = SKImage.FromBitmap(source);
        canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default);
        return result;
    }

    internal static async Task<byte[]?> ReadLimitedAsync(Stream stream, long limit, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken)) > 0)
        {
            if (buffer.Length + read > limit)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }
}
