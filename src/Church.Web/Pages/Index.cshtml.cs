using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages;

public class IndexModel(SiteSettingsService settings) : PageModel
{
    public SiteSettings Site { get; private set; } = new();

    public IReadOnlyList<string> ServiceTimes { get; private set; } = [];

    public string? MapUrl { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Site = await settings.GetAsync(cancellationToken);
        ServiceTimes = (Site.ServiceTimes ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var address = string.Join(", ", new[] { Site.AddressLine1, Site.City, Site.State, Site.PostalCode }.Where(s => !string.IsNullOrWhiteSpace(s)));
        MapUrl = address.Length == 0 ? null : $"https://www.google.com/maps/search/?api=1&query={Uri.EscapeDataString(address)}";
    }
}
