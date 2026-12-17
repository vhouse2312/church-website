using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.News;

public class IndexModel(NewsQueries news, SiteSettingsService settings, TimeProvider clock, AuditService audit) : PageModel
{
    /// <summary>Who last changed each item on this page (from the audit log).</summary>
    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public PagedResult<NewsCard> Result { get; private set; } = new([], 1, 20, 0);

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public DateTime NowUtc { get; private set; }

    public async Task OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        NowUtc = clock.GetUtcNow().UtcDateTime;
        Result = await news.AllAsync(page, 20, cancellationToken);
        Changes = await audit.LastChangedAsync(nameof(NewsPost), Result.Items.Select(i => (object)i.Id), Zone, cancellationToken);
    }

    public (string Text, string Css) Status(NewsCard post) => post switch
    {
        { IsDraft: true } => ("Draft", "text-bg-secondary"),
        _ when post.PublishUtc > NowUtc => ("Scheduled", "text-bg-info"),
        { ExpireUtc: { } expire } when expire <= NowUtc => ("Expired", "text-bg-light border"),
        _ => ("Live", "text-bg-success"),
    };
}
