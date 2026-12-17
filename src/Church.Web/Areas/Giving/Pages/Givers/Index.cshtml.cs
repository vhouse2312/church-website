using Church.Core.Content;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Giving.Pages.Givers;

public class IndexModel(GivingService giving) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "q")]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true, Name = "page")]
    public int PageNumber { get; set; } = 1;

    public PagedResult<GiverInfo> Givers { get; private set; } = new([], 1, GivingService.PageSize, 0);

    public async Task OnGetAsync(CancellationToken cancellationToken) =>
        Givers = await giving.SearchGiversAsync(Search, PageNumber, cancellationToken);
}
