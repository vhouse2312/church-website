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

namespace Church.Web.Areas.Site.Pages.History;

public class MilestoneModel(HistoryService history, SiteSettingsService settings, AuditService audit, TimeProvider clock) : PageModel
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
        [Required(ErrorMessage = "Enter the year."), Display(Name = "Year")]
        public int? Year { get; set; }

        [Required, StringLength(120), Display(Name = "What happened")]
        public string Title { get; set; } = "";

        [StringLength(2000), Display(Name = "More about it (optional)")]
        public string? Details { get; set; }

        public static InputModel From(HistoryMilestone m) => new() { Year = m.Year, Title = m.Title, Details = m.Details };

        public void ApplyTo(HistoryMilestone m)
        {
            m.Year = Year ?? 0;
            m.Title = Title.Trim();
            m.Details = string.IsNullOrWhiteSpace(Details) ? null : Details.ReplaceLineEndings("\n").Trim();
        }
    }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        if (id is null)
        {
            RequestId = Guid.NewGuid();
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var milestone = await history.GetMilestoneAsync(id.Value, cancellationToken);
        if (milestone is null)
        {
            return NotFound();
        }

        Id = milestone.Id;
        RowVersion = Convert.ToBase64String(milestone.RowVersion);
        Input = InputModel.From(milestone);
        await TrackAsync(milestone, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var existing = id is null ? null : await history.GetMilestoneAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        Id = existing?.Id;
        var thisYear = ChurchTime.Today(clock, zone).Year;
        if (Input.Year is int year && !ChurchHistory.IsValidYear(year, thisYear))
        {
            ModelState.AddModelError("Input.Year", $"Enter a year from {ChurchHistory.EarliestYear} to {thisYear}.");
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        if (existing is null)
        {
            var milestone = new HistoryMilestone { RequestId = RequestId };
            Input.ApplyTo(milestone);
            var created = await history.CreateMilestoneAsync(milestone, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError(string.Empty, created.Error!);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted ? "That event was already added." : $"{milestone.Year}: \"{milestone.Title}\" was added.";
            return RedirectToPage("Index");
        }

        var outcome = await history.UpdateMilestoneAsync(existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = "The event was saved.";
            return RedirectToPage("Index");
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

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await history.DeleteMilestoneAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this event while you were looking at it.";
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The event was deleted.";
        return RedirectToPage("Index");
    }

    private async Task LoadZoneAsync(CancellationToken cancellationToken) =>
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);

    private async Task TrackAsync(HistoryMilestone? milestone, CancellationToken cancellationToken)
    {
        if (milestone is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel()));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(HistoryMilestone), milestone.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(milestone)).WithLastChanges(changes, zone));
    }
}
