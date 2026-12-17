using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.RegularExpressions;
using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Finance.Pages.Accounts;

public partial class EditModel(FinanceSetupService setup, SiteSettingsService settings, AuditService audit) : PageModel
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
        [Required, StringLength(80), Display(Name = "Account name")]
        public string Name { get; set; } = "";

        [Range(0, 9999), Display(Name = "Position (lower shows first)")]
        public int SortOrder { get; set; }

        [Display(Name = "Enter a balance for this account each month")]
        public bool IsActive { get; set; } = true;

        public static InputModel From(FinanceAccount a) => new() { Name = a.Name, SortOrder = a.SortOrder, IsActive = a.IsActive };

        public void ApplyTo(FinanceAccount a)
        {
            a.Name = string.Join(' ', Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            a.SortOrder = SortOrder;
            a.IsActive = IsActive;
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

        var account = await setup.GetAccountAsync(id.Value, cancellationToken);
        if (account is null)
        {
            return NotFound();
        }

        Id = account.Id;
        RowVersion = Convert.ToBase64String(account.RowVersion);
        Input = InputModel.From(account);
        await TrackAsync(account, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadZoneAsync(cancellationToken);
        var existing = id is null ? null : await setup.GetAccountAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        Id = existing?.Id;
        if (LongNumber().IsMatch(Input.Name))
        {
            ModelState.AddModelError("Input.Name", "That looks like an account number. Use a plain name instead, such as \"Operating checking\".");
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        if (existing is null)
        {
            var account = new FinanceAccount { RequestId = RequestId };
            Input.ApplyTo(account);
            var created = await setup.CreateAccountAsync(account, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError("Input.Name", created.Error!);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted ? "That account was already added." : $"\"{account.Name}\" was added.";
            return RedirectToPage("Index");
        }

        var outcome = await setup.UpdateAccountAsync(existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = $"\"{Input.Name.Trim()}\" was saved.";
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
        var outcome = await setup.DeleteAccountAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this account while you were looking at it.";
            return RedirectToPage(new { id });
        }

        if (!outcome.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The account was deleted.";
        return RedirectToPage("Index");
    }

    /// <summary>Five or more digits in a row (ignoring spaces and dashes) look like an account number.</summary>
    [GeneratedRegex(@"\d[\d\s-]{3,}\d")]
    private static partial Regex LongNumber();

    private async Task LoadZoneAsync(CancellationToken cancellationToken) =>
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);

    private async Task TrackAsync(FinanceAccount? account, CancellationToken cancellationToken)
    {
        if (account is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel()));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(FinanceAccount), account.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(account)).WithLastChanges(changes, zone));
    }
}
