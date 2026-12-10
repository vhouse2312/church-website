using SkiaSharp;

namespace Church.Core.Imaging;

public sealed record SlotImageResult(byte[]? Webp, string? Error)
{
    public static SlotImageResult Fail(string error) => new(null, error);
}

/// <summary>
/// Validates an upload for an image slot (JPEG/PNG/WebP by magic bytes, size limit, minimum
/// dimensions), applies EXIF orientation, fits it to the slot (crop to fill, or fit inside for logos
/// and icons) and re-encodes as WebP. Re-encoding drops all metadata, including GPS.
/// </summary>
public static class SlotImageProcessor
{
    public const long MaxBytes = 10 * 1024 * 1024;
    private const int WebPQuality = 82;

    /// <summary>Logos and icons may be enlarged at most this much.</summary>
    private const double MaxUpscale = 2.0;

    public static async Task<SlotImageResult> ProcessAsync(Stream upload, ImageSlot slot, CancellationToken cancellationToken)
    {
        var bytes = await ProfilePhotoProcessor.ReadLimitedAsync(upload, MaxBytes, cancellationToken);
        return bytes is null ? SlotImageResult.Fail("The image must be 10 MB or smaller.") : Process(bytes, slot);
    }

    public static SlotImageResult Process(byte[] bytes, ImageSlot slot)
    {
        if (bytes.Length == 0)
        {
            return SlotImageResult.Fail("Choose an image to upload.");
        }

        if (bytes.Length > MaxBytes)
        {
            return SlotImageResult.Fail("The image must be 10 MB or smaller.");
        }

        if (ImageFormatDetector.Detect(bytes) is null)
        {
            return SlotImageResult.Fail("Only JPEG, PNG or WebP images are accepted.");
        }

        using var codec = SKCodec.Create(new SKMemoryStream(bytes));
        using var decoded = codec is null ? null : SKBitmap.Decode(codec);
        if (codec is null || decoded is null)
        {
            return SlotImageResult.Fail("That file couldn't be read as an image.");
        }

        using var oriented = ProfilePhotoProcessor.ApplyOrigin(decoded, codec.EncodedOrigin);
        using var image = SKImage.FromBitmap(oriented);
        var (w, h) = (oriented.Width, oriented.Height);

        SKRect source;
        SKRect target;
        if (slot.Fit == ImageFit.Contain)
        {
            var scale = Math.Min(slot.Width / (double)w, slot.Height / (double)h);
            if (scale > MaxUpscale)
            {
                return SlotImageResult.Fail(
                    $"The image is too small. It needs to be at least {(int)Math.Ceiling(slot.Width / MaxUpscale)} pixels wide " +
                    $"or {(int)Math.Ceiling(slot.Height / MaxUpscale)} pixels tall.");
            }

            var (dw, dh) = ((float)(w * scale), (float)(h * scale));
            source = SKRect.Create(w, h);
            target = SKRect.Create((slot.Width - dw) / 2, (slot.Height - dh) / 2, dw, dh);
        }
        else
        {
            // Largest centered region with the slot's shape.
            var slotRatio = slot.Width / (double)slot.Height;
            var (cw, ch) = w / (double)h > slotRatio ? (h * slotRatio, (double)h) : (w, w / slotRatio);
            if (cw < slot.Width - 0.5 || ch < slot.Height - 0.5)
            {
                return SlotImageResult.Fail(
                    $"The image is too small. It needs to be at least {slot.Width} × {slot.Height} pixels (this one is {w} × {h}).");
            }

            source = SKRect.Create((float)((w - cw) / 2), (float)((h - ch) / 2), (float)cw, (float)ch);
            target = SKRect.Create(slot.Width, slot.Height);
        }

        var info = new SKImageInfo(slot.Width, slot.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawImage(image, source, target, new SKSamplingOptions(SKCubicResampler.Mitchell));
        surface.Canvas.Flush();
        using var snapshot = surface.Snapshot();
        using var data = snapshot.Encode(SKEncodedImageFormat.Webp, WebPQuality);
        return new SlotImageResult(data.ToArray(), null);
    }
}
