using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.Scripture;

public class EditModel(
    ContentStore store,
    ScriptureQueries scripture,
    SiteSettingsService settings,
    AuditService audit,
    TimeProvider clock) : PageModel
{
    private const string DuplicateDate = "A verse is already scheduled for that date. Pick another date or edit that verse.";

    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; } // empty for new items

    [BindProperty]
    public Guid RequestId { get; set; }

    public int? Id { get; private set; }

    public bool IsNew => Id is null;

    public ScriptureMode Mode { get; private set; }

    public sealed class InputModel
    {
        [Required, Display(Name = "Show starting")]
        public DateOnly StartDate { get; set; }

        [Required, StringLength(100), Display(Name = "Reference")]
        public string Reference { get; set; } = "";

        [Required, StringLength(1500), Display(Name = "Verse text (King James Version)")]
        public string Text { get; set; } = "";

        public static InputModel From(ScriptureVerse v) => new() { StartDate = v.StartDate, Reference = v.Reference, Text = v.Text };

        public void ApplyTo(ScriptureVerse v)
        {
            v.StartDate = StartDate;
            v.Reference = Reference.Trim();
            v.Text = Text.ReplaceLineEndings(" ").Trim();
        }
    }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        if (id is null)
        {
            var today = ChurchTime.Today(clock, zone);
            Input = new InputModel { StartDate = Mode == ScriptureMode.Weekly ? today.AddDays(7 - (int)today.DayOfWeek) : today.AddDays(1) };
            RequestId = Guid.NewGuid();
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var verse = await scripture.GetAsync(id.Value, cancellationToken);
        if (verse is null)
        {
            return NotFound();
        }

        Id = verse.Id;
        Input = InputModel.From(verse);
        RowVersion = Convert.ToBase64String(verse.RowVersion);
        await TrackAsync(verse, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        var existing = id is null ? null : await scripture.GetAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        Id = existing?.Id;
        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        if (existing is null)
        {
            var verse = new ScriptureVerse { RequestId = RequestId };
            Input.ApplyTo(verse);
            var created = await store.CreateAsync(verse, ImageChange.Keep, DuplicateDate, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError("Input.StartDate", created.Error!);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted ? "That verse was already saved." : $"{verse.Reference} was scheduled.";
            return RedirectToPage("Index");
        }

        var outcome = await store.UpdateAsync<ScriptureVerse>(
            existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, ImageChange.Keep, DuplicateDate, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = $"{Input.Reference.Trim()} was saved.";
            return RedirectToPage("Index");
        }

        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current), conflict, zone));
            return Page();
        }

        if (outcome.Errors.Contains(DuplicateDate))
        {
            ModelState.AddModelError("Input.StartDate", DuplicateDate);
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await store.DeleteAsync<ScriptureVerse>(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this verse while you were looking at it. Check it and try again.";
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The verse was removed from the schedule.";
        return RedirectToPage("Index");
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var site = await settings.GetAsync(cancellationToken);
        zone = ChurchTime.Resolve(site.TimeZoneId);
        Mode = site.ScriptureMode;
    }

    private async Task TrackAsync(ScriptureVerse? verse, CancellationToken cancellationToken)
    {
        if (verse is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel { StartDate = Input.StartDate }));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(ScriptureVerse), verse.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(verse)).WithLastChanges(changes, zone));
    }
}
