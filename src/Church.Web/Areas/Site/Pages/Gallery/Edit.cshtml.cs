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

namespace Church.Web.Areas.Site.Pages.Gallery;

[RequestSizeLimit(12 * 1024 * 1024)]
public class EditModel(
    ContentStore store,
    GalleryService gallery,
    SiteSettingsService settings,
    AuditService audit) : PageModel
{
    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; }

    [BindProperty]
    [Display(Name = "Replace the photo")]
    public IFormFile? Upload { get; set; }

    public int Id { get; private set; }

    public string? ImageKey { get; private set; }

    /// <summary>Property names match <see cref="GalleryPhoto"/> so audit "last changed" info lines up.</summary>
    public sealed class InputModel
    {
        [StringLength(200), Display(Name = "Caption")]
        public string? Caption { get; set; }

        [Range(0, 999), Display(Name = "Position (lower shows first)")]
        public int SortOrder { get; set; }

        public static InputModel From(GalleryPhoto p) => new() { Caption = p.Caption, SortOrder = p.SortOrder };

        public void ApplyTo(GalleryPhoto p)
        {
            p.Caption = string.IsNullOrWhiteSpace(Caption) ? null : Caption.Trim();
            p.SortOrder = SortOrder;
        }
    }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var photo = await gallery.GetForEditAsync(id, cancellationToken);
        if (photo is null)
        {
            return NotFound();
        }

        Show(photo);
        Input = InputModel.From(photo);
        RowVersion = Convert.ToBase64String(photo.RowVersion);
        await TrackAsync(photo, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var existing = await gallery.GetForEditAsync(id, cancellationToken);
        if (existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        Show(existing);
        var (image, imageError) = await ContentPages.CardImageAsync(Upload, remove: false, cancellationToken, ImageSlots.GalleryPhoto);
        if (imageError is not null)
        {
            ModelState.AddModelError(nameof(Upload), imageError);
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        var outcome = await store.UpdateAsync<GalleryPhoto>(
            id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, image, null, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = "The photo was saved.";
            return RedirectToPage("Index");
        }

        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            Show(current);
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current), conflict, zone));
            if (image.Kind != ImageChangeKind.Keep)
            {
                ModelState.AddModelError(nameof(Upload), "Your new photo was not saved. Choose it again if you still want it.");
            }

            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await store.DeleteAsync<GalleryPhoto>(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this photo while you were looking at it. Check it and try again.";
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The photo was removed from the gallery.";
        return RedirectToPage("Index");
    }

    private void Show(GalleryPhoto photo)
    {
        Id = photo.Id;
        ImageKey = photo.ImageKey;
    }

    private async Task LoadZoneAsync(CancellationToken cancellationToken) =>
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);

    private async Task TrackAsync(GalleryPhoto photo, CancellationToken cancellationToken)
    {
        var changes = await audit.LastChangesAsync(nameof(GalleryPhoto), photo.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(photo)).WithLastChanges(changes, zone));
    }
}
