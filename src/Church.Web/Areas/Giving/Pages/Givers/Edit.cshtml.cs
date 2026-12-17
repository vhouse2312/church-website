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

namespace Church.Web.Areas.Giving.Pages.Givers;

public class EditModel(GivingService giving, SiteSettingsService settings, AuditService audit) : PageModel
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

    /// <summary>Totals by year, newest first (existing givers).</summary>
    public IReadOnlyList<(int Year, decimal Total)> Years { get; private set; } = [];

    public sealed class InputModel
    {
        [Required, StringLength(120), Display(Name = "Name (as it should appear on statements)")]
        public string Name { get; set; } = "";

        [StringLength(20), RegularExpression(@"^\s*#?[A-Za-z0-9-]+\s*$", ErrorMessage = "Use letters, numbers or dashes."), Display(Name = "Envelope number (optional)")]
        public string? EnvelopeNumber { get; set; }

        [StringLength(200), Display(Name = "Street address")]
        public string? AddressLine1 { get; set; }

        [StringLength(200), Display(Name = "Address line 2")]
        public string? AddressLine2 { get; set; }

        [StringLength(100), Display(Name = "City")]
        public string? City { get; set; }

        [StringLength(50), Display(Name = "State")]
        public string? State { get; set; }

        [StringLength(20), Display(Name = "ZIP code")]
        public string? PostalCode { get; set; }

        [StringLength(256), EmailAddress, Display(Name = "Email (optional)")]
        public string? Email { get; set; }

        [StringLength(300), Display(Name = "Note (only the giving team sees it)")]
        public string? Note { get; set; }

        [Display(Name = "Show in the gift form")]
        public bool IsActive { get; set; } = true;

        public static InputModel From(Giver g) => new()
        {
            Name = g.Name,
            EnvelopeNumber = g.EnvelopeNumber,
            AddressLine1 = g.AddressLine1,
            AddressLine2 = g.AddressLine2,
            City = g.City,
            State = g.State,
            PostalCode = g.PostalCode,
            Email = g.Email,
            Note = g.Note,
            IsActive = g.IsActive,
        };

        public void ApplyTo(Giver g)
        {
            g.Name = string.Join(' ', Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            g.EnvelopeNumber = GivingRules.Clean(EnvelopeNumber)?.TrimStart('#');
            g.AddressLine1 = GivingRules.Clean(AddressLine1);
            g.AddressLine2 = GivingRules.Clean(AddressLine2);
            g.City = GivingRules.Clean(City);
            g.State = GivingRules.Clean(State);
            g.PostalCode = GivingRules.Clean(PostalCode);
            g.Email = GivingRules.Clean(Email);
            g.Note = GivingRules.Clean(Note);
            g.IsActive = IsActive;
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

        var giver = await giving.GetGiverAsync(id.Value, cancellationToken);
        if (giver is null)
        {
            return NotFound();
        }

        Id = giver.Id;
        RowVersion = Convert.ToBase64String(giver.RowVersion);
        Input = InputModel.From(giver);
        await LoadYearsAsync(giver.Id, cancellationToken);
        await TrackAsync(giver, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var existing = id is null ? null : await giving.GetGiverAsync(id.Value, cancellationToken);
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
            var giver = new Giver { RequestId = RequestId };
            Input.ApplyTo(giver);
            var created = await giving.CreateGiverAsync(giver, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError("Input.EnvelopeNumber", created.Error!);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted ? "That giver was already added." : $"{giver.Name} was added.";
            return RedirectToPage("Index");
        }

        var outcome = await giving.UpdateGiverAsync(existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = $"{Input.Name.Trim()} was saved.";
            return RedirectToPage("Index");
        }

        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            await LoadYearsAsync(existing.Id, cancellationToken);
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current), conflict, zone));
            return Page();
        }

        if (outcome.Errors.Count > 0 && outcome.Errors[0] != ContentStore.DeletedMessage)
        {
            ModelState.AddModelError("Input.EnvelopeNumber", outcome.Errors[0]);
            await LoadYearsAsync(existing.Id, cancellationToken);
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await giving.DeleteGiverAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this giver while you were looking at it.";
            return RedirectToPage(new { id });
        }

        if (!outcome.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The giver was deleted.";
        return RedirectToPage("Index");
    }

    private async Task LoadYearsAsync(int giverId, CancellationToken cancellationToken) =>
        Years = await giving.GiverYearsAsync(giverId, cancellationToken);

    private async Task LoadZoneAsync(CancellationToken cancellationToken) =>
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);

    private async Task TrackAsync(Giver? giver, CancellationToken cancellationToken)
    {
        if (giver is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel()));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(Giver), giver.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(giver)).WithLastChanges(changes, zone));
    }
}
