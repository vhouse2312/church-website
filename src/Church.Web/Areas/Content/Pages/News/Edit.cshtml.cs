using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.News;

[RequestSizeLimit(12 * 1024 * 1024)]
public class EditModel(
    ContentStore store,
    NewsQueries news,
    SiteSettingsService settings,
    AuditService audit,
    TimeProvider clock) : PageModel
{
    private static readonly Dictionary<string, string[]> FieldMap = new()
    {
        [nameof(NewsPost.PublishUtc)] = [nameof(InputModel.PublishLocal)],
        [nameof(NewsPost.ExpireUtc)] = [nameof(InputModel.ExpireLocal)],
    };

    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; } // empty for new items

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

    public bool IsNew => Id is null;

    public sealed class InputModel
    {
        [Required, StringLength(150)]
        public string Title { get; set; } = "";

        [StringLength(300), Display(Name = "Short summary (optional)")]
        public string? Summary { get; set; }

        [Required, StringLength(20000), Display(Name = "Article")]
        public string Body { get; set; } = "";

        [Display(Name = "Who can see it")]
        public ContentVisibility Visibility { get; set; }

        [Display(Name = "Pin to the top")]
        public bool IsPinned { get; set; }

        [Display(Name = "Draft (hidden until you uncheck this)")]
        public bool IsDraft { get; set; }

        [Required, Display(Name = "Show from")]
        public DateTime PublishLocal { get; set; }

        [Display(Name = "Hide after (optional)")]
        public DateTime? ExpireLocal { get; set; }

        [StringLength(200), Display(Name = "Picture description (alt text)")]
        public string? ImageAlt { get; set; }

        public static InputModel From(NewsPost p, TimeZoneInfo zone) => new()
        {
            Title = p.Title,
            Summary = p.Summary,
            Body = p.Body,
            Visibility = p.Visibility,
            IsPinned = p.IsPinned,
            IsDraft = p.IsDraft,
            PublishLocal = ChurchTime.ToLocal(p.PublishUtc, zone),
            ExpireLocal = p.ExpireUtc is { } expire ? ChurchTime.ToLocal(expire, zone) : null,
            ImageAlt = p.ImageAlt,
        };

        public void ApplyTo(NewsPost p, TimeZoneInfo zone)
        {
            p.Title = Title.Trim();
            p.Summary = Clean(Summary);
            p.Body = Body.ReplaceLineEndings("\n").Trim();
            p.Visibility = Visibility;
            p.IsPinned = IsPinned;
            p.IsDraft = IsDraft;
            p.PublishUtc = ChurchTime.ToUtc(PublishLocal, zone);
            p.ExpireUtc = ExpireLocal is { } expire ? ChurchTime.ToUtc(expire, zone) : null;
            p.ImageAlt = Clean(ImageAlt);
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        if (id is null)
        {
            var now = ChurchTime.ToLocal(clock.GetUtcNow().UtcDateTime, zone);
            Input = new InputModel { IsDraft = true, PublishLocal = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerMinute)) };
            RequestId = Guid.NewGuid();
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var post = await news.GetForEditAsync(id.Value, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        Show(post);
        Input = InputModel.From(post, zone);
        RowVersion = Convert.ToBase64String(post.RowVersion);
        await TrackAsync(post, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var existing = id is null ? null : await news.GetForEditAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        if (existing is not null)
        {
            Show(existing);
        }

        if (Input.ExpireLocal is { } expire && expire <= Input.PublishLocal)
        {
            ModelState.AddModelError("Input.ExpireLocal", "\"Hide after\" must be later than \"Show from\".");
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
            var post = new NewsPost { RequestId = RequestId };
            Input.ApplyTo(post, zone);
            var created = await store.CreateAsync(post, image, null, cancellationToken);
            TempData["StatusMessage"] = created.AlreadyExisted ? "That post was already saved." : $"\"{post.Title}\" was saved.";
            return RedirectToPage("Index");
        }

        var outcome = await store.UpdateAsync<NewsPost>(
            existing.Id, ContentPages.DecodeRowVersion(RowVersion), p => Input.ApplyTo(p, zone), image, null, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = $"\"{Input.Title.Trim()}\" was saved.";
            return RedirectToPage("Index");
        }

        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            Show(current);
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current, zone), conflict, zone));
            if (image.Kind != ImageChangeKind.Keep)
            {
                ModelState.AddModelError(nameof(Upload), "Your picture change was not saved. Choose it again if you still want it.");
            }

            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await store.DeleteAsync<NewsPost>(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this post while you were looking at it. Check it and try again.";
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The post was deleted.";
        return RedirectToPage("Index");
    }

    private void Show(NewsPost post)
    {
        Id = post.Id;
        ImageKey = post.ImageKey;
    }

    private async Task LoadZoneAsync(CancellationToken cancellationToken) =>
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);

    private async Task TrackAsync(NewsPost? post, CancellationToken cancellationToken)
    {
        if (post is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel { IsDraft = true, PublishLocal = Input.PublishLocal }));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(NewsPost), post.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(post, zone)).WithLastChanges(changes, zone, fieldMap: FieldMap));
    }
}
