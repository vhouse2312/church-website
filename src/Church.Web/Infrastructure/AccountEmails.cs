using System.Text;
using System.Text.Encodings.Web;
using Church.Core.Abstractions;
using Church.Data.Services;
using Microsoft.AspNetCore.WebUtilities;

namespace Church.Web.Infrastructure;

/// <summary>Composes account emails. All dynamic values are HTML-encoded.</summary>
public sealed class AccountEmails(IEmailSender sender, SiteSettingsService settings)
{
    public static string EncodeToken(string token) => WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

    public static string? DecodeToken(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return null;
        }

        try
        {
            return Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
        }
        catch (FormatException)
        {
            return null;
        }
    }

    public async Task SendConfirmationAsync(string email, string link, CancellationToken cancellationToken)
    {
        var church = await ChurchNameAsync(cancellationToken);
        await sender.SendAsync(email, $"Confirm your email — {church}",
            $"<p>Thanks for registering with {Encode(church)}.</p>" +
            $"<p><a href=\"{Encode(link)}\">Confirm your email address</a></p>" +
            "<p>After you confirm, a church leader will review your account.</p>" +
            "<p>If you didn't register, you can ignore this email.</p>",
            cancellationToken);
    }

    public async Task SendAlreadyRegisteredAsync(string email, string loginLink, string resetLink, CancellationToken cancellationToken)
    {
        var church = await ChurchNameAsync(cancellationToken);
        await sender.SendAsync(email, $"You already have an account — {church}",
            $"<p>Someone (hopefully you) tried to register at {Encode(church)} with this email address, but an account already exists.</p>" +
            $"<p><a href=\"{Encode(loginLink)}\">Log in</a> or <a href=\"{Encode(resetLink)}\">reset your password</a>.</p>" +
            "<p>If this wasn't you, you can ignore this email.</p>",
            cancellationToken);
    }

    public async Task SendPasswordResetAsync(string email, string link, CancellationToken cancellationToken)
    {
        var church = await ChurchNameAsync(cancellationToken);
        await sender.SendAsync(email, $"Reset your password — {church}",
            $"<p><a href=\"{Encode(link)}\">Reset your password</a></p>" +
            "<p>If you didn't ask for this, you can ignore this email; your password won't change.</p>",
            cancellationToken);
    }

    private async Task<string> ChurchNameAsync(CancellationToken cancellationToken) =>
        (await settings.GetAsync(cancellationToken)).ChurchName;

    private static string Encode(string value) => HtmlEncoder.Default.Encode(value);
}
