using System.ComponentModel.DataAnnotations;
using Church.Core;
using Church.Core.Entities;
using Church.Core.Imaging;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.Account.Manage;

[RequestFormLimits(MultipartBodyLengthLimit = 6 * 1024 * 1024)]
[RequestSizeLimit(6 * 1024 * 1024)]
public class IndexModel(
    ProfileService profiles,
    AuditService audit,
    SiteSettingsService settings,
    UserManager<ApplicationUser> userManager,
    SignInManager<ApplicationUser> signInManager) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string RowVersion { get; set; } = "";

    public ProfileDetail Profile { get; private set; } = default!;

    public sealed class InputModel
    {
        [Required, StringLength(50), Display(Name = "First name")]
        public string FirstName { get; set; } = "";

        [Required, StringLength(50), Display(Name = "Last name")]
        public string LastName { get; set; } = "";

        [Phone, StringLength(30), Display(Name = "Phone")]
        public string? PhoneNumber { get; set; }

        [Display(Name = "List me in the members' directory")]
        public bool ListInDirectory { get; set; }

        [Display(Name = "Show my phone number")]
        public bool DirectoryShowPhone { get; set; }

        [Display(Name = "Show my email address")]
        public bool DirectoryShowEmail { get; set; }

        public static InputModel From(ProfileDetail p) => new()
        {
            FirstName = p.FirstName,
            LastName = p.LastName,
            PhoneNumber = p.PhoneNumber,
            ListInDirectory = p.ListInDirectory,
            DirectoryShowPhone = p.DirectoryShowPhone,
            DirectoryShowEmail = p.DirectoryShowEmail,
        };
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (!await LoadAsync(cancellationToken))
        {
            return NotFound();
        }

        Input = InputModel.From(Profile);
        RowVersion = Convert.ToBase64String(Profile.RowVersion);
        await TrackAsync(InputModel.From(Profile), cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!await LoadAsync(cancellationToken))
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(InputModel.From(Profile), cancellationToken);
            return Page();
        }

        var outcome = await profiles.UpdateAsync(
            Profile.Id,
            new ProfileChanges(
                Input.FirstName, Input.LastName, Input.PhoneNumber, Input.ListInDirectory, Input.DirectoryShowPhone, Input.DirectoryShowEmail),
            FromBase64(RowVersion),
            cancellationToken);

        if (outcome is { IsConflict: true, Current: { } current, Conflict: { } conflict })
        {
            Profile = current;
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current), conflict, zone));
            return Page();
        }

        if (!outcome.Succeeded)
        {
            outcome.Errors.ToList().ForEach(e => ModelState.AddModelError(string.Empty, e));
            await TrackAsync(InputModel.From(Profile), cancellationToken);
            return Page();
        }

        var user = await userManager.GetUserAsync(User);
        if (user is not null)
        {
            await signInManager.RefreshSignInAsync(user);
        }

        TempData["StatusMessage"] = "Your profile was saved.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostPhotoAsync(IFormFile? photo, CancellationToken cancellationToken)
    {
        var userId = User.UserId();
        if (userId is null)
        {
            return Challenge();
        }

        if (photo is null || photo.Length == 0)
        {
            TempData["ErrorMessage"] = "Choose a photo to upload.";
            return RedirectToPage();
        }

        if (photo.Length > ProfilePhotoProcessor.MaxBytes)
        {
            TempData["ErrorMessage"] = "The photo must be 5 MB or smaller.";
            return RedirectToPage();
        }

        await using var stream = photo.OpenReadStream();
        var result = await ProfilePhotoProcessor.ProcessAsync(stream, cancellationToken);
        if (result.Photo is null)
        {
            TempData["ErrorMessage"] = result.Error;
            return RedirectToPage();
        }

        await profiles.SetPhotoAsync(userId, result.Photo, cancellationToken);
        TempData["StatusMessage"] = "Your photo was updated.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRemovePhotoAsync(CancellationToken cancellationToken)
    {
        var userId = User.UserId();
        if (userId is null)
        {
            return Challenge();
        }

        await profiles.RemovePhotoAsync(userId, cancellationToken);
        TempData["StatusMessage"] = "Your photo was removed.";
        return RedirectToPage();
    }

    private async Task<bool> LoadAsync(CancellationToken cancellationToken)
    {
        var userId = User.UserId();
        var profile = userId is null ? null : await profiles.GetAsync(userId, cancellationToken);
        if (profile is null)
        {
            return false;
        }

        Profile = profile;
        return true;
    }

    private async Task TrackAsync(InputModel original, CancellationToken cancellationToken)
    {
        var zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        var changes = await audit.LastChangesAsync(nameof(ApplicationUser), Profile.Id, cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(original).WithLastChanges(changes, zone));
    }

    private static byte[] FromBase64(string value)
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
