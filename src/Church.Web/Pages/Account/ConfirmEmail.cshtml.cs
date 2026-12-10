using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.Account;

public class ConfirmEmailModel(UserManager<ApplicationUser> userManager, UserAdminService admin, IConfiguration configuration) : PageModel
{
    public bool Confirmed { get; private set; }

    public bool BecameAdministrator { get; private set; }

    public async Task<IActionResult> OnGetAsync(string? userId, string? code, CancellationToken cancellationToken)
    {
        var token = AccountEmails.DecodeToken(code);
        if (string.IsNullOrEmpty(userId) || token is null)
        {
            return Page();
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
        {
            return Page();
        }

        var result = await userManager.ConfirmEmailAsync(user, token);
        Confirmed = result.Succeeded;
        if (Confirmed)
        {
            BecameAdministrator = await admin.TryBootstrapAdministratorAsync(user, configuration["Bootstrap:AdminEmail"], cancellationToken);
        }

        return Page();
    }
}
