using System.ComponentModel.DataAnnotations;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Church.Web.Pages.Account;

[EnableRateLimiting(RateLimits.Forms)]
public class RegisterModel(
    RegistrationService registration,
    UserManager<ApplicationUser> userManager,
    SiteSettingsService settings,
    AccountEmails emails) : PageModel
{
    [BindProperty]
    public InputModel Input { get; set; } = new();

    public bool RegistrationClosed { get; private set; }

    public sealed class InputModel
    {
        [Required, StringLength(50), Display(Name = "First name")]
        public string FirstName { get; set; } = "";

        [Required, StringLength(50), Display(Name = "Last name")]
        public string LastName { get; set; } = "";

        [Required, EmailAddress, StringLength(256)]
        public string Email { get; set; } = "";

        [Required, StringLength(128, MinimumLength = 12, ErrorMessage = "Use at least {2} characters.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = "";

        [Required, DataType(DataType.Password), Display(Name = "Confirm password")]
        [Compare(nameof(Password), ErrorMessage = "The passwords don't match.")]
        public string ConfirmPassword { get; set; } = "";
    }

    public async Task<IActionResult> OnGetAsync(CancellationToken cancellationToken)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToPage("/Index");
        }

        RegistrationClosed = !(await settings.GetAsync(cancellationToken)).AllowRegistration;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        RegistrationClosed = !(await settings.GetAsync(cancellationToken)).AllowRegistration;
        if (RegistrationClosed || !ModelState.IsValid)
        {
            return Page();
        }

        var result = await registration.RegisterAsync(
            new RegistrationRequest(Input.FirstName, Input.LastName, Input.Email, Input.Password), cancellationToken);

        if (result.DuplicateEmail)
        {
            // Don't reveal which emails have accounts: tell the owner by email and show the usual page.
            await emails.SendAlreadyRegisteredAsync(
                Input.Email.Trim(),
                Url.Page("/Account/Login", null, null, Request.Scheme)!,
                Url.Page("/Account/ForgotPassword", null, null, Request.Scheme)!,
                cancellationToken);
            return RedirectToPage("RegisterConfirmation");
        }

        if (result.User is null)
        {
            foreach (var error in result.Errors)
            {
                var key = error.Code.Contains("Password", StringComparison.Ordinal) || error.Code == "BreachedPassword"
                    ? "Input.Password"
                    : string.Empty;
                ModelState.AddModelError(key, error.Description);
            }

            return Page();
        }

        var token = await userManager.GenerateEmailConfirmationTokenAsync(result.User);
        var link = Url.Page("/Account/ConfirmEmail", null,
            new { userId = result.User.Id, code = AccountEmails.EncodeToken(token) }, Request.Scheme)!;
        await emails.SendConfirmationAsync(result.User.Email!, link, cancellationToken);
        return RedirectToPage("RegisterConfirmation");
    }
}
