using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Church.Core;
using Church.Core.Abstractions;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Core.Imaging;
using Church.Core.Security;
using Church.Data.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Net.Http.Headers;

namespace Church.Web.Infrastructure;

public static partial class Endpoints
{
    public static void MapChurchEndpoints(this IEndpointRouteBuilder app)
    {
        // Uploaded images. Keys are random and change on every upload, so responses can be cached for good.
        app.MapGet("/images/{key}.webp", (string key, IImageStore store, HttpContext context) =>
        {
            var stream = FileSystemImageStore.IsValidKey(key) ? store.OpenRead(key) : null;
            if (stream is null)
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
            return Results.Stream(stream, "image/webp");
        });

        // "Add to calendar" for an event (the whole series for repeating events).
        app.MapGet("/events/{id:int}.ics", async (
            int id,
            HttpContext context,
            EventQueries events,
            SiteSettingsService settings,
            IAuthorizationService authorization,
            TimeProvider clock,
            CancellationToken ct) =>
        {
            var ev = await events.GetAsync(id, ct);
            if (ev is null || (ev.Visibility == ContentVisibility.Members
                && !(await authorization.AuthorizeAsync(context.User, Permissions.ViewMembersArea)).Succeeded))
            {
                return Results.NotFound();
            }

            var site = await settings.GetAsync(ct);
            var zone = ChurchTime.Resolve(site.TimeZoneId);
            var url = $"{context.Request.Scheme}://{context.Request.Host}/Events/{id}";
            var ics = IcsCalendar.Build(
                new IcsEvent($"event-{id}@{context.Request.Host.Host}", ev.Title, ev.Description, ev.Location, url, EventQueries.Pattern(ev, zone), zone),
                clock.GetUtcNow().UtcDateTime);
            context.Response.Headers.CacheControl = "private, no-cache";
            return Results.File(Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8", $"{FileName(ev.Title)}.ics");
        });

        app.MapGet("/placeholder/{key}.svg", (string key, HttpContext context) =>
        {
            var slot = ImageSlots.Find(key);
            if (slot is null)
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.Text(PlaceholderSvg.Render(slot), "image/svg+xml");
        });

        // Search engines: what to skip, and every public page worth indexing.
        app.MapGet("/robots.txt", (HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.Text(SeoMarkup.RobotsTxt($"{BaseUrl(context)}/sitemap.xml"), "text/plain");
        });

        // Paper copy of a weekly program. Drafts only for leaders. ?download=true saves instead of opening.
        app.MapGet("/program/pdf/{id:int}", async (
            int id, bool? download, HttpContext context, ProgramService programs, IAuthorizationService authorization, CancellationToken ct) =>
        {
            var leader = context.User.Identity?.IsAuthenticated == true
                && (await authorization.AuthorizeAsync(context.User, Permissions.ManageContent)).Succeeded;
            var file = await programs.OpenPdfAsync(id, leader, ct);
            if (file is not { } found)
            {
                return Results.NotFound();
            }

            var name = $"program-{found.ServiceDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.pdf";
            context.Response.Headers.ContentDisposition = $"{(download == true ? "attachment" : "inline")}; filename=\"{name}\"";
            context.Response.Headers.CacheControl = leader ? "private, no-store" : "public, max-age=300";
            return Results.Stream(found.Content, "application/pdf");
        });

        app.MapGet("/sitemap.xml", async (HttpContext context, PageQueries pages, NewsQueries news, CancellationToken ct) =>
        {
            var baseUrl = BaseUrl(context);
            var entries = new List<SitemapEntry>
            {
                new($"{baseUrl}/"),
                new($"{baseUrl}/visit"),
                new($"{baseUrl}/events"),
                new($"{baseUrl}/news"),
                new($"{baseUrl}/watch"),
                new($"{baseUrl}/program"),
                new($"{baseUrl}/contact"),
                new($"{baseUrl}/connect"),
            };
            var pageList = await pages.SitemapAsync(ct);
            foreach (var section in new[] { PageSection.About, PageSection.Ministries })
            {
                var prefix = $"/{PageAddress.SectionPath(section)}/";
                if (pageList.Any(p => p.Url.StartsWith(prefix, StringComparison.Ordinal)))
                {
                    entries.Add(new($"{baseUrl}{prefix.TrimEnd('/')}"));
                }
            }

            entries.AddRange(pageList.Select(p => new SitemapEntry(baseUrl + p.Url, p.UpdatedUtc)));
            var posts = await news.PublishedAsync(includeMembers: false, 1, 100, ct);
            entries.AddRange(posts.Items.Select(p => new SitemapEntry($"{baseUrl}/news/{p.Id}/{FileName(p.Title)}", p.PublishUtc)));
            context.Response.Headers.CacheControl = "public, max-age=3600";
            return Results.Text(SeoMarkup.Sitemap(entries), "application/xml");
        });

        app.MapGet("/site-theme.css",async (SiteSettingsService settings, HttpContext context, CancellationToken ct) =>
        {
            var site = await settings.GetAsync(ct);
            context.Response.Headers.CacheControl = "public, max-age=300";
            return Results.Text(ThemeCss(site.PrimaryColor, site.SecondaryColor), "text/css");
        });

        app.MapGet("/photos/profile/{userId}", async (
            string userId,
            string? size,
            HttpContext context,
            ProfileService profiles,
            IPhotoStore store,
            IAuthorizationService authorization,
            CancellationToken ct) =>
        {
            var viewer = context.User;
            var isMember = (await authorization.AuthorizeAsync(viewer, Permissions.ViewMembersArea)).Succeeded;
            var managesUsers = (await authorization.AuthorizeAsync(viewer, Permissions.ManageUsers)).Succeeded;
            var key = await profiles.VisiblePhotoKeyAsync(userId, viewer.UserId() ?? "", isMember, managesUsers, ct);
            var stream = key is null ? null : store.OpenRead(key, thumbnail: size == "thumb");
            if (stream is null)
            {
                return Results.NotFound();
            }

            context.Response.Headers.CacheControl = "private, max-age=3600";
            return Results.Stream(stream, "image/webp", entityTag: new EntityTagHeaderValue($"\"{key}-{size}\""));
        }).RequireAuthorization();
    }

    /// <summary>Brand colors as CSS custom properties (served as a file, so the CSP needs no inline styles).</summary>
    public static string ThemeCss(string primary, string secondary)
    {
        primary = HexColor().IsMatch(primary) ? primary : "#0d6efd";
        secondary = HexColor().IsMatch(secondary) ? secondary : "#6c757d";
        var (pr, pg, pb) = Rgb(primary);
        var (sr, sg, sb) = Rgb(secondary);
        var primaryHover = Darken(primary, 0.15);
        var onPrimary = Luminance(pr, pg, pb) > 0.55 ? "#000" : "#fff";
        return $$"""
            :root {
              --bs-primary: {{primary}};
              --bs-primary-rgb: {{pr}}, {{pg}}, {{pb}};
              --bs-secondary: {{secondary}};
              --bs-secondary-rgb: {{sr}}, {{sg}}, {{sb}};
              --bs-link-color: {{primary}};
              --bs-link-color-rgb: {{pr}}, {{pg}}, {{pb}};
              --bs-link-hover-color: {{primaryHover}};
              --church-primary: {{primary}};
              --church-on-primary: {{onPrimary}};
              --church-secondary: {{secondary}};
              --church-dark: {{Darken(primary, 0.72)}};
            }
            .btn-primary {
              --bs-btn-color: {{onPrimary}};
              --bs-btn-bg: {{primary}};
              --bs-btn-border-color: {{primary}};
              --bs-btn-hover-color: {{onPrimary}};
              --bs-btn-hover-bg: {{primaryHover}};
              --bs-btn-hover-border-color: {{primaryHover}};
              --bs-btn-active-bg: {{primaryHover}};
              --bs-btn-active-border-color: {{primaryHover}};
              --bs-btn-disabled-bg: {{primary}};
              --bs-btn-disabled-border-color: {{primary}};
            }
            .btn-outline-primary {
              --bs-btn-color: {{primary}};
              --bs-btn-border-color: {{primary}};
              --bs-btn-hover-bg: {{primary}};
              --bs-btn-hover-border-color: {{primary}};
              --bs-btn-hover-color: {{onPrimary}};
              --bs-btn-active-bg: {{primary}};
            }
            """;
    }

    private static (int R, int G, int B) Rgb(string hex) =>
        (int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
         int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));

    private static string Darken(string hex, double amount)
    {
        var (r, g, b) = Rgb(hex);
        int D(int c) => (int)Math.Round(c * (1 - amount));
        return $"#{D(r):x2}{D(g):x2}{D(b):x2}";
    }

    private static double Luminance(int r, int g, int b) => ((0.299 * r) + (0.587 * g) + (0.114 * b)) / 255;

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    public static partial Regex HexColor();

    /// <summary>A safe download name from a title, e.g. "Bible Study" → "bible-study".</summary>
    public static string BaseUrl(HttpContext context) => $"{context.Request.Scheme}://{context.Request.Host}";

    public static string FileName(string title)
    {
        var slug = NotFileSafe().Replace(title.ToLowerInvariant(), "-").Trim('-');
        return slug.Length == 0 ? "event" : slug[..Math.Min(slug.Length, 60)];
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotFileSafe();
}
