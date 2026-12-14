using Church.Core;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.Programs;

public class IndexModel(ProgramService programs, SiteSettingsService settings, TimeProvider clock) : PageModel
{
    public PagedResult<ProgramListItem> Result { get; private set; } = new([], 1, 20, 0);

    public DateOnly Today { get; private set; }

    public async Task OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        var site = await settings.GetAsync(cancellationToken);
        Today = ChurchTime.Today(clock, ChurchTime.Resolve(site.TimeZoneId));
        Result = await programs.AllAsync(page, 20, cancellationToken);
    }
}
