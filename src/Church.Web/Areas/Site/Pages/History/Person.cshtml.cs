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

public class PersonModel(HistoryService history, SiteSettingsService settings, AuditService audit) : PageModel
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
        [Required, StringLength(120), Display(Name = "Name")]
        public string Name { get; set; } = "";

        [Display(Name = "List")]
        public HistoryGroup Group { get; set; }

        [StringLength(120), Display(Name = "Role (optional)")]
        public string? Role { get; set; }

        [StringLength(40), Display(Name = "Years (optional)")]
        public string? Years { get; set; }

        [StringLength(2000), Display(Name = "About them (optional)")]
        public string? Bio { get; set; }

        [Range(0, 9999), Display(Name = "Position in the list (lower shows first)")]
        public int SortOrder { get; set; }

        public static InputModel From(HistoryPerson p) => new() { Name = p.Name, Group = p.Group, Role = p.Role, Years = p.Years, Bio = p.Bio, SortOrder = p.SortOrder };

        public void ApplyTo(HistoryPerson p)
        {
            p.Name = string.Join(' ', Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            p.Group = Group;
            p.Role = Clean(Role);
            p.Years = Clean(Years);
            p.Bio = string.IsNullOrWhiteSpace(Bio) ? null : Bio.ReplaceLineEndings("\n").Trim();
            p.SortOrder = SortOrder;
        }

        private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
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

        var person = await history.GetPersonAsync(id.Value, cancellationToken);
        if (person is null)
        {
            return NotFound();
        }

        Id = person.Id;
        RowVersion = Convert.ToBase64String(person.RowVersion);
        Input = InputModel.From(person);
        await TrackAsync(person, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var existing = id is null ? null : await history.GetPersonAsync(id.Value, cancellationToken);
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
            var person = new HistoryPerson { RequestId = RequestId };
            Input.ApplyTo(person);
            var created = await history.CreatePersonAsync(person, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError("Input.Name", created.Error!);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted ? "That person was already added." : $"{person.Name} was added.";
            return RedirectToPage("Index");
        }

        var outcome = await history.UpdatePersonAsync(existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = "The entry was saved.";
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
            ModelState.AddModelError("Input.Name", outcome.Errors[0]);
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await history.DeletePersonAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this entry while you were looking at it.";
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The entry was deleted.";
        return RedirectToPage("Index");
    }

    private async Task LoadZoneAsync(CancellationToken cancellationToken) =>
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);

    private async Task TrackAsync(HistoryPerson? person, CancellationToken cancellationToken)
    {
        if (person is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel()));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(HistoryPerson), person.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(person)).WithLastChanges(changes, zone));
    }
}
