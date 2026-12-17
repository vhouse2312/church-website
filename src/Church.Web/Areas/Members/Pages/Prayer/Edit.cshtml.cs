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

namespace Church.Web.Areas.Members.Pages.Prayer;

/// <summary>Share a prayer request, or change your own. Only the writer can change its words.</summary>
public class EditModel(PrayerService prayers, SiteSettingsService settings, AuditService audit) : PageModel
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

    public sealed class InputModel
    {
        [StringLength(100), Display(Name = "Who or what to pray for (optional)")]
        public string? Subject { get; set; }

        [Required(ErrorMessage = "Please write your prayer request."), StringLength(1000), Display(Name = "Your prayer request")]
        public string Body { get; set; } = "";

        [Display(Name = "Who can see it")]
        public PrayerAudience Audience { get; set; }

        [Display(Name = "Show my name to other members")]
        public bool ShowName { get; set; } = true;

        [Display(Name = "This prayer has been answered")]
        public bool IsAnswered { get; set; }

        public static InputModel From(PrayerRequest p) => new()
        {
            Subject = p.Subject,
            Body = p.Body,
            Audience = p.Audience,
            ShowName = p.ShowName,
            IsAnswered = p.IsAnswered,
        };

        public void ApplyTo(PrayerRequest p)
        {
            p.Subject = string.IsNullOrWhiteSpace(Subject) ? null : Subject.Trim();
            p.Body = Body.Trim().ReplaceLineEndings("\n");
            p.Audience = Enum.IsDefined(Audience) ? Audience : PrayerAudience.Church;
            p.ShowName = ShowName;
            p.IsAnswered = IsAnswered;
        }
    }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        if (id is null)
        {
            Input = new InputModel();
            RequestId = Guid.NewGuid();
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var request = await prayers.GetAsync(id.Value, cancellationToken);
        if (request is null)
        {
            return NotFound();
        }

        if (!PrayerRules.CanEdit(request.SubmittedByUserId, User.UserId() ?? ""))
        {
            return Forbid();
        }

        Show(request);
        Input = InputModel.From(request);
        await TrackAsync(request, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var userId = User.UserId();
        if (userId is null)
        {
            return Challenge();
        }

        var existing = id is null ? null : await prayers.GetAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = "That prayer request no longer exists.";
            return RedirectToPage("Index");
        }

        if (existing is not null)
        {
            if (!PrayerRules.CanEdit(existing.SubmittedByUserId, userId))
            {
                return Forbid();
            }

            Id = existing.Id;
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        if (existing is null)
        {
            var request = new PrayerRequest
            {
                RequestId = RequestId,
                SubmittedByUserId = userId,
                SubmittedByName = User.DisplayName(),
            };
            Input.IsAnswered = false;
            Input.ApplyTo(request);
            var created = await prayers.CreateAsync(request, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError(string.Empty, created.Error!);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted
                ? "Your prayer request was already shared."
                : request.Audience == PrayerAudience.PastorOnly
                    ? "Your prayer request was sent to the pastor. Only the pastor and you can see it."
                    : "Your prayer request was shared with the church family.";
            return RedirectToPage("Index", new { @for = request.Audience == PrayerAudience.PastorOnly ? "pastor" : null });
        }

        var outcome = await prayers.UpdateAsync(existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = "Your prayer request was saved.";
            return RedirectToPage("Index", new { @for = Input.Audience == PrayerAudience.PastorOnly ? "pastor" : null });
        }

        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current), conflict, zone));
            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    private void Show(PrayerRequest request)
    {
        Id = request.Id;
        RowVersion = Convert.ToBase64String(request.RowVersion);
    }

    private async Task LoadZoneAsync(CancellationToken cancellationToken) =>
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);

    private async Task TrackAsync(PrayerRequest? request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel()));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(PrayerRequest), request.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(request)).WithLastChanges(changes, zone));
    }
}
