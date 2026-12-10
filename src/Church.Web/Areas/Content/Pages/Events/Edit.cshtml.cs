using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Content.Pages.Events;

[RequestSizeLimit(12 * 1024 * 1024)]
public class EditModel(
    ContentStore store,
    EventQueries events,
    SiteSettingsService settings,
    AuditService audit,
    TimeProvider clock) : PageModel
{
    private static readonly Dictionary<string, string[]> FieldMap = new()
    {
        [nameof(ChurchEvent.StartUtc)] = [nameof(InputModel.Date), nameof(InputModel.StartTime)],
        [nameof(ChurchEvent.DurationMinutes)] = [nameof(InputModel.EndTime), nameof(InputModel.Days)],
    };

    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; } // empty for new items

    [BindProperty]
    public Guid RequestId { get; set; }

    [BindProperty]
    public IFormFile? Upload { get; set; }

    [BindProperty]
    public bool RemoveImage { get; set; }

    public int? Id { get; private set; }

    public string? ImageKey { get; private set; }

    public bool IsNew => Id is null;

    public sealed class InputModel
    {
        [Required, StringLength(150)]
        public string Title { get; set; } = "";

        [StringLength(4000)]
        public string? Description { get; set; }

        [StringLength(200), Display(Name = "Where")]
        public string? Location { get; set; }

        [Required, Display(Name = "Date (first date, if it repeats)")]
        public DateOnly Date { get; set; }

        [Display(Name = "All day")]
        public bool AllDay { get; set; }

        [Display(Name = "Starts")]
        public TimeOnly? StartTime { get; set; }

        [Display(Name = "Ends")]
        public TimeOnly? EndTime { get; set; }

        [Range(1, 14), Display(Name = "Number of days")]
        public int Days { get; set; } = 1;

        [Display(Name = "Repeats")]
        public EventRecurrence Recurrence { get; set; }

        [Display(Name = "Repeat until (optional)")]
        public DateOnly? RepeatUntil { get; set; }

        [Display(Name = "Who can see it")]
        public ContentVisibility Visibility { get; set; }

        [StringLength(200), Display(Name = "Picture description (alt text)")]
        public string? ImageAlt { get; set; }

        public static InputModel From(ChurchEvent e, TimeZoneInfo zone)
        {
            var start = ChurchTime.ToLocal(e.StartUtc, zone);
            return new InputModel
            {
                Title = e.Title,
                Description = e.Description,
                Location = e.Location,
                Date = DateOnly.FromDateTime(start),
                AllDay = e.AllDay,
                StartTime = e.AllDay ? null : TimeOnly.FromDateTime(start),
                EndTime = e.AllDay ? null : TimeOnly.FromDateTime(start.AddMinutes(e.DurationMinutes)),
                Days = e.AllDay ? Math.Max(1, e.DurationMinutes / 1440) : 1,
                Recurrence = e.Recurrence,
                RepeatUntil = e.RepeatUntil,
                Visibility = e.Visibility,
                ImageAlt = e.ImageAlt,
            };
        }

        public void ApplyTo(ChurchEvent e, TimeZoneInfo zone)
        {
            e.Title = Title.Trim();
            e.Description = Clean(Description?.ReplaceLineEndings("\n"));
            e.Location = Clean(Location);
            e.AllDay = AllDay;
            if (AllDay)
            {
                e.StartUtc = ChurchTime.ToUtc(Date.ToDateTime(TimeOnly.MinValue), zone);
                e.DurationMinutes = Days * 1440;
            }
            else
            {
                var start = Date.ToDateTime(StartTime ?? TimeOnly.MinValue);
                e.StartUtc = ChurchTime.ToUtc(start, zone);
                e.DurationMinutes = (int)((EndTime ?? TimeOnly.MinValue) - (StartTime ?? TimeOnly.MinValue)).TotalMinutes;
            }

            e.Recurrence = Recurrence;
            e.RepeatUntil = Recurrence == EventRecurrence.None ? null : RepeatUntil;
            e.Visibility = Visibility;
            e.ImageAlt = Clean(ImageAlt);
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public async Task<IActionResult> OnGetAsync(int? id, string? date, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        if (id is null)
        {
            Input = new InputModel
            {
                Date = ContentPages.ParseDate(date) ?? ChurchTime.Today(clock, zone),
                StartTime = new TimeOnly(18, 0),
                EndTime = new TimeOnly(19, 0),
            };
            RequestId = Guid.NewGuid();
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var ev = await events.GetAsync(id.Value, cancellationToken);
        if (ev is null)
        {
            return NotFound();
        }

        Show(ev);
        Input = InputModel.From(ev, zone);
        RowVersion = Convert.ToBase64String(ev.RowVersion);
        await TrackAsync(ev, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var existing = id is null ? null : await events.GetAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        if (existing is not null)
        {
            Show(existing);
        }

        Validate();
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
            var ev = new ChurchEvent { RequestId = RequestId };
            Input.ApplyTo(ev, zone);
            var created = await store.CreateAsync(ev, image, null, cancellationToken);
            TempData["StatusMessage"] = created.AlreadyExisted ? "That event was already saved." : $"\"{ev.Title}\" was saved.";
            return RedirectToPage("Index");
        }

        var outcome = await store.UpdateAsync<ChurchEvent>(
            existing.Id, ContentPages.DecodeRowVersion(RowVersion), e => Input.ApplyTo(e, zone), image, null, cancellationToken);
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
        var outcome = await store.DeleteAsync<ChurchEvent>(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this event while you were looking at it. Check it and try again.";
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The event was deleted.";
        return RedirectToPage("Index");
    }

    private void Validate()
    {
        if (!Input.AllDay)
        {
            if (Input.StartTime is null)
            {
                ModelState.AddModelError("Input.StartTime", "Enter a start time, or choose All day.");
            }

            if (Input.EndTime is null)
            {
                ModelState.AddModelError("Input.EndTime", "Enter an end time, or choose All day.");
            }
            else if (Input.StartTime is { } start && Input.EndTime <= start)
            {
                ModelState.AddModelError("Input.EndTime", "The end time must be after the start time.");
            }
        }

        if (Input.Recurrence != EventRecurrence.None && Input.RepeatUntil is { } until && until < Input.Date)
        {
            ModelState.AddModelError("Input.RepeatUntil", "\"Repeat until\" can't be before the first date.");
        }
    }

    private void Show(ChurchEvent ev)
    {
        Id = ev.Id;
        ImageKey = ev.ImageKey;
    }

    private async Task LoadZoneAsync(CancellationToken cancellationToken) =>
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);

    private async Task TrackAsync(ChurchEvent? ev, CancellationToken cancellationToken)
    {
        if (ev is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel { Date = Input.Date, StartTime = new TimeOnly(18, 0), EndTime = new TimeOnly(19, 0) }));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(ChurchEvent), ev.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(ev, zone)).WithLastChanges(changes, zone, fieldMap: FieldMap));
    }
}
