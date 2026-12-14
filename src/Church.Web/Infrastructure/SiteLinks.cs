using Church.Core.Entities;

namespace Church.Web.Infrastructure;

public static class SiteLinks
{
    public static string? FullAddress(SiteSettings site) =>
        string.Join(", ", new[] { site.AddressLine1, site.City, site.State, site.PostalCode }.Where(s => !string.IsNullOrWhiteSpace(s))) is { Length: > 0 } address
            ? address
            : null;

    public static string? MapUrl(SiteSettings site) =>
        FullAddress(site) is { } address ? $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(address)}" : null;

    /// <summary>tel: link with only the characters phones dial.</summary>
    public static string? TelUrl(SiteSettings site) =>
        string.IsNullOrWhiteSpace(site.Phone) ? null : "tel:" + new string(site.Phone.Where(c => char.IsDigit(c) || c == '+').ToArray());
}

public sealed record MenuGroup(string Name, string OverviewUrl, IReadOnlyList<Church.Data.Services.PageLink> Pages);
