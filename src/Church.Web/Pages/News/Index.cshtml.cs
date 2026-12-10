using Church.Core;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.News;

public class IndexModel(
    NewsQueries news,
    SiteSettingsService settings,
    SiteImageService images,
    IAuthorizationService authorization) : PageModel
{
    public PagedResult<NewsCard> Result { get; private set; } = new([], 1, 12, 0);

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public SlotImageMap Images { get; private set; } = new(new Dictionary<string, SiteImageInfo>());

    public Viewer Viewer { get; private set; } = new(false, false);

    public async Task OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        Viewer = await authorization.ViewerAsync(User);
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Images = await images.GetMapAsync(cancellationToken);
        Result = await news.PublishedAsync(Viewer.IsMember, page, 12, cancellationToken);
    }
}
