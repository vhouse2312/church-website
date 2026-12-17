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
using AttendanceRules = Church.Core.Content.Attendance;

namespace Church.Web.Areas.Attendance.Pages;

public class EditModel(AttendanceService attendance, SiteSettingsService settings, AuditService audit, TimeProvider clock) : PageModel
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

    /// <summary>Set when a create clashes with a record already entered, to link to it.</summary>
    public int? ExistingId { get; private set; }

    public IReadOnlyList<SelectListItem> ServiceOptions { get; private set; } = [];

    public sealed class InputModel : IValidatableObject
    {
        [Required, Display(Name = "Date")]
        public DateOnly ServiceDate { get; set; }

        [Required(ErrorMessage = "Choose the service."), StringLength(AttendanceRules.MaxServiceNameLength), Display(Name = "Service")]
        public string ServiceName { get; set; } = "";

        [Required(ErrorMessage = "Enter how many people were there."), Range(0, 100000), Display(Name = "Attendance (everyone present)")]
        public int? Count { get; set; }

        [Range(0, 100000), Display(Name = "First-time visitors (optional)")]
        public int? Visitors { get; set; }

        [StringLength(200), Display(Name = "Note (optional)")]
        public string? Note { get; set; }

        public static InputModel From(AttendanceRecord r) => new()
        {
            ServiceDate = r.ServiceDate,
            ServiceName = r.ServiceName,
            Count = r.Count,
            Visitors = r.Visitors,
            Note = r.Note,
        };

        public void ApplyTo(AttendanceRecord r)
        {
            r.ServiceDate = ServiceDate;
            r.ServiceName = ServiceName.Trim();
            r.Count = Count ?? 0;
            r.Visitors = Visitors;
            r.Note = string.IsNullOrWhiteSpace(Note) ? null : Note.Trim();
        }

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (Visitors is int visitors && Count is int count && visitors > count)
            {
                yield return new ValidationResult("Visitors are part of the attendance, so there can't be more visitors than people present.", [nameof(Visitors)]);
            }
        }
    }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        var services = await LoadAsync(cancellationToken);
        if (id is null)
        {
            Input = new InputModel
            {
                ServiceDate = AttendanceRules.MostRecentSunday(ChurchTime.Today(clock, zone)),
                ServiceName = services[0],
            };
            RequestId = Guid.NewGuid();
            SetOptions(services, null);
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var record = await attendance.GetForEditAsync(id.Value, cancellationToken);
        if (record is null)
        {
            return NotFound();
        }

        Id = record.Id;
        RowVersion = Convert.ToBase64String(record.RowVersion);
        Input = InputModel.From(record);
        SetOptions(services, record.ServiceName);
        await TrackAsync(record, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        var services = await LoadAsync(cancellationToken);
        var existing = id is null ? null : await attendance.GetForEditAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        Id = existing?.Id;
        SetOptions(services, existing?.ServiceName);
        var allowed = services.Append(existing?.ServiceName).OfType<string>();
        if (!string.IsNullOrWhiteSpace(Input.ServiceName) && !allowed.Contains(Input.ServiceName.Trim(), StringComparer.Ordinal))
        {
            ModelState.AddModelError("Input.ServiceName", "Choose one of the services in the list.");
        }

        if (Input.ServiceDate > ChurchTime.Today(clock, zone))
        {
            ModelState.AddModelError("Input.ServiceDate", "Attendance can't be entered for a date that hasn't happened yet.");
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        if (existing is null)
        {
            var record = new AttendanceRecord { RequestId = RequestId };
            Input.ApplyTo(record);
            var created = await attendance.CreateAsync(record, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError("Input.ServiceName", created.Error!);
                ExistingId = await attendance.FindAsync(record.ServiceDate, record.ServiceName, cancellationToken);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted
                ? "That attendance was already saved."
                : $"Saved: {record.ServiceName}, {ChurchTime.FormatLongDate(record.ServiceDate)} — {record.Count.ToString("N0", CultureInfo.InvariantCulture)}.";
            return RedirectToPage("Index");
        }

        var outcome = await attendance.UpdateAsync(existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = "The attendance was saved.";
            return RedirectToPage("Index");
        }

        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current), conflict, zone));
            return Page();
        }

        if (outcome.Errors.Count > 0 && outcome.Errors[0] != ContentStore.DeletedMessage)
        {
            ModelState.AddModelError("Input.ServiceName", outcome.Errors[0]);
            ExistingId = await attendance.FindAsync(Input.ServiceDate, Input.ServiceName.Trim(), cancellationToken);
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await attendance.DeleteAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this count while you were looking at it. Check it and try again.";
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The attendance entry was deleted.";
        return RedirectToPage("Index");
    }

    private async Task<IReadOnlyList<string>> LoadAsync(CancellationToken cancellationToken)
    {
        var site = await settings.GetAsync(cancellationToken);
        zone = ChurchTime.Resolve(site.TimeZoneId);
        return AttendanceRules.Services(site.AttendanceServices);
    }

    /// <summary>The services from Site settings, plus the record's own service if it was renamed or removed since.</summary>
    private void SetOptions(IReadOnlyList<string> services, string? current)
    {
        var names = current is null || services.Contains(current, StringComparer.Ordinal) ? services : [.. services, current];
        ServiceOptions = names.Select(n => new SelectListItem(n, n)).ToList();
    }

    private async Task TrackAsync(AttendanceRecord? record, CancellationToken cancellationToken)
    {
        if (record is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel { ServiceDate = Input.ServiceDate, ServiceName = Input.ServiceName }));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(AttendanceRecord), record.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(record)).WithLastChanges(changes, zone));
    }
}
