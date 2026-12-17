using System.Text.Json;
using Church.Core.Imaging;
using SkiaSharp;

namespace Church.Tests;

public class SiteIconTests
{
    private static SKBitmap Decode(byte[] png) => SKBitmap.Decode(png);

    [Theory]
    [InlineData("#0d6efd", "#ffffff")]
    [InlineData("#5b2a86", "#ffffff")]
    [InlineData("#f5d76e", "#000000")]
    [InlineData("not a color", "#ffffff")]
    public void Cross_color_contrasts_with_the_brand_color(string primary, string expected) =>
        Assert.Equal(expected, SiteIcons.OnColor(primary));

    [Fact]
    public void Default_icon_is_a_cross_on_the_brand_color()
    {
        using var bmp = Decode(SiteIcons.Png(64, "#5b2a86", null, opaque: false));
        Assert.Equal(64, bmp.Width);
        Assert.Equal(new SKColor(0x5b, 0x2a, 0x86), bmp.GetPixel(8, 32));     // background
        Assert.Equal(SKColors.White, bmp.GetPixel(32, 40));                     // upright of the cross
        Assert.Equal(SKColors.White, bmp.GetPixel(20, 26));                     // arm of the cross
        Assert.Equal(0, bmp.GetPixel(0, 0).Alpha);                              // rounded corner is see-through
    }

    [Fact]
    public void Home_screen_icon_has_no_transparent_corners()
    {
        using var bmp = Decode(SiteIcons.Png(SiteIcons.AppleTouchSize, "#5b2a86", null, opaque: true));
        Assert.Equal(255, bmp.GetPixel(0, 0).Alpha);
    }

    [Fact]
    public void Uploaded_app_icon_is_used_instead_of_the_cross()
    {
        using var red = new SKBitmap(512, 512);
        red.Erase(SKColors.Red);
        using var image = SKImage.FromBitmap(red);
        using var webp = image.Encode(SKEncodedImageFormat.Webp, 90);

        using var bmp = Decode(SiteIcons.Png(32, "#5b2a86", webp.ToArray(), opaque: false));
        var pixel = bmp.GetPixel(16, 16); // WebP is lossy: "clearly red", not exactly #ff0000
        Assert.True(pixel.Red > 240 && pixel.Green < 16 && pixel.Blue < 16, pixel.ToString());
    }

    [Fact]
    public void Ico_file_lists_each_png_with_correct_offsets()
    {
        var p16 = SiteIcons.Png(16, "#0d6efd", null, false);
        var p32 = SiteIcons.Png(32, "#0d6efd", null, false);
        var ico = SiteIcons.Ico([(16, p16), (32, p32)]);

        Assert.Equal([0, 0, 1, 0, 2, 0], ico[..6]);
        Assert.Equal(16, ico[6]);
        Assert.Equal(32, ico[6 + 16]);
        var firstOffset = BitConverter.ToInt32(ico, 6 + 12);
        var secondOffset = BitConverter.ToInt32(ico, 6 + 16 + 12);
        Assert.Equal(6 + 32, firstOffset);
        Assert.Equal(firstOffset + p16.Length, secondOffset);
        Assert.Equal(p32, ico[secondOffset..]);
    }

    [Fact]
    public void Manifest_names_the_church_and_lists_android_icons()
    {
        using var doc = JsonDocument.Parse(SiteIcons.Manifest("Grace Community Church", "#5B2A86", "v1"));
        var root = doc.RootElement;
        Assert.Equal("Grace Community Church", root.GetProperty("name").GetString());
        Assert.Equal("Grace", root.GetProperty("short_name").GetString());
        Assert.Equal("#5b2a86", root.GetProperty("theme_color").GetString());
        Assert.Equal(["/icons/192.png?v=v1", "/icons/512.png?v=v1"], root.GetProperty("icons").EnumerateArray().Select(i => i.GetProperty("src").GetString()));
    }

    [Fact]
    public void Svg_uses_the_brand_color()
    {
        var svg = SiteIcons.DefaultSvg("#5B2A86");
        Assert.Contains("fill=\"#5b2a86\"", svg);
        Assert.Contains("fill=\"#ffffff\"", svg);
    }
}
