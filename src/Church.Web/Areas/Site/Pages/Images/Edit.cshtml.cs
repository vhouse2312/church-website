using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Church.Core;
using Church.Core.Entities;
using Church.Core.Imaging;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Site.Pages.Images;

[RequestSizeLimit(12 * 1024 * 1024)]
public class EditModel(SiteImageService images, SiteSettingsService settings, AuditService audit) : PageModel
{
    public ImageSlot Slot { get; private set; } = ImageSlots.Logo;

    public SiteImageInfo? Current { get; private set; }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; } // empty for new items

    [BindProperty]
    [Display(Name = "New image")]
    public IFormFile? Upload { get; set; }

    public sealed class InputModel
    {
        [StringLength(200), Display(Name = "Description for screen readers (alt text)")]
        public string? AltText { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(string slot, CancellationToken cancellationToken)
    {
        if (!TryFindSlot(slot))
        {
            return NotFound();
        }

        Current = await images.GetAsync(Slot.Key, cancellationToken);
        Input = new InputModel { AltText = Current?.AltText };
        RowVersion = Current is null ? "" : Convert.ToBase64String(Current.RowVersion);
        await TrackAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string slot, CancellationToken cancellationToken)
    {
        if (!TryFindSlot(slot))
        {
            return NotFound();
        }

        byte[]? webp = null;
        if (Upload is { Length: > 0 })
        {
            await using var stream = Upload.OpenReadStream();
            var result = await SlotImageProcessor.ProcessAsync(stream, Slot, cancellationToken);
            if (result.Webp is null)
            {
                ModelState.AddModelError(nameof(Upload), result.Error ?? "That image couldn't be used.");
            }

            webp = result.Webp;
        }

        Current = await images.GetAsync(Slot.Key, cancellationToken);
        if (ModelState.IsValid)
        {
            var outcome = await images.SaveAsync(Slot, webp, Input.AltText, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
            if (outcome.Succeeded)
            {
                TempData["StatusMessage"] = $"{Slot.Name} was saved.";
                return RedirectToPage("Index");
            }

            if (outcome is { Current: { } now, Conflict: { } conflict })
            {
                Current = now;
                RowVersion = Convert.ToBase64String(now.RowVersion);
                ModelState.Remove(nameof(RowVersion));
                var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
                ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, new InputModel { AltText = now.AltText }, conflict, zone));
                if (webp is not null)
                {
                    ModelState.AddModelError(nameof(Upload), "Your image was not saved. Choose it again if you still want it.");
                }

                return Page();
            }

            foreach (var error in outcome.Errors)
            {
                ModelState.AddModelError("", error);
            }
        }

        await TrackAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostRemoveAsync(string slot, CancellationToken cancellationToken)
    {
        if (!TryFindSlot(slot))
        {
            return NotFound();
        }

        await images.RemoveAsync(Slot, cancellationToken);
        TempData["StatusMessage"] = $"{Slot.Name} was removed. The placeholder shows until a new image is uploaded.";
        return RedirectToPage("Index");
    }

    private bool TryFindSlot(string key)
    {
        if (ImageSlots.Find(key) is not { SiteWide: true } slot)
        {
            return false;
        }

        Slot = slot;
        return true;
    }

    private async Task TrackAsync(CancellationToken cancellationToken)
    {
        var data = FieldTrackingData.From(new InputModel { AltText = Current?.AltText });
        if (Current is not null)
        {
            var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
            var changes = await audit.LastChangesAsync(nameof(SiteImage), Current.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
            data.WithLastChanges(changes, zone);
        }

        ViewData.SetFieldTracking(data);
    }
}
