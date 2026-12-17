using System.Globalization;
using Church.Core;
using Church.Core.Content;
using Church.Core.Security;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Members.Pages.Attendance;

public class IndexModel(AttendanceService attendance, SiteSettingsService settings, IAuthorizationService authorization, TimeProvider clock) : PageModel
{
    public static readonly int[] PeriodChoices = [3, 6, 12, 24];

    [BindProperty(SupportsGet = true, Name = "months")]
    public int Months { get; set; } = 12;

    public AttendanceTrend Trend { get; private set; } = AttendanceTrend.Build([], [], DateOnly.MinValue, DateOnly.MinValue);

    public ChartData? CountChart { get; private set; }

    public ChartData? VisitorChart { get; private set; }

    public bool CanEnter { get; private set; }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        if (!PeriodChoices.Contains(Months))
        {
            Months = 12;
        }

        var site = await settings.GetAsync(cancellationToken);
        var today = ChurchTime.Today(clock, ChurchTime.Resolve(site.TimeZoneId));
        var from = new DateOnly(today.Year, today.Month, 1).AddMonths(-(Months - 1));
        var rows = await attendance.RangeAsync(from, today, cancellationToken);
        Trend = AttendanceTrend.Build(
            rows.Select(r => new AttendancePoint(r.ServiceDate, r.ServiceName, r.Count, r.Visitors)),
            Church.Core.Content.Attendance.Services(site.AttendanceServices),
            from,
            today);
        CanEnter = (await authorization.AuthorizeAsync(User, Permissions.EnterAttendance)).Succeeded;

        if (!Trend.IsEmpty)
        {
            CountChart = new ChartData(
                "line",
                Trend.Dates.Select(ShortDate).ToList(),
                Trend.Services.Select(s => new ChartSeries(s, Trend.CountsFor(s))).ToList(),
                "People present");
            if (Trend.TotalVisitors > 0)
            {
                VisitorChart = new ChartData(
                    "bar",
                    Trend.Months.Select(MonthLabel).ToList(),
                    [new ChartSeries("First-time visitors", Trend.VisitorsByMonth.Select(v => (int?)v).ToList())],
                    "First-time visitors");
            }
        }
    }

    public static string ShortDate(DateOnly date) => date.ToString("MMM d", ChurchTime.Culture);

    public static string MonthLabel(DateOnly month) => month.ToString("MMM yyyy", ChurchTime.Culture);

    public static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
