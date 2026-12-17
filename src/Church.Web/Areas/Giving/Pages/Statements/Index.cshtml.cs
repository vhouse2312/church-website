using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Giving.Pages.Statements;

public class IndexModel(GivingService giving, TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "year")]
    public int? Year { get; set; }

    public int ShownYear { get; private set; }

    public IReadOnlyList<int> Years { get; private set; } = [];

    public IReadOnlyList<StatementRow> Rows { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Years = await giving.YearsAsync(cancellationToken);

        // Statements are usually for last year once January comes.
        var now = clock.GetUtcNow();
        var fallback = now.Month <= 2 && Years.Contains(now.Year - 1) ? now.Year - 1 : now.Year;
        ShownYear = Year is int y && Years.Contains(y) ? y : fallback;
        Rows = await giving.StatementRowsAsync(ShownYear, cancellationToken);
    }
}
