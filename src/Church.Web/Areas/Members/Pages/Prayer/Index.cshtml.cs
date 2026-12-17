using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Core.Security;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Members.Pages.Prayer;

public class IndexModel(PrayerService prayers, SiteSettingsService settings, IAuthorizationService authorization) : PageModel
{
    /// <summary>"pastor" shows the pastor-only tab.</summary>
    [BindProperty(SupportsGet = true, Name = "for")]
    public string? For { get; set; }

    [BindProperty(SupportsGet = true, Name = "page")]
    public int PageNumber { get; set; } = 1;

    public bool ShowPastorTab => For == "pastor";

    public PagedResult<PrayerCard> Result { get; private set; } = new([], 1, PrayerService.PageSize, 0);

    public string ViewerId { get; private set; } = "";

    public bool IsPastor { get; private set; }

    public bool ManagesContent { get; private set; }

    public TimeZoneInfo Zone { get; private set; } = TimeZoneInfo.Utc;

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        await LoadViewerAsync(cancellationToken);
        var audience = ShowPastorTab ? PrayerAudience.PastorOnly : PrayerAudience.Church;
        Result = await prayers.ListAsync(audience, ViewerId, IsPastor, PageNumber, cancellationToken);
    }

    /// <summary>Removes a request (writer, leaders for church requests, the pastor for pastor-only ones).</summary>
    public async Task<IActionResult> OnPostRemoveAsync(int id, string? rowVersion, CancellationToken cancellationToken)
    {
        await LoadViewerAsync(cancellationToken);
        var request = await prayers.GetAsync(id, cancellationToken);
        if (request is null)
        {
            TempData["StatusMessage"] = "That prayer request was already removed.";
            return RedirectToPage(new { @for = For });
        }

        if (!PrayerRules.CanRemove(request.Audience, request.SubmittedByUserId, ViewerId, IsPastor, ManagesContent))
        {
            return Forbid();
        }

        var outcome = await prayers.DeleteAsync(id, ContentPages.DecodeRowVersion(rowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not removed: {conflict.ByName} changed this request while you were looking at it. Check it and try again.";
        }
        else
        {
            TempData["StatusMessage"] = "The prayer request was removed.";
        }

        return RedirectToPage(new { @for = request.Audience == PrayerAudience.PastorOnly ? "pastor" : null });
    }

    public bool CanEdit(PrayerCard card) => PrayerRules.CanEdit(card.SubmittedByUserId, ViewerId);

    public bool CanRemove(PrayerCard card) =>
        PrayerRules.CanRemove(card.Audience, card.SubmittedByUserId, ViewerId, IsPastor, ManagesContent);

    public string NameFor(PrayerCard card) =>
        PrayerRules.DisplayName(card.ShowName, card.SubmittedByName, IsPastor || card.SubmittedByUserId == ViewerId);

    public string DateFor(PrayerCard card) =>
        ChurchTime.FormatLongDate(DateOnly.FromDateTime(ChurchTime.ToLocal(card.CreatedUtc, Zone)));

    private async Task LoadViewerAsync(CancellationToken cancellationToken)
    {
        ViewerId = User.UserId() ?? "";
        IsPastor = (await authorization.AuthorizeAsync(User, Permissions.ViewPastorPrayerRequests)).Succeeded;
        ManagesContent = (await authorization.AuthorizeAsync(User, Permissions.ManageContent)).Succeeded;
        Zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
    }
}
