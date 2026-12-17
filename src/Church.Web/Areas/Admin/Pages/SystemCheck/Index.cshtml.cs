using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Options;

namespace Church.Web.Areas.Admin.Pages.SystemCheck;

public enum CheckStatus
{
    Ok,
    Warning,
    Problem,
}

/// <summary>One line of the go-live check. <paramref name="Link"/> is a page to fix it, if any.</summary>
public sealed record CheckItem(string Name, CheckStatus Status, string Detail, string? Link = null, string? LinkText = null);

/// <summary>Administrators: is the site ready to go live, and is it healthy? (database, email, storage, settings, errors)</summary>
public class IndexModel(
    SystemCheckService checks,
    SiteSettingsService settings,
    IOptions<SmtpSettings> smtp,
    HostingPaths paths,
    IWebHostEnvironment environment,
    IConfiguration configuration) : PageModel
{
    public IReadOnlyList<CheckItem> Items { get; private set; } = [];

    public IReadOnlyList<string> RecentErrors { get; private set; } = [];

    public int Problems => Items.Count(i => i.Status == CheckStatus.Problem);

    public int Warnings => Items.Count(i => i.Status == CheckStatus.Warning);

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var items = new List<CheckItem>();
        var db = await checks.CheckAsync(cancellationToken);
        if (!db.Connected)
        {
            items.Add(new("Database", CheckStatus.Problem, $"Can't reach the database: {db.Error}"));
        }
        else
        {
            items.Add(new("Database", CheckStatus.Ok, "Connected."));
            items.Add(db.PendingMigrations.Count == 0
                ? new("Database updates", CheckStatus.Ok, "The database has every update this version needs.")
                : new("Database updates", CheckStatus.Problem,
                    $"{db.PendingMigrations.Count} update(s) not applied yet: {string.Join(", ", db.PendingMigrations.Select(m => m.Split('_', 2).Last()))}. Run the reviewed migrate.sql script (see DEPLOY.md)."));
            items.Add(db.Administrators switch
            {
                0 => new("Administrators", CheckStatus.Problem, "No Administrator account yet."),
                1 => new("Administrators", CheckStatus.Warning, "Only one Administrator. Give a second trusted person the role so the site is never locked out.", "/admin/users", "Users"),
                _ => new("Administrators", CheckStatus.Ok, $"{db.Administrators} Administrators."),
            });
            if (db.SampleRecords > 0)
            {
                items.Add(new("Sample content", CheckStatus.Warning, $"{db.SampleRecords} sample records are on the site. Visitors see them too.", "/admin/sample-content", "Sample content"));
            }
        }

        var production = environment.IsProduction();
        items.Add(production
            ? new("Environment", CheckStatus.Ok, "Production: visitors see friendly error pages, never technical details.")
            : new("Environment", CheckStatus.Warning, $"{environment.EnvironmentName}: error pages show technical details. The live site must run as Production."));
        items.Add(Request.IsHttps
            ? new("Secure connection", CheckStatus.Ok, "This page was loaded over HTTPS.")
            : new("Secure connection", production ? CheckStatus.Problem : CheckStatus.Warning, "This page was loaded without HTTPS. Turn on the free SSL certificate in the hosting control panel."));

        var site = await settings.GetAsync(cancellationToken);
        var mail = smtp.Value;
        items.Add(mail.IsConfigured
            ? new("Email", CheckStatus.Ok, $"Sent through {mail.Host} as {mail.Sender}.")
            : new("Email", production && site.AllowRegistration ? CheckStatus.Problem : CheckStatus.Warning,
                "No mail server is set, so emails are only saved to a folder. New members can't confirm their accounts and nobody can reset a password. Add the Email settings (see DEPLOY.md)."));

        items.Add(FolderCheck("Uploads folder", paths.Uploads, "Pictures, profile photos and program PDFs are saved here."));
        var keyCount = Directory.Exists(paths.Keys) ? Directory.EnumerateFiles(paths.Keys, "key-*.xml").Count() : 0;
        items.Add(keyCount > 0
            ? new("Sign-in keys", CheckStatus.Ok, "Saved on disk, so restarting the site keeps everyone signed in.")
            : new("Sign-in keys", CheckStatus.Warning, "No saved keys found yet. They're created on first use; if this stays, check that App_Data can be written."));

        if (!string.IsNullOrWhiteSpace(configuration["Bootstrap:AdminEmail"]) && db.Administrators > 0)
        {
            items.Add(new("First Administrator setting", CheckStatus.Ok, "Bootstrap:AdminEmail is still set. It does nothing now an Administrator exists; you may remove it from the server settings."));
        }

        var missing = MissingSettings(site);
        items.Add(missing.Count == 0
            ? new("Site settings", CheckStatus.Ok, "Name, address, phone, service times, time zone and search description are filled in.")
            : new("Site settings", CheckStatus.Warning, "Still to fill in: " + string.Join(", ", missing) + ".", "/site/settings", "Site settings"));

        Items = items;
        RecentErrors = FileErrorLoggerProvider.Recent(paths.Logs, 10);
    }

    private static CheckItem FolderCheck(string name, string folder, string purpose)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var probe = Path.Combine(folder, $".write-check-{Guid.NewGuid():N}");
            global::System.IO.File.WriteAllText(probe, "ok");
            global::System.IO.File.Delete(probe);
            return new(name, CheckStatus.Ok, purpose + " It can be written to.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(name, CheckStatus.Problem, $"{purpose} The site can't write to it ({ex.GetType().Name}). Give the site write permission on App_Data in the hosting control panel.");
        }
    }

    private static List<string> MissingSettings(SiteSettings site)
    {
        var missing = new List<string>();
        void Need(bool ok, string label)
        {
            if (!ok)
            {
                missing.Add(label);
            }
        }

        Need(site.ChurchName != new SiteSettings().ChurchName, "church name");
        Need(!string.IsNullOrWhiteSpace(site.AddressLine1) && !string.IsNullOrWhiteSpace(site.City), "address");
        Need(!string.IsNullOrWhiteSpace(site.Phone), "phone");
        Need(!string.IsNullOrWhiteSpace(site.Email), "email");
        Need(!string.IsNullOrWhiteSpace(site.ServiceTimes), "service times");
        Need(site.TimeZoneId != "UTC", "time zone");
        Need(!string.IsNullOrWhiteSpace(site.SeoDescription), "search description");
        Need(!string.IsNullOrWhiteSpace(site.PastorName), "pastor's name");
        return missing;
    }
}
