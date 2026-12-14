using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.Bulletin;

public class IndexModel(ProgramService programs, SiteSettingsService settings, IAuthorizationService authorization, TimeProvider clock) : PageModel
{
    public ProgramDetail? Program { get; private set; }

    public IReadOnlyList<ProgramLine> Order { get; private set; } = [];

    public SiteSettings Site { get; private set; } = new();

    public Viewer Viewer { get; private set; } = new(false, false);

    /// <summary>True when the address named a date (an archived or upcoming program) rather than "the current one".</summary>
    public bool IsDated { get; private set; }

    public bool IsPast { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? date, CancellationToken cancellationToken)
    {
        Site = await settings.GetAsync(cancellationToken);
        Viewer = await authorization.ViewerAsync(User);
        var today = ChurchTime.Today(clock, ChurchTime.Resolve(Site.TimeZoneId));
        if (date is not null)
        {
            if (ContentPages.ParseDate(date) is not { } day)
            {
                return NotFound();
            }

            IsDated = true;
            Program = await programs.ByDateAsync(day, Viewer.CanManageContent, cancellationToken);
            if (Program is null)
            {
                return NotFound();
            }
        }
        else
        {
            Program = await programs.CurrentAsync(today, cancellationToken);
        }

        if (Program is not null)
        {
            Order = ProgramFormatter.ParseOrder(Program.OrderOfService);
            IsPast = Program.ServiceDate < today;
            var when = ChurchTime.FormatLongDate(Program.ServiceDate);
            ViewData["Description"] = Program.Theme is null
                ? $"{Program.Title}, {when}: order of service and announcements."
                : $"{Program.Title}, {when}: {Program.Theme}. Order of service and announcements.";
            if (Program.IsDraft)
            {
                ViewData["NoIndex"] = true;
            }
        }

        return Page();
    }
}
