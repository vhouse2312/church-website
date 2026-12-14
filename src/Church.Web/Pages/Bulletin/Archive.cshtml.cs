using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.Bulletin;

public class ArchiveModel(ProgramService programs) : PageModel
{
    public PagedResult<ProgramListItem> Result { get; private set; } = new([], 1, 20, 0);

    public async Task OnGetAsync(int page = 1, CancellationToken cancellationToken = default)
    {
        Result = await programs.PublishedListAsync(page, 20, cancellationToken);
        ViewData["Description"] = "Past weekly programs: order of service and announcements.";
    }
}
