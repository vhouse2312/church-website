using System.Threading.RateLimiting;
using Church.Core.Abstractions;
using Church.Core.Entities;
using Church.Core.Security;
using Church.Data;
using Church.Web;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

var connectionString = config.GetConnectionString("ChurchDb")
    ?? throw new InvalidOperationException(
        "ConnectionStrings:ChurchDb is not configured. Locally: dotnet user-secrets set \"ConnectionStrings:ChurchDb\" \"<value>\" --project src/Church.Web. " +
        "On the server: appsettings.Production.json (never committed).");
var storageRoot = Path.Combine(builder.Environment.ContentRootPath, config["Storage:Root"] ?? Path.Combine("App_Data", "uploads"));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
// Email: a real mail server when Email:Host is configured; otherwise emails are saved to App_Data/mail (development).
builder.Services.Configure<SmtpSettings>(config.GetSection("Email"));
if (config.GetSection("Email").Get<SmtpSettings>() is { IsConfigured: true })
{
    builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
}
else
{
    builder.Services.AddSingleton<IEmailSender, FolderEmailSender>();
}

// Errors go to App_Data/logs too: shared hosting has no event log we can read.
var errorLog = new FileErrorLoggerProvider(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "logs"));
builder.Logging.AddProvider(errorLog);
builder.Services.AddSingleton(errorLog);

// Keys behind sign-in cookies, antiforgery and email links. Kept on disk so an idled-and-restarted site
// (common on shared hosting) doesn't sign everyone out or break confirmation links.
var keysFolder = Path.Combine(builder.Environment.ContentRootPath, config["DataProtection:KeysFolder"] ?? Path.Combine("App_Data", "keys"));
builder.Services.AddDataProtection()
    .SetApplicationName("Church.Web")
    .PersistKeysToFileSystem(new DirectoryInfo(keysFolder));
builder.Services.AddSingleton(new HostingPaths(storageRoot, keysFolder, errorLog.Folder));
builder.Services.AddScoped<AccountEmails>();
builder.Services.AddScoped<IconSource>();
builder.Services.AddHttpClient(PwnedPasswordValidator.HttpClientName, PwnedPasswordValidator.Configure);
builder.Services.AddChurchData(connectionString, storageRoot);

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(options =>
    {
        options.SignIn.RequireConfirmedAccount = true;
        options.SignIn.RequireConfirmedEmail = true;
        options.User.RequireUniqueEmail = true;
        options.Password.RequiredLength = 12;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredUniqueChars = 4;
        options.Lockout.AllowedForNewUsers = true;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<ChurchDbContext>()
    .AddDefaultTokenProviders()
    .AddPasswordValidator<PwnedPasswordValidator>()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>();

// Role changes update the security stamp; cookies are re-validated (and pick up new roles) within 5 minutes.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(5));

var cookieSecurity = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = ".Church.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = cookieSecurity;
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.SlidingExpiration = true;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
});

builder.Services.AddAuthorization(options =>
{
    foreach (var (permission, roles) in Permissions.RolesFor)
    {
        options.AddPolicy(permission, policy => policy.RequireAuthenticatedUser().RequireRole(roles));
    }
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimits.Forms, context => HttpMethods.IsPost(context.Request.Method)
        ? RateLimitPartition.GetFixedWindowLimiter(
            $"{context.Connection.RemoteIpAddress}|{context.Request.Path.Value?.ToLowerInvariant()}",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 })
        : RateLimitPartition.GetNoLimiter("read"));
});

builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = ".Church.Antiforgery";
    options.Cookie.SecurePolicy = cookieSecurity;
});

// Lower-case addresses everywhere: one spelling per page for search engines.
builder.Services.Configure<RouteOptions>(options => options.LowercaseUrls = true);

builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/Account/Manage");
    options.Conventions.AuthorizeAreaFolder("Admin", "/", Permissions.ManageUsers);
    options.Conventions.AuthorizeAreaFolder("Admin", "/Audit", Permissions.ViewAuditLog);
    options.Conventions.AuthorizeAreaFolder("Admin", "/SampleContent", Permissions.ManageSystemSettings);
    options.Conventions.AuthorizeAreaFolder("Admin", "/SystemCheck", Permissions.ManageSystemSettings);
    options.Conventions.AuthorizeAreaFolder("Site", "/", Permissions.ManageSite);
    options.Conventions.AuthorizeAreaFolder("Content", "/", Permissions.ManageContent);
    options.Conventions.AuthorizeAreaFolder("Members", "/", Permissions.ViewMembersArea);
    options.Conventions.AuthorizeAreaFolder("Members", "/Attendance", Permissions.ViewAttendanceTrends);
    options.Conventions.AuthorizeAreaFolder("Attendance", "/", Permissions.EnterAttendance);
    options.Conventions.AuthorizeAreaFolder("Members", "/Finance", Permissions.ViewFinancialDisclosure);
    options.Conventions.AuthorizeAreaFolder("Finance", "/", Permissions.ManageFinancialDisclosure);
    options.Conventions.AuthorizeAreaFolder("Giving", "/", Permissions.ManageGiving);
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Error", "?code={0}");
app.UseSecurityHeaders(app.Environment.IsDevelopment());
app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapChurchEndpoints();
app.MapSiteIcons();
app.MapRazorPages().WithStaticAssets();

app.Run();
