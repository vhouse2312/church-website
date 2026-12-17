using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Site.Pages.SitePages;

[RequestSizeLimit(12 * 1024 * 1024)]
public class EditModel(ContentStore store, PageQueries pages, SiteSettingsService settings, AuditService audit) : PageModel
{
    private const string DuplicateSlug = "Another page already uses this web address. Choose a different one.";

    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; } // empty for new pages

    [BindProperty]
    public Guid RequestId { get; set; }

    [BindProperty]
    [Display(Name = "Picture (optional)")]
    public IFormFile? Upload { get; set; }

    [BindProperty]
    [Display(Name = "Remove the picture")]
    public bool RemoveImage { get; set; }

    public int? Id { get; private set; }

    public string? ImageKey { get; private set; }

    public string? LiveUrl { get; private set; }

    public bool IsNew => Id is null;

    public sealed class InputModel
    {
        [Required, StringLength(150)]
        public string Title { get; set; } = "";

        [StringLength(PageAddress.MaxSlugLength), Display(Name = "Web address (optional)")]
        public string? Slug { get; set; }

        [StringLength(300), Display(Name = "Short description")]
        public string? Description { get; set; }

        [Required, StringLength(30000), Display(Name = "Page text")]
        public string Body { get; set; } = "";

        [Display(Name = "Menu")]
        public PageSection Section { get; set; }

        [Range(0, 999), Display(Name = "Order in the menu")]
        public int SortOrder { get; set; }

        [Display(Name = "Draft (hidden until you uncheck this)")]
        public bool IsDraft { get; set; }

        [Display(Name = "Who can see it")]
        public ContentVisibility Visibility { get; set; }

        [StringLength(200), Display(Name = "Picture description (alt text)")]
        public string? ImageAlt { get; set; }

        public static InputModel From(SitePage p) => new()
        {
            Title = p.Title,
            Slug = p.Slug,
            Description = p.Description,
            Body = p.Body,
            Section = p.Section,
            SortOrder = p.SortOrder,
            IsDraft = p.IsDraft,
            Visibility = p.Visibility,
            ImageAlt = p.ImageAlt,
        };

        public string EffectiveSlug => PageAddress.Slugify(string.IsNullOrWhiteSpace(Slug) ? Title : Slug);

        public void ApplyTo(SitePage p)
        {
            p.Title = Title.Trim();
            p.Slug = EffectiveSlug;
            p.Description = Clean(Description);
            p.Body = Body.ReplaceLineEndings("\n").Trim();
            p.Section = Section;
            p.SortOrder = SortOrder;
            p.IsDraft = IsDraft;
            p.Visibility = Visibility;
            p.ImageAlt = Clean(ImageAlt);
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        if (id is null)
        {
            Input = new InputModel { IsDraft = true };
            RequestId = Guid.NewGuid();
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var page = await pages.GetForEditAsync(id.Value, cancellationToken);
        if (page is null)
        {
            return NotFound();
        }

        Show(page);
        Input = InputModel.From(page);
        RowVersion = Convert.ToBase64String(page.RowVersion);
        await TrackAsync(page, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var existing = id is null ? null : await pages.GetForEditAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        if (existing is not null)
        {
            Show(existing);
        }

        var slug = Input.EffectiveSlug;
        if (slug.Length == 0)
        {
            ModelState.AddModelError("Input.Slug", "Use letters or numbers in the title or web address.");
        }
        else if (slug == ChurchHistory.Slug)
        {
            ModelState.AddModelError("Input.Slug", "That web address is used by the Our story page (Manage → Church history). Choose a different one.");
        }
        else if (await pages.SlugTakenAsync(slug, existing?.Id, cancellationToken))
        {
            ModelState.AddModelError("Input.Slug", DuplicateSlug);
        }

        var (image, imageError) = await ContentPages.CardImageAsync(Upload, RemoveImage, cancellationToken);
        if (imageError is not null)
        {
            ModelState.AddModelError(nameof(Upload), imageError);
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        if (existing is null)
        {
            var page = new SitePage { RequestId = RequestId };
            Input.ApplyTo(page);
            var created = await store.CreateAsync(page, image, DuplicateSlug, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError("Input.Slug", created.Error!);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            pages.Invalidate();
            TempData["StatusMessage"] = created.AlreadyExisted ? "That page was already saved." : $"\"{page.Title}\" was saved.";
            return RedirectToPage("Index");
        }

        var outcome = await store.UpdateAsync<SitePage>(
            existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, image, DuplicateSlug, cancellationToken);
        if (outcome.Succeeded)
        {
            pages.Invalidate();
            TempData["StatusMessage"] = $"\"{Input.Title.Trim()}\" was saved.";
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
                ModelState.AddModelError(nameof(Upload), "Your picture change was not saved. Choose it again if you still want it.");
            }

            return Page();
        }

        if (outcome.Errors.Contains(DuplicateSlug))
        {
            ModelState.AddModelError("Input.Slug", DuplicateSlug);
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await store.DeleteAsync<SitePage>(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this page while you were looking at it. Check it and try again.";
            return RedirectToPage(new { id });
        }

        pages.Invalidate();
        TempData["StatusMessage"] = "The page was deleted.";
        return RedirectToPage("Index");
    }

    private void Show(SitePage page)
    {
        Id = page.Id;
        ImageKey = page.ImageKey;
        LiveUrl = PageAddress.Url(page.Section, page.Slug);
    }

    private async Task LoadZoneAsync(CancellationToken cancellationToken) =>
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);

    private async Task TrackAsync(SitePage? page, CancellationToken cancellationToken)
    {
        if (page is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel { IsDraft = true }));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(SitePage), page.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(page)).WithLastChanges(changes, zone));
    }
}
