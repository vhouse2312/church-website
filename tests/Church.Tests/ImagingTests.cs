using System.Xml.Linq;
using Church.Core.Imaging;
using SkiaSharp;

namespace Church.Tests;

public class ImagingTests
{
    [Fact]
    public void Slot_keys_are_unique() =>
        Assert.Equal(ImageSlots.All.Count, ImageSlots.All.Select(s => s.Key).Distinct().Count());

    [Fact]
    public void Placeholder_is_valid_svg_with_name_and_size()
    {
        var svg = PlaceholderSvg.Render(ImageSlots.HomeHeroDesktop);
        var doc = XDocument.Parse(svg);

        Assert.Equal("1920", doc.Root!.Attribute("width")!.Value);
        Assert.Contains("Home hero (desktop) — 1920 × 800", svg);
    }

    [Fact]
    public void Placeholder_escapes_markup()
    {
        var svg = PlaceholderSvg.Render(new ImageSlot("x", "<b>&", 10, 10, ""));

        Assert.DoesNotContain("<b>", svg);
        XDocument.Parse(svg);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, UploadImageFormat.Jpeg)]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, UploadImageFormat.Png)]
    [InlineData(new byte[] { 0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x57, 0x45, 0x42, 0x50 }, UploadImageFormat.WebP)]
    public void Detects_formats_by_magic_bytes(byte[] header, UploadImageFormat expected) =>
        Assert.Equal(expected, ImageFormatDetector.Detect(header));

    [Theory]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 })] // GIF
    [InlineData(new byte[] { 0x3C, 0x73, 0x76, 0x67 })] // <svg
    [InlineData(new byte[] { })]
    public void Rejects_other_formats(byte[] header) =>
        Assert.Null(ImageFormatDetector.Detect(header));

    [Fact]
    public void Processes_png_into_square_webp()
    {
        var result = ProfilePhotoProcessor.Process(MakePng(900, 700));

        Assert.Null(result.Error);
        Assert.Equal(UploadImageFormat.WebP, ImageFormatDetector.Detect(result.Photo!.Full));
        using var full = SKBitmap.Decode(result.Photo.Full);
        using var thumb = SKBitmap.Decode(result.Photo.Thumbnail);
        Assert.Equal((600, 600), (full.Width, full.Height));
        Assert.Equal((ProfilePhotoProcessor.ThumbnailSize, ProfilePhotoProcessor.ThumbnailSize), (thumb.Width, thumb.Height));
    }

    [Fact]
    public void Small_photo_is_enlarged_to_full_size()
    {
        var result = ProfilePhotoProcessor.Process(MakePng(320, 240));

        Assert.Null(result.Error);
        using var full = SKBitmap.Decode(result.Photo!.Full);
        Assert.Equal((600, 600), (full.Width, full.Height));
    }

    [Fact]
    public void Rejects_tiny_images()
    {
        var result = ProfilePhotoProcessor.Process(MakePng(400, 60));

        Assert.NotNull(result.Error);
        Assert.Contains("too small", result.Error);
    }

    [Fact]
    public void Rejects_non_image_bytes() =>
        Assert.NotNull(ProfilePhotoProcessor.Process("not an image at all"u8.ToArray()).Error);

    private static byte[] MakePng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.SteelBlue);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
