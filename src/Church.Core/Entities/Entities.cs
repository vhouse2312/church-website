using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace Church.Core.Entities;

/// <summary>Marks entities whose field-level changes are written to the audit log.</summary>
public interface IAuditable
{
}

/// <summary>
/// Audited entities whose values are private (e.g. prayer requests for the pastor only): the audit log
/// records who changed which field and when, but not the old or new text.
/// </summary>
public interface IPrivateAuditValues : IAuditable
{
}

public enum ApprovalStatus
{
    Pending = 0,
    Approved = 1,
    Declined = 2,
}

public class ApplicationUser : IdentityUser, IAuditable
{
    [MaxLength(50)]
    public string FirstName { get; set; } = "";

    [MaxLength(50)]
    public string LastName { get; set; } = "";

    public ApprovalStatus ApprovalStatus { get; set; }

    public DateTime CreatedUtc { get; set; }

    /// <summary>Key of the current photo in the photo store; null when there is no photo.</summary>
    [MaxLength(64)]
    public string? PhotoKey { get; set; }

    /// <summary>Listed in the members-only directory (opt-in).</summary>
    public bool ListInDirectory { get; set; }

    /// <summary>Phone number shown in the directory (only when listed).</summary>
    public bool DirectoryShowPhone { get; set; }

    /// <summary>Email address shown in the directory (only when listed).</summary>
    public bool DirectoryShowEmail { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = [];

    public string FullName => $"{FirstName} {LastName}".Trim();
}

/// <summary>One field-level change (or a named event such as a role change).</summary>
public class AuditEntry
{
    public long Id { get; set; }

    public DateTime UtcTime { get; set; }

    [MaxLength(450)]
    public string? UserId { get; set; }

    [MaxLength(256)]
    public string? UserName { get; set; }

    [MaxLength(100)]
    public string EntityType { get; set; } = "";

    [MaxLength(100)]
    public string EntityKey { get; set; } = "";

    [MaxLength(100)]
    public string Field { get; set; } = "";

    public string? OldValue { get; set; }

    public string? NewValue { get; set; }
}

/// <summary>Everything church-specific lives here (single row, Id = 1), edited on screen.</summary>
public class SiteSettings : IAuditable
{
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    [MaxLength(120)]
    public string ChurchName { get; set; } = "Our Church";

    [MaxLength(200)]
    public string? Tagline { get; set; }

    [MaxLength(120)]
    public string? WelcomeHeading { get; set; }

    [MaxLength(2000)]
    public string? WelcomeText { get; set; }

    [MaxLength(120)]
    public string? PastorName { get; set; }

    [MaxLength(120)]
    public string? PastorTitle { get; set; }

    /// <summary>About the pastor (plain text, blank lines between paragraphs). Sample text shows while empty.</summary>
    [MaxLength(4000)]
    public string? PastorAbout { get; set; }

    [MaxLength(120)]
    public string? AddressLine1 { get; set; }

    [MaxLength(120)]
    public string? AddressLine2 { get; set; }

    [MaxLength(80)]
    public string? City { get; set; }

    [MaxLength(50)]
    public string? State { get; set; }

    [MaxLength(20)]
    public string? PostalCode { get; set; }

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(256)]
    public string? Email { get; set; }

    /// <summary>One service per line, e.g. "Sunday School — 9:30 AM".</summary>
    [MaxLength(1000)]
    public string? ServiceTimes { get; set; }

    /// <summary>Membership count shown with the service times; hidden when empty.</summary>
    public int? MemberCount { get; set; }

    /// <summary>Year the church was founded; shown on the home page and the Our story page.</summary>
    public int? FoundedYear { get; set; }

    /// <summary>Short church history for the home page and the top of Our story (blank lines between paragraphs).</summary>
    [MaxLength(2000)]
    public string? HistorySummary { get; set; }

    [MaxLength(64)]
    public string TimeZoneId { get; set; } = "UTC";

    [MaxLength(7)]
    public string PrimaryColor { get; set; } = "#0d6efd";

    [MaxLength(7)]
    public string SecondaryColor { get; set; } = "#6c757d";

    [MaxLength(500)]
    public string? FacebookUrl { get; set; }

    [MaxLength(500)]
    public string? InstagramUrl { get; set; }

    [MaxLength(500)]
    public string? YouTubeUrl { get; set; }

    [MaxLength(500)]
    public string? XUrl { get; set; }

    [MaxLength(500)]
    public string? TikTokUrl { get; set; }

    [MaxLength(64)]
    public string? YouTubeChannelId { get; set; }

    /// <summary>The "Give" link stays hidden until this is set.</summary>
    [MaxLength(500)]
    public string? GivingUrl { get; set; }

    public bool AllowRegistration { get; set; } = true;

    public bool ShowLastSundayAttendance { get; set; }

    /// <summary>Services ushers record attendance for, one per line, e.g. "Sunday School". Empty = one "Worship service".</summary>
    [MaxLength(500)]
    public string? AttendanceServices { get; set; }

    public ScriptureMode ScriptureMode { get; set; } = ScriptureMode.Daily;

    public bool ShowScriptureOnHome { get; set; } = true;

    public bool ShowEventsOnHome { get; set; } = true;

    public bool ShowNewsOnHome { get; set; } = true;

    /// <summary>"What to expect" text on the Plan your visit page.</summary>
    [MaxLength(3000)]
    public string? VisitIntro { get; set; }

    /// <summary>Default description for search engines and link previews (falls back to the tagline).</summary>
    [MaxLength(300)]
    public string? SeoDescription { get; set; }

    public DateTime? UpdatedUtc { get; set; }

    [MaxLength(450)]
    public string? UpdatedByUserId { get; set; }

    [MaxLength(120)]
    public string? UpdatedByName { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = [];
}
