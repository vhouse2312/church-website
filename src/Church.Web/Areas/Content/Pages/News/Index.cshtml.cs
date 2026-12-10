using Church.Core;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.News;

public class IndexModel(NewsQueries news, SiteSettingsService settings, TimeProvider clock) : PageModel
{
    public PagedResult<NewsCard> Result { get; private set; } = new([], 1, 20, 0);

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public DateTime NowUtc { get; private set; }

    public async Task OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        NowUtc = clock.GetUtcNow().UtcDateTime;
        Result = await news.AllAsync(page, 20, cancellationToken);
    }

    public (string Text, string Css) Status(NewsCard post) => post switch
    {
        { IsDraft: true } => ("Draft", "text-bg-secondary"),
        _ when post.PublishUtc > NowUtc => ("Scheduled", "text-bg-info"),
        { ExpireUtc: { } expire } when expire <= NowUtc => ("Expired", "text-bg-light border"),
        _ => ("Live", "text-bg-success"),
    };
}
