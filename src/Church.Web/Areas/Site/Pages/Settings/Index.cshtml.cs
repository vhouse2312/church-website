using System.ComponentModel.DataAnnotations;
using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Church.Web.Areas.Site.Pages.Settings;

public class IndexModel(SiteSettingsService settings, AuditService audit) : PageModel
{
    private static readonly string AuditKey = SiteSettings.SingletonId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string RowVersion { get; set; } = "";

    public IReadOnlyList<SelectListItem> TimeZones { get; } =
        TimeZoneInfo.GetSystemTimeZones().Select(z => new SelectListItem(z.DisplayName, z.Id)).ToList();

    /// <summary>Property names match <see cref="SiteSettings"/> so audit "last changed" info lines up.</summary>
    public sealed class InputModel
    {
        [Required, StringLength(120), Display(Name = "Church name")]
        public string ChurchName { get; set; } = "";

        [StringLength(200)]
        public string? Tagline { get; set; }

        [StringLength(120), Display(Name = "Welcome heading")]
        public string? WelcomeHeading { get; set; }

        [StringLength(2000), Display(Name = "Welcome text")]
        public string? WelcomeText { get; set; }

        [StringLength(120), Display(Name = "Pastor's name")]
        public string? PastorName { get; set; }

        [StringLength(120), Display(Name = "Pastor's title")]
        public string? PastorTitle { get; set; }

        [StringLength(4000), Display(Name = "About the pastor")]
        public string? PastorAbout { get; set; }

        [StringLength(120), Display(Name = "Address line 1")]
        public string? AddressLine1 { get; set; }

        [StringLength(120), Display(Name = "Address line 2")]
        public string? AddressLine2 { get; set; }

        [StringLength(80)]
        public string? City { get; set; }

        [StringLength(50)]
        public string? State { get; set; }

        [StringLength(20), Display(Name = "ZIP / postal code")]
        public string? PostalCode { get; set; }

        [Phone, StringLength(30)]
        public string? Phone { get; set; }

        [EmailAddress, StringLength(256)]
        public string? Email { get; set; }

        [StringLength(1000), Display(Name = "Service times")]
        public string? ServiceTimes { get; set; }

        [Range(0, 100000), Display(Name = "Number of members")]
        public int? MemberCount { get; set; }

        [Required, StringLength(64), Display(Name = "Time zone")]
        public string TimeZoneId { get; set; } = "UTC";

        [Required, RegularExpression("^#[0-9a-fA-F]{6}$", ErrorMessage = "Use a color like #1a2b3c."), Display(Name = "Primary color")]
        public string PrimaryColor { get; set; } = "#0d6efd";

        [Required, RegularExpression("^#[0-9a-fA-F]{6}$", ErrorMessage = "Use a color like #1a2b3c."), Display(Name = "Secondary color")]
        public string SecondaryColor { get; set; } = "#6c757d";

        [Url, StringLength(500), Display(Name = "Facebook page")]
        public string? FacebookUrl { get; set; }

        [Url, StringLength(500), Display(Name = "Instagram")]
        public string? InstagramUrl { get; set; }

        [Url, StringLength(500), Display(Name = "YouTube channel link")]
        public string? YouTubeUrl { get; set; }

        [Url, StringLength(500), Display(Name = "X (Twitter)")]
        public string? XUrl { get; set; }

        [Url, StringLength(500), Display(Name = "TikTok")]
        public string? TikTokUrl { get; set; }

        [StringLength(64), RegularExpression("^UC[0-9A-Za-z_-]{22}$", ErrorMessage = "A channel ID starts with UC and is 24 characters."), Display(Name = "YouTube channel ID")]
        public string? YouTubeChannelId { get; set; }

        [Url, StringLength(500), Display(Name = "Online giving link")]
        public string? GivingUrl { get; set; }

        [Display(Name = "Allow new registrations")]
        public bool AllowRegistration { get; set; }

        [Display(Name = "Show last Sunday's attendance on the home page")]
        public bool ShowLastSundayAttendance { get; set; }

        [StringLength(500), Display(Name = "Services ushers count (one per line)")]
        public string? AttendanceServices { get; set; }

        [Display(Name = "Show the Bible verse")]
        public bool ShowScriptureOnHome { get; set; }

        [Display(Name = "How often the verse changes")]
        public ScriptureMode ScriptureMode { get; set; }

        [Display(Name = "Show upcoming events")]
        public bool ShowEventsOnHome { get; set; }

        [Display(Name = "Show latest news")]
        public bool ShowNewsOnHome { get; set; }

        [StringLength(3000), Display(Name = "What to expect (Plan your visit page)")]
        public string? VisitIntro { get; set; }

        [StringLength(300), Display(Name = "Description for search engines")]
        public string? SeoDescription { get; set; }

