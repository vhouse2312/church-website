using Church.Core;
using Church.Core.Entities;
using Church.Core.Security;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Admin.Pages.Users;

public class EditModel(UserAdminService admin, AuditService audit, SiteSettingsService settings) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string Id { get; set; } = "";

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string RowVersion { get; set; } = "";

    public UserRolesDetail Detail { get; private set; } = default!;

    public IReadOnlySet<string> Editable { get; private set; } = new HashSet<string>();

    public bool IsSelf { get; private set; }

    public sealed class InputModel
    {
        public List<RoleChoice> Roles { get; set; } = [];

        public static InputModel From(IReadOnlyCollection<string> roles) => new()
        {
            Roles = Core.Security.Roles.All.Select(r => new RoleChoice { Name = r, Selected = roles.Contains(r) }).ToList(),
        };
    }

    public sealed class RoleChoice
    {
        public string Name { get; set; } = "";

        public bool Selected { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!await LoadAsync(cancellationToken))
        {
            return NotFound();
        }

        Input = InputModel.From(Detail.Roles);
        RowVersion = Convert.ToBase64String(Detail.RowVersion);
        await TrackAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!await LoadAsync(cancellationToken))
        {
            return NotFound();
        }

        // Roles the actor can't edit keep their stored value (disabled checkboxes aren't posted).
        var posted = Input.Roles.Where(r => r.Selected).Select(r => r.Name).ToHashSet(StringComparer.Ordinal);
        var proposed = Roles.All
            .Where(r => Editable.Contains(r) ? posted.Contains(r) : Detail.Roles.Contains(r))
            .ToList();

        var outcome = await admin.ChangeRolesAsync(User.UserId()!, Id, proposed, Decode(RowVersion), cancellationToken);
        if (outcome is { IsConflict: true, Current: { } current, Conflict: { } conflict })
        {
            Detail = current;
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current.Roles), conflict, zone));
            return Page();
        }

        if (!outcome.Succeeded)
        {
            foreach (var error in outcome.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            await TrackAsync(cancellationToken);
            return Page();
        }

        TempData["StatusMessage"] = $"Roles for {Detail.FullName} were saved.";
        return RedirectToPage(new { Id });
    }

    public async Task<IActionResult> OnPostRemovePhotoAsync(CancellationToken cancellationToken)
    {
        if (await admin.RemovePhotoAsync(Id, cancellationToken))
        {
            TempData["StatusMessage"] = "The photo was removed.";
        }

        return RedirectToPage(new { Id });
    }

    private async Task<bool> LoadAsync(CancellationToken cancellationToken)
    {
        var detail = await admin.GetAsync(Id, cancellationToken);
        if (detail is null)
        {
            return false;
        }

        Detail = detail;
        var actorId = User.UserId()!;
        IsSelf = actorId == Id;
        Editable = IsSelf
            ? new HashSet<string>()
            : RoleGrantPolicy.EditableRoles(await admin.RolesOfAsync(actorId, cancellationToken), detail.Roles);
        return true;
    }

    private async Task TrackAsync(CancellationToken cancellationToken)
    {
        var data = FieldTrackingData.From(InputModel.From(Detail.Roles));
        var changes = await audit.LastChangesAsync(nameof(ApplicationUser), Id, cancellationToken);
        if (changes.TryGetValue(UserAdminService.RolesField, out var last))
        {
            var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
            var text = $"{ChurchTime.Format(last.UtcTime, zone)} by {last.UserName ?? "unknown"}";
            for (var i = 0; i < Roles.All.Count; i++)
            {
                data.LastChanges[$"Input.Roles[{i}].Selected"] = text;
            }
        }

        ViewData.SetFieldTracking(data);
    }

    private static byte[] Decode(string value)
    {
        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            return [];
        }
    }
}
