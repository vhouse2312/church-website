using Church.Core;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Admin.Pages.Audit;

public class IndexModel(AuditService audit, SiteSettingsService settings) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? Entity { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Key { get; set; }

    [BindProperty(SupportsGet = true, Name = "user")]
    public string? UserName { get; set; }

    /// <summary>Where the History button came from (an edit page); local URLs only.</summary>
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    [BindProperty(SupportsGet = true, Name = "page")]
    public int PageNumber { get; set; } = 1;

    public PagedResult<AuditRow> Result { get; private set; } = new([], 1, 50, 0);

    public IReadOnlyList<string> EntityTypes { get; private set; } = [];

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    /// <summary>True when showing the history of one record (from an edit page's History button).</summary>
    public bool IsSingleRecord => !string.IsNullOrWhiteSpace(Entity) && !string.IsNullOrWhiteSpace(Key);

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        EntityTypes = await audit.EntityTypesAsync(cancellationToken);
        Result = await audit.SearchAsync(new AuditQuery(Entity, Key, UserName, PageNumber), cancellationToken);
        if (!Url.IsLocalUrl(ReturnUrl))
        {
            ReturnUrl = null;
        }
    }
}
