using Church.Core.Abstractions;
using Church.Core.Entities;
using Church.Core.Imaging;
using Church.Data.Services;
using Microsoft.Extensions.Caching.Memory;

namespace Church.Web.Infrastructure;

/// <summary>Favicon, home-screen icons and web manifest, drawn from the App icon slot or the brand color.</summary>
public static class SiteIconEndpoints
{
    /// <summary>Changes when the primary color or the uploaded App icon changes; added to icon links so browsers refetch.</summary>
    public static string Version(SiteSettings site, SlotImageMap images) =>
        string.Concat((site.PrimaryColor + (images.Info(ImageSlots.AppIcon)?.FileKey ?? "")).Where(char.IsAsciiLetterOrDigit)).ToLowerInvariant();

    public static void MapSiteIcons(this IEndpointRouteBuilder app)
    {
        app.MapGet("/favicon.ico", async (HttpContext context, IconSource icons, CancellationToken ct) =>
        {
            var set = await icons.GetAsync(ct);
            return Send(context, set.Ico, "image/x-icon");
        });

        app.MapGet("/favicon.svg", async (HttpContext context, SiteSettingsService settings, CancellationToken ct) =>
        {
            var site = await settings.GetAsync(ct);
            context.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.Text(SiteIcons.DefaultSvg(site.PrimaryColor), "image/svg+xml");
        });

        app.MapGet("/icons/{size:int}.png", async (int size, HttpContext context, IconSource icons, CancellationToken ct) =>
        {
            var set = await icons.GetAsync(ct);
            return set.Pngs.TryGetValue(size, out var png) ? Send(context, png, "image/png") : Results.NotFound();
        });

        app.MapGet("/site.webmanifest", async (HttpContext context, IconSource icons, CancellationToken ct) =>
        {
            var set = await icons.GetAsync(ct);
            context.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.Text(set.Manifest, "application/manifest+json");
        });
    }

    private static IResult Send(HttpContext context, byte[] bytes, string contentType)
    {
        context.Response.Headers.CacheControl = "public, max-age=86400";
        return Results.Bytes(bytes, contentType);
    }
}

public sealed record IconSet(byte[] Ico, IReadOnlyDictionary<int, byte[]> Pngs, string Manifest);

/// <summary>Renders the icon set once per version and keeps it in memory.</summary>
public sealed class IconSource(SiteSettingsService settings, SiteImageService images, IImageStore store, IMemoryCache cache)
{
    public async Task<IconSet> GetAsync(CancellationToken cancellationToken)
    {
        var site = await settings.GetAsync(cancellationToken);
        var map = await images.GetMapAsync(cancellationToken);
        var version = SiteIconEndpoints.Version(site, map);
        return (await cache.GetOrCreateAsync($"site-icons:{version}", async entry =>
        {
            entry.SlidingExpiration = TimeSpan.FromDays(1);
            byte[]? appIcon = null;
            if (map.Info(ImageSlots.AppIcon) is { } info)
            {
                await using var stream = store.OpenRead(info.FileKey);
                if (stream is not null)
                {
                    using var ms = new MemoryStream();
                    await stream.CopyToAsync(ms, cancellationToken);
                    appIcon = ms.ToArray();
                }
            }

            var pngs = SiteIcons.PngSizes.ToDictionary(
                size => size,
                size => SiteIcons.Png(size, site.PrimaryColor, appIcon, opaque: size == SiteIcons.AppleTouchSize));
            var ico = SiteIcons.Ico([(16, SiteIcons.Png(16, site.PrimaryColor, appIcon, opaque: false)), (32, pngs[32]), (48, SiteIcons.Png(48, site.PrimaryColor, appIcon, opaque: false))]);
            return new IconSet(ico, pngs, SiteIcons.Manifest(site.ChurchName, site.PrimaryColor, version));
        }))!;
    }
}
