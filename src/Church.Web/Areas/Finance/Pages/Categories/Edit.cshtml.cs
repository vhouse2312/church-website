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

namespace Church.Web.Areas.Finance.Pages.Categories;

public class EditModel(FinanceSetupService setup, SiteSettingsService settings, AuditService audit) : PageModel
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

    public IReadOnlyList<SelectListItem> GroupOptions { get; private set; } = [];

    public sealed class InputModel
    {
        [Required, StringLength(80), Display(Name = "Name")]
        public string Name { get; set; } = "";

        [Display(Name = "Group (optional)")]
        public int? ParentId { get; set; }

        [Display(Name = "Income or expense")]
        public FinanceKind Kind { get; set; } = FinanceKind.Expense;

        [Range(0, 9999), Display(Name = "Position (lower shows first)")]
        public int SortOrder { get; set; }

        [Display(Name = "Use this line on new months")]
        public bool IsActive { get; set; } = true;

        public static InputModel From(FinanceCategory c) => new()
        {
            Name = c.Name,
            ParentId = c.ParentId,
            Kind = c.Kind,
            SortOrder = c.SortOrder,
            IsActive = c.IsActive,
        };

        public void ApplyTo(FinanceCategory c)
        {
            c.Name = string.Join(' ', Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            c.ParentId = ParentId;
            c.Kind = Enum.IsDefined(Kind) ? Kind : FinanceKind.Expense;
            c.SortOrder = SortOrder;
            c.IsActive = IsActive;
        }
    }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadAsync(id, cancellationToken);
        if (id is null)
        {
            RequestId = Guid.NewGuid();
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var category = await setup.GetCategoryAsync(id.Value, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        Id = category.Id;
        RowVersion = Convert.ToBase64String(category.RowVersion);
        Input = InputModel.From(category);
        await TrackAsync(category, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadAsync(id, cancellationToken);
        var existing = id is null ? null : await setup.GetCategoryAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        Id = existing?.Id;
        if (await setup.CheckParentAsync(Id, Input.ParentId, cancellationToken) is { } parentError)
        {
            ModelState.AddModelError("Input.ParentId", parentError);
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        if (existing is null)
        {
            var category = new FinanceCategory { RequestId = RequestId };
            Input.ApplyTo(category);
            var created = await setup.CreateCategoryAsync(category, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError("Input.Name", created.Error!);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted ? "That category was already added." : $"\"{category.Name}\" was added.";
            return RedirectToPage("Index");
        }

        var outcome = await setup.UpdateCategoryAsync(existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, cancellationToken);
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
        var outcome = await setup.DeleteCategoryAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this category while you were looking at it.";
            return RedirectToPage(new { id });
        }

        if (!outcome.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The category was deleted.";
        return RedirectToPage("Index");
    }

    private async Task LoadAsync(int? id, CancellationToken cancellationToken)
    {
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        var groups = (await setup.CategoriesAsync(cancellationToken)).Where(c => c.ParentId is null && c.Id != id);
        GroupOptions =
        [
            new SelectListItem("None — a top-level line", ""),
            .. groups.Select(g => new SelectListItem($"{g.Name} ({(g.Kind == FinanceKind.Income ? "income" : "expense")})", g.Id.ToString(CultureInfo.InvariantCulture))),
        ];
    }

    private async Task TrackAsync(FinanceCategory? category, CancellationToken cancellationToken)
    {
        if (category is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel()));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(FinanceCategory), category.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(category)).WithLastChanges(changes, zone));
    }
}
