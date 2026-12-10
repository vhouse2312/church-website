using System.ComponentModel.DataAnnotations;
using Church.Core.Entities;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Church.Web.Pages.Account;

[EnableRateLimiting(RateLimits.Forms)]
public class ResendConfirmationModel(UserManager<ApplicationUser> userManager, AccountEmails emails) : PageModel
{
    [BindProperty]
    [Required, EmailAddress, StringLength(256)]
    public string Email { get; set; } = "";

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            return Page();
        }

        var user = await userManager.FindByEmailAsync(Email.Trim());
        if (user is not null && !user.EmailConfirmed)
        {
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            var link = Url.Page("/Account/ConfirmEmail", null, new { userId = user.Id, code = AccountEmails.EncodeToken(token) }, Request.Scheme)!;
            await emails.SendConfirmationAsync(user.Email!, link, cancellationToken);
        }

        // Same response whether or not the account exists.
        return RedirectToPage("RegisterConfirmation");
    }
}
