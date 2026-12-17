using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Core.Security;
using Church.Data.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.About;

/// <summary>Public church history: founding year, summary, timeline, founders and past pastors.</summary>
public class OurStoryModel(HistoryService history, SiteSettingsService settings, IAuthorizationService authorization, TimeProvider clock) : PageModel
{
    public ChurchStory Story { get; private set; } = new(null, null, [], []);

    public SiteSettings Site { get; private set; } = new();

    public int? YearsOfWorship { get; private set; }

    public bool CanManage { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        Story = await history.StoryAsync(cancellationToken);
        CanManage = (await authorization.AuthorizeAsync(User, Permissions.ManageSite)).Succeeded;
        if (!Story.HasContent && !CanManage)
        {
            return NotFound();
        }

        Site = await settings.GetAsync(cancellationToken);
        YearsOfWorship = ChurchHistory.YearsOfWorship(Story.FoundedYear, ChurchTime.Today(clock, ChurchTime.Resolve(Site.TimeZoneId)).Year);
        return Page();
    }
}
