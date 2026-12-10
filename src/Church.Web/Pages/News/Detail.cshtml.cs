using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.News;

public class DetailModel(
    NewsQueries news,
    SiteSettingsService settings,
    IAuthorizationService authorization,
    TimeProvider clock) : PageModel
{
    public NewsDetail Post { get; private set; } = null!;

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public Viewer Viewer { get; private set; } = new(false, false);

    /// <summary>Set when a leader previews a post visitors can't see yet (draft, scheduled or expired).</summary>
    public string? PreviewNote { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, string? slug, CancellationToken cancellationToken)
    {
        var post = await news.GetAsync(id, cancellationToken);
        Viewer = await authorization.ViewerAsync(User);
        if (post is null)
        {
            return NotFound();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var live = post.IsLive(now);
        if (!live && !Viewer.CanManageContent)
        {
            return NotFound();
        }

        if (post.Visibility == ContentVisibility.Members && !Viewer.IsMember)
        {
            // Members-only: visitors are asked to log in; logged-in guests just don't see it.
            return User.Identity?.IsAuthenticated == true ? NotFound() : Challenge();
        }

        Post = post;
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        if (!live)
        {
            PreviewNote = post.IsDraft ? "This post is a draft. Only leaders can see it."
                : post.PublishUtc > now ? $"This post is scheduled for {ChurchTime.Format(post.PublishUtc, Zone)}. Only leaders can see it now."
                : "This post has expired. Only leaders can see it.";
        }

        return Page();
    }
}
