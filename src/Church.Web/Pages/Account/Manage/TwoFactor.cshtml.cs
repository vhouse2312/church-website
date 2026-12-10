using Church.Core.Entities;
using Church.Core.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Pages.Account.Manage;

public class TwoFactorModel(UserManager<ApplicationUser> userManager, SignInManager<ApplicationUser> signInManager) : PageModel
{
    public const string RecoveryCodesKey = "RecoveryCodes";

    public bool IsEnabled { get; private set; }

    public bool HasAuthenticator { get; private set; }

    public int RecoveryCodesLeft { get; private set; }

    public bool IsMachineRemembered { get; private set; }

    public bool IsRequired { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        await LoadAsync(user);
        return Page();
    }

    public async Task<IActionResult> OnPostForgetBrowserAsync()
    {
        await signInManager.ForgetTwoFactorClientAsync();
        TempData["StatusMessage"] = "This browser will ask for a code next time you log in.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDisableAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (await IsRequiredAsync(user))
        {
            TempData["ErrorMessage"] = "Your role requires two-factor authentication, so it can't be turned off.";
            return RedirectToPage();
        }

        await userManager.SetTwoFactorEnabledAsync(user, false);
        await signInManager.RefreshSignInAsync(user);
        TempData["StatusMessage"] = "Two-factor authentication is off.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostResetAuthenticatorAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user);
        await signInManager.RefreshSignInAsync(user);
        TempData["StatusMessage"] = "Your authenticator key was reset. Set up your app again.";
        return RedirectToPage("./EnableAuthenticator");
    }

    public async Task<IActionResult> OnPostGenerateRecoveryCodesAsync()
    {
        var user = await userManager.GetUserAsync(User);
        if (user is null)
        {
            return Challenge();
        }

        if (!user.TwoFactorEnabled)
        {
            TempData["ErrorMessage"] = "Turn on two-factor authentication first.";
            return RedirectToPage();
        }

        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10) ?? [];
        TempData[RecoveryCodesKey] = string.Join(' ', codes);
        return RedirectToPage("./ShowRecoveryCodes");
    }

    private async Task LoadAsync(ApplicationUser user)
    {
        IsEnabled = user.TwoFactorEnabled;
        HasAuthenticator = await userManager.GetAuthenticatorKeyAsync(user) is not null;
        RecoveryCodesLeft = await userManager.CountRecoveryCodesAsync(user);
        IsMachineRemembered = await signInManager.IsTwoFactorClientRememberedAsync(user);
        IsRequired = await IsRequiredAsync(user);
    }

    private async Task<bool> IsRequiredAsync(ApplicationUser user) =>
        (await userManager.GetRolesAsync(user)).Any(Roles.RequireTwoFactor.Contains);
}
