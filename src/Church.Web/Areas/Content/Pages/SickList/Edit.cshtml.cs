using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Church.Web.Areas.Content.Pages.SickList;

public class EditModel(SickListService sickList, SiteSettingsService settings, AuditService audit, TimeProvider clock) : PageModel
{
    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; }

    [BindProperty]
    public Guid RequestId { get; set; }

    public int? Id { get; private set; }

    public bool IsNew => Id is null;

    public bool IsActive { get; private set; } = true;

    public IReadOnlyList<SelectListItem> MemberOptions { get; private set; } = [];

    public IEnumerable<SelectListItem> KindOptions =>
        Enum.GetValues<SickListKind>().Select(k => new SelectListItem(Core.Content.SickList.KindLabel(k), ((int)k).ToString(CultureInfo.InvariantCulture)));

    public sealed class InputModel
    {
        [Required, StringLength(100), Display(Name = "Name")]
        public string PersonName { get; set; } = "";

        [StringLength(450), Display(Name = "Website account (optional)")]
        public string? UserId { get; set; }

        [Display(Name = "List")]
        public SickListKind Kind { get; set; }

        [StringLength(300), Display(Name = "Send cards to (optional)")]
        public string? SendCardsTo { get; set; }

        [StringLength(300), Display(Name = "Note (optional)")]
        public string? Note { get; set; }

        [Required, Display(Name = "Check again on")]
        public DateOnly ReviewOn { get; set; }

        public static InputModel From(SickListEntry e) => new()
        {
            PersonName = e.PersonName,
            UserId = e.UserId,
            Kind = e.Kind,
            SendCardsTo = e.SendCardsTo,
            Note = e.Note,
            ReviewOn = e.ReviewOn,
        };

        public void ApplyTo(SickListEntry e)
        {
            e.PersonName = string.Join(' ', PersonName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            e.UserId = string.IsNullOrWhiteSpace(UserId) ? null : UserId;
            e.Kind = Kind;
            e.SendCardsTo = string.IsNullOrWhiteSpace(SendCardsTo) ? null : SendCardsTo.Trim();
            e.Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim();
            e.ReviewOn = ReviewOn;
        }
    }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        if (id is null)
        {
            Input = new InputModel { ReviewOn = DefaultReviewDate() };
            RequestId = Guid.NewGuid();
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var entry = await sickList.GetForEditAsync(id.Value, cancellationToken);
        if (entry is null)
        {
            return NotFound();
        }

        Show(entry);
        Input = InputModel.From(entry);
        await TrackAsync(entry, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        var existing = id is null ? null : await sickList.GetForEditAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        if (existing is not null)
        {
            Id = existing.Id;
            IsActive = existing.IsActive;
        }

        if (!string.IsNullOrWhiteSpace(Input.UserId) && !await sickList.UserExistsAsync(Input.UserId, cancellationToken))
        {
            ModelState.AddModelError("Input.UserId", "That account no longer exists. Choose another or leave it empty.");
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        if (existing is null)
        {
            var entry = new SickListEntry { RequestId = RequestId };
            Input.ApplyTo(entry);
            var created = await sickList.CreateAsync(entry, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError("Input.PersonName", created.Error!);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted ? "That person was already added." : $"{entry.PersonName} was added to the list.";
            return RedirectToPage("Index");
        }

        var outcome = await sickList.UpdateAsync(existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, cancellationToken);
        return await AfterUpdateAsync(outcome, existing, $"{Input.PersonName.Trim()} was saved.", cancellationToken);
    }

    /// <summary>Takes the person off the list (recovered, moved away). The entry is kept for history.</summary>
    public Task<IActionResult> OnPostRemoveAsync(int id, CancellationToken cancellationToken) =>
        SetActiveAsync(id, false, cancellationToken);

    public Task<IActionResult> OnPostRestoreAsync(int id, CancellationToken cancellationToken) =>
        SetActiveAsync(id, true, cancellationToken);

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await sickList.DeleteAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this entry while you were looking at it. Check it and try again.";
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The entry was deleted.";
        return RedirectToPage("Index");
    }

    private async Task<IActionResult> SetActiveAsync(int id, bool active, CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        var existing = await sickList.GetForEditAsync(id, cancellationToken);
        if (existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        var outcome = await sickList.UpdateAsync(
            id,
            ContentPages.DecodeRowVersion(RowVersion),
            e =>
            {
                e.IsActive = active;
                if (active && e.ReviewOn < ChurchTime.Today(clock, zone))
                {
                    e.ReviewOn = DefaultReviewDate();
                }
            },
            cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = active ? $"{existing.PersonName} is back on the list." : $"{existing.PersonName} was removed from the list.";
            return RedirectToPage("Index", active ? null : new { removed = "true" });
        }

        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not changed: {conflict.ByName} changed this entry while you were looking at it. Check it and try again.";
            return RedirectToPage(new { id });
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage(new { id });
    }

    private async Task<IActionResult> AfterUpdateAsync(
        SaveOutcome<SickListEntry> outcome, SickListEntry existing, string success, CancellationToken cancellationToken)
    {
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = success;
            return RedirectToPage("Index");
        }

        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            IsActive = current.IsActive;
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current), conflict, zone));
            return Page();
        }

        if (outcome.Errors.Count > 0 && outcome.Errors[0] != ContentStore.DeletedMessage)
        {
            ModelState.AddModelError("Input.PersonName", outcome.Errors[0]);
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    private DateOnly DefaultReviewDate() => ChurchTime.Today(clock, zone).AddDays(Core.Content.SickList.DefaultReviewDays);

    private void Show(SickListEntry entry)
    {
        Id = entry.Id;
        IsActive = entry.IsActive;
        RowVersion = Convert.ToBase64String(entry.RowVersion);
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var site = await settings.GetAsync(cancellationToken);
        zone = ChurchTime.Resolve(site.TimeZoneId);
        var members = await sickList.MemberChoicesAsync(cancellationToken);
        MemberOptions = [new SelectListItem("No account (not on the website)", ""), .. members.Select(m => new SelectListItem(m.Name, m.Id))];
    }

    private async Task TrackAsync(SickListEntry? entry, CancellationToken cancellationToken)
    {
        if (entry is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel { ReviewOn = Input.ReviewOn }));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(SickListEntry), entry.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(entry)).WithLastChanges(changes, zone));
    }
}
