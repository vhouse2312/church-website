using Church.Core.Security;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Infrastructure;

public static class SecurityHeaders
{
    private const string BaseCsp =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: https://i.ytimg.com; " +
        "font-src 'self'; frame-src https://www.youtube-nocookie.com; " +
        "frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";

    private const string ProductionCsp = BaseCsp + "; connect-src 'self'";

    /// <summary>Development also allows ws: for Visual Studio browser refresh / hot reload.</summary>
    private const string DevelopmentCsp = BaseCsp + "; connect-src 'self' ws: wss: http://localhost:*";

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, bool isDevelopment)
    {
        var csp = isDevelopment ? DevelopmentCsp : ProductionCsp;
        return app.Use(async (context, next) =>
        {
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers.ContentSecurityPolicy = csp;
                headers.XContentTypeOptions = "nosniff";
                headers.XFrameOptions = "DENY";
                headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
                headers["Cross-Origin-Opener-Policy"] = "same-origin";
                return Task.CompletedTask;
            });
            await next();
        });
    }
}

/// <summary>
/// Finance, SuperUser, Pastor and Administrator must use an authenticator app. Until they enable it,
/// every page except the account pages redirects to the setup page.
/// </summary>
public static class TwoFactorEnforcement
{
    public const string SetupPath = "/Account/Manage/EnableAuthenticator";

    private static readonly PathString[] AllowedPrefixes = ["/Account", "/Error"];

    /// <summary>Only page requests are redirected; CSS, JS, images and endpoints are left alone.</summary>
    public static IApplicationBuilder UseTwoFactorEnforcement(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var user = context.User;
            if (user.Identity?.IsAuthenticated == true
                && !user.HasTwoFactor()
                && Roles.RequireTwoFactor.Any(user.IsInRole)
                && context.GetEndpoint()?.Metadata.GetMetadata<PageActionDescriptor>() is not null
                && !AllowedPrefixes.Any(p => context.Request.Path.StartsWithSegments(p, StringComparison.OrdinalIgnoreCase)))
            {
                context.Response.Redirect($"{SetupPath}?required=true");
                return;
            }

            await next();
        });
}
