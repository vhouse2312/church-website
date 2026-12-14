using Church.Core;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.Messages;

public class IndexModel(MessageService messages, SiteSettingsService settings) : PageModel
{
    public PagedResult<MessageListItem> Result { get; private set; } = new([], 1, 20, 0);

    public bool Handled { get; private set; }

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(bool handled = false, int page = 1, CancellationToken cancellationToken = default)
    {
        Handled = handled;
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Result = await messages.InboxAsync(handled, page, 20, cancellationToken);
    }
}
