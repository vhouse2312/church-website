
namespace Church.Web.Infrastructure;

public static class SecurityHeaders
{
    private const string BaseCsp =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data: https://i.ytimg.com; " +
        "font-src 'self'; frame-src https://www.youtube-nocookie.com; " +
        "frame-ancestors 'none'; base-uri 'self'; form-action 'self'; object-src 'none'";

    /// <summary>PDFs (weekly programs) run nothing of ours; object-src must allow the browser's built-in viewer.</summary>
    private const string PdfCsp = "default-src 'none'; object-src 'self'; frame-ancestors 'none'";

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
                headers.ContentSecurityPolicy = context.Response.ContentType == "application/pdf" ? PdfCsp : csp;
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