        public static InputModel From(SiteSettings s) => new()
        {
            ChurchName = s.ChurchName,
            Tagline = s.Tagline,
            WelcomeHeading = s.WelcomeHeading,
            WelcomeText = s.WelcomeText,
            PastorName = s.PastorName,
            PastorTitle = s.PastorTitle,
            PastorAbout = s.PastorAbout,
            AddressLine1 = s.AddressLine1,
            AddressLine2 = s.AddressLine2,
            City = s.City,
            State = s.State,
            PostalCode = s.PostalCode,
            Phone = s.Phone,
            Email = s.Email,
            ServiceTimes = s.ServiceTimes,
            MemberCount = s.MemberCount,
            TimeZoneId = s.TimeZoneId,
            PrimaryColor = s.PrimaryColor,
            SecondaryColor = s.SecondaryColor,
            FacebookUrl = s.FacebookUrl,
            InstagramUrl = s.InstagramUrl,
            YouTubeUrl = s.YouTubeUrl,
            XUrl = s.XUrl,
            TikTokUrl = s.TikTokUrl,
            YouTubeChannelId = s.YouTubeChannelId,
            GivingUrl = s.GivingUrl,
            AllowRegistration = s.AllowRegistration,
            ShowLastSundayAttendance = s.ShowLastSundayAttendance,
            AttendanceServices = s.AttendanceServices,
            ShowScriptureOnHome = s.ShowScriptureOnHome,
            ScriptureMode = s.ScriptureMode,
            ShowEventsOnHome = s.ShowEventsOnHome,
            ShowNewsOnHome = s.ShowNewsOnHome,
            VisitIntro = s.VisitIntro,
            SeoDescription = s.SeoDescription,
        };

        public void ApplyTo(SiteSettings s)
        {
            static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

            s.ChurchName = ChurchName.Trim();
            s.Tagline = Clean(Tagline);
            s.WelcomeHeading = Clean(WelcomeHeading);
            s.WelcomeText = Clean(WelcomeText?.ReplaceLineEndings("\n"));
            s.PastorName = Clean(PastorName);
            s.PastorTitle = Clean(PastorTitle);
            s.PastorAbout = Clean(PastorAbout?.ReplaceLineEndings("\n"));
            s.AddressLine1 = Clean(AddressLine1);
            s.AddressLine2 = Clean(AddressLine2);
            s.City = Clean(City);
            s.State = Clean(State);
            s.PostalCode = Clean(PostalCode);
            s.Phone = Clean(Phone);
            s.Email = Clean(Email);
            s.ServiceTimes = Clean(ServiceTimes?.ReplaceLineEndings("\n"));
            s.MemberCount = MemberCount;
            s.TimeZoneId = TimeZoneId;
            s.PrimaryColor = PrimaryColor.ToLowerInvariant();
            s.SecondaryColor = SecondaryColor.ToLowerInvariant();
            s.FacebookUrl = Clean(FacebookUrl);
            s.InstagramUrl = Clean(InstagramUrl);
            s.YouTubeUrl = Clean(YouTubeUrl);
            s.XUrl = Clean(XUrl);
            s.TikTokUrl = Clean(TikTokUrl);
            s.YouTubeChannelId = Clean(YouTubeChannelId);
            s.GivingUrl = Clean(GivingUrl);
            s.AllowRegistration = AllowRegistration;
            s.ShowLastSundayAttendance = ShowLastSundayAttendance;
            s.AttendanceServices = Clean(AttendanceServices?.ReplaceLineEndings("\n"));
            s.ShowScriptureOnHome = ShowScriptureOnHome;
            s.ScriptureMode = ScriptureMode;
            s.ShowEventsOnHome = ShowEventsOnHome;
            s.ShowNewsOnHome = ShowNewsOnHome;
            s.VisitIntro = string.IsNullOrWhiteSpace(VisitIntro) ? null : VisitIntro.ReplaceLineEndings("\n").Trim();
            s.SeoDescription = string.IsNullOrWhiteSpace(SeoDescription) ? null : SeoDescription.Trim();
        }
    }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var current = await settings.GetForEditAsync(cancellationToken);
        Input = InputModel.From(current);
        RowVersion = Convert.ToBase64String(current.RowVersion);
        await TrackAsync(current, cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        if (!ChurchTime.IsValid(Input.TimeZoneId))
        {
            ModelState.AddModelError("Input.TimeZoneId", "Choose a time zone from the list.");
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(await settings.GetForEditAsync(cancellationToken), cancellationToken);
            return Page();
        }

        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(RowVersion);
        }
        catch (FormatException)
        {
            rowVersion = [];
        }

        var outcome = await settings.SaveAsync(Input.ApplyTo, rowVersion, cancellationToken);
        if (outcome is { IsConflict: true, Current: { } current, Conflict: { } conflict })
        {
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current), conflict, ChurchTime.Resolve(current.TimeZoneId)));
            return Page();
        }

        TempData["StatusMessage"] = "Site settings were saved.";
        return RedirectToPage();
    }

    private async Task TrackAsync(SiteSettings current, CancellationToken cancellationToken)
    {
        var changes = await audit.LastChangesAsync(nameof(SiteSettings), AuditKey, cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(current)).WithLastChanges(changes, ChurchTime.Resolve(current.TimeZoneId)));
    }
}
