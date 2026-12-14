using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.Messages;

public class DetailModel(MessageService messages, SiteSettingsService settings) : PageModel
{
    public VisitorMessage Message { get; private set; } = null!;

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken cancellationToken)
    {
        var message = await messages.GetAsync(id, cancellationToken);
        if (message is null)
        {
            TempData["ErrorMessage"] = "That message was deleted.";
            return RedirectToPage("Index");
        }

        Message = message;
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        return Page();
    }

    public async Task<IActionResult> OnPostHandledAsync(int id, bool handled, CancellationToken cancellationToken)
    {
        if (!await messages.SetHandledAsync(id, handled, cancellationToken))
        {
            TempData["ErrorMessage"] = "That message was deleted.";
            return RedirectToPage("Index");
        }

        TempData["StatusMessage"] = handled ? "Marked as done." : "Moved back to follow up.";
        return handled ? RedirectToPage("Index") : RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        await messages.DeleteAsync(id, cancellationToken);
        TempData["StatusMessage"] = "The message was deleted.";
        return RedirectToPage("Index");
    }
}
