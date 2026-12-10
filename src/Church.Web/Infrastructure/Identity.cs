using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Church.Core.Abstractions;
using Church.Core.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace Church.Web.Infrastructure;

public static class AppClaims
{
    public const string FullName = "church:full_name";
    public const string TwoFactorEnabled = "church:tfa";
}

public static class ClaimsPrincipalExtensions
{
    public static string? UserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    public static string DisplayName(this ClaimsPrincipal user) =>
        user.FindFirstValue(AppClaims.FullName) is { Length: > 0 } name ? name : user.Identity?.Name ?? "";

    public static bool HasTwoFactor(this ClaimsPrincipal user) =>
        user.FindFirstValue(AppClaims.TwoFactorEnabled) == "true";
}

/// <summary>Adds full name and 2FA status to the cookie so layout and enforcement need no database call.</summary>
public sealed class AppClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(AppClaims.FullName, user.FullName));
        identity.AddClaim(new Claim(AppClaims.TwoFactorEnabled, user.TwoFactorEnabled ? "true" : "false"));
        return identity;
    }
}

public sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public string? UserId => accessor.HttpContext?.User.UserId();

    public string? UserName => accessor.HttpContext?.User is { Identity.IsAuthenticated: true } user ? user.DisplayName() : null;
}

/// <summary>
/// Rejects passwords found in known breaches using the Pwned Passwords range API (k-anonymity:
/// only the first 5 characters of the SHA-1 hash leave the server). If the service can't be
/// reached the check is skipped and logged rather than blocking sign-ups.
/// </summary>
public sealed class PwnedPasswordValidator(IHttpClientFactory httpClientFactory, IConfiguration configuration, ILogger<PwnedPasswordValidator> logger)
    : IPasswordValidator<ApplicationUser>
{
    public const string HttpClientName = "pwned-passwords";

    public async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string? password)
    {
        if (string.IsNullOrEmpty(password) || !configuration.GetValue("Security:CheckBreachedPasswords", true))
        {
            return IdentityResult.Success;
        }

        var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(password)));
        var prefix = hash[..5];
        var suffix = hash[5..];
        try
        {
            var client = httpClientFactory.CreateClient(HttpClientName);
            var body = await client.GetStringAsync($"range/{prefix}");
            foreach (var line in body.Split('\n'))
            {
                var colon = line.IndexOf(':');
                if (colon == suffix.Length && line.AsSpan(0, colon).Equals(suffix, StringComparison.OrdinalIgnoreCase)
                    && !line.AsSpan(colon + 1).Trim().SequenceEqual("0"))
                {
                    return IdentityResult.Failed(new IdentityError
                    {
                        Code = "BreachedPassword",
                        Description = "This password has appeared in a data breach. Please choose a different one.",
                    });
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Breached-password check skipped: service unavailable.");
        }

        return IdentityResult.Success;
    }

    public static void Configure(HttpClient client)
    {
        client.BaseAddress = new Uri("https://api.pwnedpasswords.com/");
        client.Timeout = TimeSpan.FromSeconds(4);
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("ChurchSite", "1.0"));
        client.DefaultRequestHeaders.Add("Add-Padding", "true");
    }
}

/// <summary>
/// No email provider is chosen yet: every message is written as an .html file to a local folder
/// (App_Data/mail by default) so links can be opened by hand during development.
/// </summary>
public sealed class FolderEmailSender(IWebHostEnvironment environment, IConfiguration configuration, TimeProvider timeProvider, ILogger<FolderEmailSender> logger)
    : IEmailSender
{
    public async Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(environment.ContentRootPath, configuration["Email:PickupFolder"] ?? Path.Combine("App_Data", "mail"));
        Directory.CreateDirectory(folder);
        var stamp = timeProvider.GetUtcNow().ToString("yyyyMMdd-HHmmss-fff");
        var path = Path.Combine(folder, $"{stamp}-{Guid.NewGuid():N}.html");
        var document = $"""
            <!DOCTYPE html>
            <html><head><meta charset="utf-8"><title>{System.Net.WebUtility.HtmlEncode(subject)}</title></head>
            <body>
            <p><strong>To:</strong> {System.Net.WebUtility.HtmlEncode(toAddress)}<br><strong>Subject:</strong> {System.Net.WebUtility.HtmlEncode(subject)}</p>
            <hr>
            {htmlBody}
            </body></html>
            """;
        await File.WriteAllTextAsync(path, document, cancellationToken);
        logger.LogInformation("Email \"{Subject}\" written to {Path}", subject, path);
    }
}
