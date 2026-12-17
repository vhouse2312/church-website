using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.Scripture;

public class IndexModel(ScriptureQueries scripture, SiteSettingsService settings, TimeProvider clock, AuditService audit) : PageModel
{
    /// <summary>Who last changed each item on this page (from the audit log).</summary>
    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public PagedResult<ScheduledVerseItem> Result { get; private set; } = new([], 1, 20, 0);

    public VerseOfThePeriod Current { get; private set; } = new("", "", false);

    public ScriptureMode Mode { get; private set; }

    public DateOnly Today { get; private set; }

    public async Task OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        var site = await settings.GetAsync(cancellationToken);
        Mode = site.ScriptureMode;
        Today = ChurchTime.Today(clock, ChurchTime.Resolve(site.TimeZoneId));
        Current = await scripture.CurrentAsync(Today, Mode, cancellationToken);
        Result = await scripture.AllAsync(page, 20, cancellationToken);
        Changes = await audit.LastChangedAsync(nameof(ScriptureVerse), Result.Items.Select(i => (object)i.Id), ChurchTime.Resolve(site.TimeZoneId), cancellationToken);
    }
}
