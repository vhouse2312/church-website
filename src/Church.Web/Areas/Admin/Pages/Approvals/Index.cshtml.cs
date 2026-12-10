using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Admin.Pages.Approvals;

public class IndexModel(UserAdminService admin, SiteSettingsService settings) : PageModel
{
    public IReadOnlyList<UserListItem> Pending { get; private set; } = [];

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        Pending = await admin.ApprovalQueueAsync(cancellationToken);
        Zone = Core.ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
    }

    public async Task<IActionResult> OnPostApproveAsync(string id, string rowVersion, string name, CancellationToken cancellationToken)
    {
        var outcome = await admin.ApproveAsync(User.UserId()!, id, Decode(rowVersion), cancellationToken);
        Report(outcome, $"{name} is now a Member.");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDeclineAsync(string id, string rowVersion, string name, CancellationToken cancellationToken)
    {
        var outcome = await admin.DeclineAsync(id, Decode(rowVersion), cancellationToken);
        Report(outcome, $"{name} was declined and stays a Guest.");
        return RedirectToPage();
    }

    private void Report(SaveOutcome<UserRolesDetail> outcome, string success)
    {
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = success;
        }
        else if (outcome.Conflict is { } conflict)
        {
            TempData["ErrorMessage"] = $"{conflict.ByName} changed this account just now. Check the list and try again.";
        }
        else
        {
            TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        }
    }

    private static byte[] Decode(string value)
    {
        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            return [];
        }
    }
}
