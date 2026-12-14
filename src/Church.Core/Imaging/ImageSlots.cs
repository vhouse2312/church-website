using System.Globalization;
using System.Security;

namespace Church.Core.Imaging;

/// <summary>How an upload is fitted: Cover crops to fill; Contain fits inside with transparent padding (logos, icons).</summary>
public enum ImageFit
{
    Cover,
    Contain,
}

/// <param name="SiteWide">True for one-per-site images uploaded on the Images page; false for per-item images.</param>
public sealed record ImageSlot(string Key, string Name, int Width, int Height, string Usage, ImageFit Fit = ImageFit.Cover, bool SiteWide = true)
{
    public string SizeLabel => $"{Width} × {Height}";
}

/// <summary>Every image spot on the site. Missing images render an SVG placeholder of the right size.</summary>
public static class ImageSlots
{
    public static readonly ImageSlot HomeHeroDesktop = new("home-hero-desktop", "Home hero (desktop)", 1920, 800, "Top of the home page on tablets and computers.");
    public static readonly ImageSlot HomeHeroPhone = new("home-hero-phone", "Home hero (phone)", 800, 1000, "Top of the home page on phones.");
    public static readonly ImageSlot Logo = new("logo", "Logo", 400, 120, "Navigation bar and footer.", ImageFit.Contain);
    public static readonly ImageSlot PastorPortrait = new("pastor-portrait", "Pastor portrait", 800, 1000, "Home page pastor section.");
    public static readonly ImageSlot StaffPhoto = new("staff-photo", "Staff photo", 600, 600, "Staff and leadership listings.", SiteWide: false);
    public static readonly ImageSlot ProfilePhoto = new("profile-photo", "Profile photo", 600, 600, "Member profiles and directory.", SiteWide: false);
    public static readonly ImageSlot Card = new("card", "Event / ministry / news card", 1200, 675, "Default picture for event and news cards without their own image.");
    public static readonly ImageSlot SermonSeries = new("sermon-series", "Sermon series art", 1280, 720, "Sermon series pages.", SiteWide: false);
    public static readonly ImageSlot SocialShare = new("social-share", "Social share", 1200, 630, "Preview image when a link is shared.");
    public static readonly ImageSlot AppIcon = new("app-icon", "App icon", 512, 512, "Home-screen icon and favicon source.", ImageFit.Contain);
    public static readonly ImageSlot Video = new("video", "Video (YouTube)", 1280, 720, "Watch page and home page, until the YouTube feed is connected.", SiteWide: false);
    public static readonly ImageSlot GalleryPhoto = new("gallery-photo", "Gallery photo", 1200, 900, "Photo gallery cards under the pastor section.", SiteWide: false);

    public static readonly IReadOnlyList<ImageSlot> All =
    [
        HomeHeroDesktop, HomeHeroPhone, Logo, PastorPortrait, StaffPhoto,
        ProfilePhoto, Card, SermonSeries, SocialShare, AppIcon, Video, GalleryPhoto,
    ];

    public static ImageSlot? Find(string key) =>
        All.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
}

public static class PlaceholderSvg
{
    /// <summary>Renders "&lt;Slot name&gt; — W × H" centered on a neutral background.</summary>
    public static string Render(ImageSlot slot)
    {
        var w = slot.Width.ToString(CultureInfo.InvariantCulture);
        var h = slot.Height.ToString(CultureInfo.InvariantCulture);
        var text = $"{slot.Name} — {slot.SizeLabel}";

        // Fit the label to ~85% of the width (average glyph ≈ 0.55em), capped by the height.
        var fitWidth = slot.Width * 0.85 / (text.Length * 0.55);
        var fontSize = Math.Max(8, (int)Math.Min(Math.Min(slot.Width, slot.Height) / 12.0, fitWidth)).ToString(CultureInfo.InvariantCulture);
        var label = SecurityElement.Escape(text);
        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" width="{w}" height="{h}" viewBox="0 0 {w} {h}" role="img" aria-label="{label}">
            <rect width="100%" height="100%" fill="#e9ecef"/>
            <rect x="1" y="1" width="{slot.Width - 2}" height="{slot.Height - 2}" fill="none" stroke="#adb5bd" stroke-width="2" stroke-dasharray="12 8"/>
            <text x="50%" y="50%" fill="#495057" font-family="system-ui, sans-serif" font-size="{fontSize}" text-anchor="middle" dominant-baseline="middle">{label}</text>
            </svg>
            """;
    }
}
