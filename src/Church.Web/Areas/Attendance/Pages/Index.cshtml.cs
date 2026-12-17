using System.Globalization;
using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Attendance.Pages;

public class IndexModel(AttendanceService attendance, SiteSettingsService settings, AuditService audit, TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "page")]
    public int PageNumber { get; set; } = 1;

    public PagedResult<AttendanceRow> Result { get; private set; } = new([], 1, AttendanceService.PageSize, 0);

    public LastChangedMap Changes { get; private set; } = LastChangedMap.Empty;

    public DateOnly Today { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        Today = ChurchTime.Today(clock, zone);
        Result = await attendance.ListAsync(PageNumber, cancellationToken);
        Changes = await audit.LastChangedAsync(nameof(AttendanceRecord), Result.Items.Select(r => (object)r.Id), zone, cancellationToken);
    }

    public static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
