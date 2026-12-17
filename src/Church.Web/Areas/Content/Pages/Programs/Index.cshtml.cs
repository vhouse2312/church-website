using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.Programs;

public class IndexModel(ProgramService programs, SiteSettingsService settings, TimeProvider clock, AuditService audit) : PageModel
{
    /// <summary>Who last changed each item on this page (from the audit log).</summary>
    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public PagedResult<ProgramListItem> Result { get; private set; } = new([], 1, 20, 0);

    public DateOnly Today { get; private set; }

    public async Task OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        var site = await settings.GetAsync(cancellationToken);
        Today = ChurchTime.Today(clock, ChurchTime.Resolve(site.TimeZoneId));
        Result = await programs.AllAsync(page, 20, cancellationToken);
        Changes = await audit.LastChangedAsync(nameof(WeeklyProgram), Result.Items.Select(i => (object)i.Id), ChurchTime.Resolve(site.TimeZoneId), cancellationToken);
    }
}
