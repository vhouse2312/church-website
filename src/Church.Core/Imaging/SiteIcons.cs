using System.Globalization;
using System.Text.Json;
using SkiaSharp;

namespace Church.Core.Imaging;

/// <summary>
/// Browser and home-screen icons. Drawn from the uploaded App icon when there is one; otherwise a
/// simple cross on a rounded square in the church's primary color (nothing church-specific in code).
/// </summary>
public static class SiteIcons
{
    /// <summary>PNG sizes served at /icons/{size}.png: browser tab, Apple home screen, Android/manifest.</summary>
    public static readonly IReadOnlyList<int> PngSizes = [32, 180, 192, 512];

    public const int AppleTouchSize = 180;

    private const string FallbackColor = "#0d6efd";

    /// <summary>The cross in black or white, whichever reads better on the background.</summary>
    public static string OnColor(string background)
    {
        var c = Parse(background);
        return ((0.299 * c.Red) + (0.587 * c.Green) + (0.114 * c.Blue)) / 255 > 0.55 ? "#000000" : "#ffffff";
    }

    /// <summary>Default icon as SVG (crisp at every size in the browser tab).</summary>
    public static string DefaultSvg(string primaryColor)
    {
        var bg = Hex(Parse(primaryColor));
        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 64 64">
              <rect width="64" height="64" rx="14" fill="{bg}"/>
              <path d="M28 10h8v12h12v8H36v24h-8V30H16v-8h12z" fill="{OnColor(bg)}"/>
            </svg>
            """;
    }

    /// <summary>
    /// Square PNG. <paramref name="appIcon"/> is the uploaded App icon (any format Skia reads), or null for
    /// the default cross. <paramref name="opaque"/> fills transparent areas (Apple home-screen icons turn
    /// transparency black) and draws the default without rounded corners (the phone rounds them).
    /// </summary>
    public static byte[] Png(int size, string primaryColor, byte[]? appIcon, bool opaque)
    {
        var info = new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        canvas.Clear(opaque ? SKColors.White : SKColors.Transparent);

        using var uploaded = appIcon is null ? null : SKImage.FromEncodedData(appIcon);
        if (uploaded is not null)
        {
            canvas.DrawImage(uploaded, SKRect.Create(uploaded.Width, uploaded.Height), SKRect.Create(size, size), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        else
        {
            var bg = Parse(primaryColor);
            using var fill = new SKPaint { Color = bg, IsAntialias = true };
            var radius = opaque ? 0 : size * 14f / 64f;
            canvas.DrawRoundRect(SKRect.Create(size, size), radius, radius, fill);

            // Same cross as the SVG, on a 64-unit grid.
            var u = size / 64f;
            using var ink = new SKPaint { Color = Parse(OnColor(Hex(bg))), IsAntialias = true };
            canvas.DrawRect(SKRect.Create(28 * u, 10 * u, 8 * u, 44 * u), ink);
            canvas.DrawRect(SKRect.Create(16 * u, 22 * u, 32 * u, 8 * u), ink);
        }

        canvas.Flush();
        using var snapshot = surface.Snapshot();
        using var data = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>A .ico file holding PNG images (supported by every current browser and Windows).</summary>
    public static byte[] Ico(IReadOnlyList<(int Size, byte[] Png)> images)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)0);              // reserved
        w.Write((ushort)1);              // type: icon
        w.Write((ushort)images.Count);
        var offset = 6 + (16 * images.Count);
        foreach (var (size, png) in images)
        {
            w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)0);            // no palette
            w.Write((byte)0);            // reserved
            w.Write((ushort)1);          // color planes
            w.Write((ushort)32);         // bits per pixel
            w.Write(png.Length);
            w.Write(offset);
            offset += png.Length;
        }

        foreach (var (_, png) in images)
        {
            w.Write(png);
        }

        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Web app manifest: lets Android show the church name and icon when added to the home screen.</summary>
    public static string Manifest(string churchName, string primaryColor, string version)
    {
        var shortName = churchName.Length <= 12 ? churchName : churchName.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        var manifest = new
        {
            name = churchName,
            short_name = shortName,
            start_url = "/",
            display = "browser",
            theme_color = Hex(Parse(primaryColor)),
            background_color = "#ffffff",
            icons = new[] { 192, 512 }.Select(s => new
            {
                src = $"/icons/{s}.png?v={version}",
                sizes = $"{s}x{s}",
                type = "image/png",
                purpose = "any",
            }),
        };
        return JsonSerializer.Serialize(manifest);
    }

    private static SKColor Parse(string hex) =>
        hex.Length == 7 && hex[0] == '#' && uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var rgb)
            ? new SKColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb)
            : Parse(FallbackColor);

    private static string Hex(SKColor c) => string.Create(CultureInfo.InvariantCulture, $"#{c.Red:x2}{c.Green:x2}{c.Blue:x2}");
}
