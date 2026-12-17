using System.ComponentModel.DataAnnotations;

namespace Church.Core.Entities;

public enum ContentVisibility
{
    [Display(Name = "Everyone")]
    Public = 0,

    [Display(Name = "Members only")]
    Members = 1,
}

public enum ScriptureMode
{
    [Display(Name = "A new verse every day")]
    Daily = 0,

    [Display(Name = "A new verse every week (Sunday)")]
    Weekly = 1,
}

public enum EventRecurrence
{
    [Display(Name = "Does not repeat")]
    None = 0,

    [Display(Name = "Every week")]
    Weekly = 1,

    [Display(Name = "Every other week")]
    EveryOtherWeek = 2,

    [Display(Name = "Every month on the same date")]
    MonthlyByDate = 3,

    [Display(Name = "Every month on the same weekday (e.g. 2nd Tuesday)")]
    MonthlyByWeekday = 4,
}

/// <summary>
/// Base for items edited by leaders: one-time <see cref="RequestId"/> against double submits,
/// <see cref="RowVersion"/> against lost updates, and who changed it last (for conflict messages).
/// </summary>
public abstract class EditableContent : IAuditable
{
    public int Id { get; set; }

    public DateTime CreatedUtc { get; set; }

    [MaxLength(120)]
    public string? CreatedByName { get; set; }

    public DateTime? UpdatedUtc { get; set; }

    [MaxLength(120)]
    public string? UpdatedByName { get; set; }

    /// <summary>Generated when the create form is shown; unique, so a double submit finds the first record.</summary>
    public Guid RequestId { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>Content with an optional card image (1200 × 675 WebP in the image store).</summary>
public interface IHasCardImage
{
    string? ImageKey { get; set; }

    string? ImageAlt { get; set; }
}

public class NewsPost : EditableContent, IHasCardImage
{
    [MaxLength(150)]
    public string Title { get; set; } = "";

    [MaxLength(300)]
    public string? Summary { get; set; }

    /// <summary>Plain text. Blank lines separate paragraphs; web addresses become links when shown.</summary>
    [MaxLength(20000)]
    public string Body { get; set; } = "";

    public ContentVisibility Visibility { get; set; }

    public bool IsPinned { get; set; }

    public bool IsDraft { get; set; } = true;

    /// <summary>Not shown before this time (UTC).</summary>
    public DateTime PublishUtc { get; set; }

    /// <summary>Hidden from this time on (UTC); null = never expires.</summary>
    public DateTime? ExpireUtc { get; set; }

    [MaxLength(32)]
    public string? ImageKey { get; set; }

    [MaxLength(200)]
    public string? ImageAlt { get; set; }
}

public class ChurchEvent : EditableContent, IHasCardImage
{
    [MaxLength(150)]
    public string Title { get; set; } = "";

    [MaxLength(4000)]
    public string? Description { get; set; }

    [MaxLength(200)]
    public string? Location { get; set; }

    /// <summary>Start of the first occurrence (UTC). For all-day events: local midnight of that day.</summary>
    public DateTime StartUtc { get; set; }

    public int DurationMinutes { get; set; }

    public bool AllDay { get; set; }

    public EventRecurrence Recurrence { get; set; }

    /// <summary>Last date (church time) a repeating event can occur; null = no end.</summary>
    public DateOnly? RepeatUntil { get; set; }

    public ContentVisibility Visibility { get; set; }

    [MaxLength(32)]
    public string? ImageKey { get; set; }

    [MaxLength(200)]
    public string? ImageAlt { get; set; }
}

/// <summary>A KJV verse scheduled to show from <see cref="StartDate"/> (church time) for a day or a week.</summary>
public class ScriptureVerse : EditableContent
{
    public DateOnly StartDate { get; set; }

    [MaxLength(100)]
    public string Reference { get; set; } = "";

    [MaxLength(1500)]
    public string Text { get; set; } = "";
}

/// <summary>An uploaded image for a site-wide slot (hero, logo, pastor portrait …). One per slot.</summary>
public class SiteImage : IAuditable
{
    public int Id { get; set; }

    [MaxLength(40)]
    public string SlotKey { get; set; } = "";

    [MaxLength(32)]
    public string FileKey { get; set; } = "";

    [MaxLength(200)]
    public string? AltText { get; set; }

    public DateTime? UpdatedUtc { get; set; }

    [MaxLength(120)]
    public string? UpdatedByName { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>Where a page appears in the main menu. The value also decides its web address.</summary>
public enum PageSection
{
    [Display(Name = "About (menu)")]
    About = 0,

    [Display(Name = "Ministries (menu)")]
    Ministries = 1,

    [Display(Name = "Connect (menu)")]
    Connect = 2,

    [Display(Name = "Not in the menu (link to it yourself)")]
    Hidden = 3,
}

/// <summary>A page written by leaders (about us, our pastor, a ministry...).</summary>
public class SitePage : EditableContent, IHasCardImage
{
    /// <summary>Lower-case words joined by hyphens; unique across all pages.</summary>
    [MaxLength(80)]
    public string Slug { get; set; } = "";

    [MaxLength(150)]
    public string Title { get; set; } = "";

    /// <summary>One or two sentences for search engines, link previews and section cards.</summary>
    [MaxLength(300)]
    public string? Description { get; set; }

    [MaxLength(30000)]
    public string Body { get; set; } = "";

    public PageSection Section { get; set; }

    /// <summary>Lower numbers come first in the menu.</summary>
    public int SortOrder { get; set; }

    public bool IsDraft { get; set; } = true;

    public ContentVisibility Visibility { get; set; }

    [MaxLength(32)]
    public string? ImageKey { get; set; }

    [MaxLength(200)]
    public string? ImageAlt { get; set; }
}

public enum MessageKind
{
    [Display(Name = "Contact")]
    Contact = 0,

    [Display(Name = "Planning a visit")]
    PlanVisit = 1,
}

/// <summary>A message sent from the public contact or plan-a-visit form; read by leaders in the inbox.</summary>
public class VisitorMessage
{
    public int Id { get; set; }

    public MessageKind Kind { get; set; }

    [MaxLength(100)]
    public string Name { get; set; } = "";

    [MaxLength(256)]
    public string? Email { get; set; }

    [MaxLength(30)]
    public string? Phone { get; set; }

    [MaxLength(4000)]
    public string? Message { get; set; }

    /// <summary>Plan-a-visit only: the Sunday (or other date) they expect to come.</summary>
    public DateOnly? VisitDate { get; set; }

    public int? PartySize { get; set; }

    public DateTime CreatedUtc { get; set; }

    public DateTime? HandledUtc { get; set; }

    [MaxLength(120)]
    public string? HandledByName { get; set; }

    public Guid RequestId { get; set; }

    [Timestamp]
    public byte[] RowVersion { get; set; } = [];
}

/// <summary>
/// The program for one service day: typed on the site (order of service, announcements) and/or the
/// paper copy uploaded as a PDF. One per date. Public once published.
/// </summary>
public class WeeklyProgram : EditableContent
{
    public DateOnly ServiceDate { get; set; }

    [MaxLength(150)]
    public string Title { get; set; } = "";

    /// <summary>Sermon title or theme for the day.</summary>
    [MaxLength(200)]
    public string? Theme { get; set; }

    [MaxLength(200)]
    public string? Speaker { get; set; }

    /// <summary>One item per line; "Item: detail" splits into two columns.</summary>
    [MaxLength(10000)]
    public string? OrderOfService { get; set; }

    [MaxLength(10000)]
    public string? Announcements { get; set; }

    public bool IsDraft { get; set; } = true;

    /// <summary>Uploaded paper copy (PDF) in the document store; 32 hex characters.</summary>
    [MaxLength(32)]
    public string? PdfKey { get; set; }

    public long? PdfBytes { get; set; }
}

public enum SickListKind
{
    [Display(Name = "Sick")]
    Sick = 0,

    [Display(Name = "Shut-in")]
    ShutIn = 1,
}

/// <summary>
/// A person on the members-only sick and shut-in list. No health details are stored. The person may
/// have a site account (linked for their profile photo) or not. One active entry per person.
/// </summary>
public class SickListEntry : EditableContent
{
    [MaxLength(100)]
    public string PersonName { get; set; } = "";

    /// <summary>Optional linked account; its approved profile photo is shown on the card.</summary>
    [MaxLength(450)]
    public string? UserId { get; set; }

    public SickListKind Kind { get; set; }

    /// <summary>Where members can mail cards (home, care facility).</summary>
    [MaxLength(300)]
    public string? SendCardsTo { get; set; }

    /// <summary>Short, non-medical note, e.g. "Would love a phone call".</summary>
    [MaxLength(300)]
    public string? Note { get; set; }

    /// <summary>Leaders are reminded to check the entry on this date.</summary>
    public DateOnly ReviewOn { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Identifies the person (account or normalized name); unique among active entries.</summary>
    [MaxLength(460)]
    public string PersonKey { get; set; } = "";
}

/// <summary>A captioned photo in the gallery under the pastor section on the home page.</summary>
public class GalleryPhoto : EditableContent, IHasCardImage
{
    /// <summary>WebP in the image store (Gallery photo slot size).</summary>
    [MaxLength(32)]
    public string? ImageKey { get; set; }

    /// <summary>Shown under the photo and used as its description for screen readers.</summary>
    [MaxLength(200)]
    public string? Caption { get; set; }

    /// <summary>Lower numbers show first; ties show newest first.</summary>
    public int SortOrder { get; set; }

    string? IHasCardImage.ImageAlt
    {
        get => Caption;
        set => Caption = value;
    }
}

public enum PrayerAudience
{
    [Display(Name = "The church family (members)")]
    Church = 0,

    [Display(Name = "The pastor only")]
    PastorOnly = 1,
}

/// <summary>
/// A prayer request shared by a member. Church requests are seen by all members; pastor-only ones by
/// the pastor and the person who wrote them. The text is never copied into the audit log.
/// </summary>
public class PrayerRequest : EditableContent, IPrivateAuditValues
{
    /// <summary>Who or what to pray for, e.g. "My mother" (optional).</summary>
    [MaxLength(100)]
    public string? Subject { get; set; }

    [MaxLength(1000)]
    public string Body { get; set; } = "";

    public PrayerAudience Audience { get; set; }

    /// <summary>When false, other members see "A member of our church family" instead of the name.</summary>
    public bool ShowName { get; set; } = true;

    [MaxLength(450)]
    public string SubmittedByUserId { get; set; } = "";

    [MaxLength(120)]
    public string SubmittedByName { get; set; } = "";

    /// <summary>Set by the writer (or the pastor) when the prayer has been answered.</summary>
    public bool IsAnswered { get; set; }
}

/// <summary>Head count for one service on one date (one record per service per date).</summary>
public class AttendanceRecord : EditableContent
{
    public DateOnly ServiceDate { get; set; }

    /// <summary>One of the services listed in Site settings, e.g. "Sunday School".</summary>
    [MaxLength(80)]
    public string ServiceName { get; set; } = "";

    public int Count { get; set; }

    /// <summary>First-time visitors among <see cref="Count"/> (optional).</summary>
    public int? Visitors { get; set; }

    [MaxLength(200)]
    public string? Note { get; set; }
}

public enum FinanceKind
{
    [Display(Name = "Income")]
    Income = 0,

    [Display(Name = "Expense")]
    Expense = 1,
}

/// <summary>
/// A line on the monthly report, e.g. "Utilities", or "Electric" under it (two levels at most).
/// Salaries are listed by position ("Pastor", "Secretary"), never by a person's name.
/// </summary>
public class FinanceCategory : EditableContent
{
    [MaxLength(80)]
    public string Name { get; set; } = "";

    /// <summary>The group this line belongs to (a top-level category), or null for a top-level one.</summary>
    public int? ParentId { get; set; }

    /// <summary>Children always have their group's kind.</summary>
    public FinanceKind Kind { get; set; }

    public int SortOrder { get; set; }

    /// <summary>Inactive categories are left off new months but stay on months that used them.</summary>
    public bool IsActive { get; set; } = true;
}

/// <summary>A bank account whose month-end balance is reported. Account numbers are never stored.</summary>
public class FinanceAccount : EditableContent
{
    [MaxLength(80)]
    public string Name { get; set; } = "";

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>One month of the financial report (Month = first day of the month), draft until published.</summary>
public class FinanceMonth : EditableContent
{
    public DateOnly Month { get; set; }

    public bool IsPublished { get; set; }

    /// <summary>First time it was published.</summary>
    public DateTime? PublishedUtc { get; set; }

    /// <summary>Last time figures changed after it was published (shown to members as "Revised").</summary>
    public DateTime? RevisedUtc { get; set; }

    /// <summary>Optional note to members, e.g. "Roof repair paid from the building fund".</summary>
    [MaxLength(1000)]
    public string? Note { get; set; }
}

/// <summary>Actual (and optional budget) for one category in one month. Changes are audited on the month.</summary>
public class FinanceEntry
{
    public int Id { get; set; }

    public int FinanceMonthId { get; set; }

    public int CategoryId { get; set; }

    public decimal? Actual { get; set; }

    public decimal? Budget { get; set; }
}

/// <summary>Month-end balance of one account. Changes are audited on the month.</summary>
public class FinanceBalance
{
    public int Id { get; set; }

    public int FinanceMonthId { get; set; }

    public int AccountId { get; set; }

    public decimal Balance { get; set; }
}

/// <summary>
/// A record added by Admin → Sample content, so it can be removed again before going live
/// (real content is never listed here).
/// </summary>
public class SampleRecord
{
    public int Id { get; set; }

    /// <summary>Entity class name, e.g. "NewsPost".</summary>
    [MaxLength(64)]
    public string EntityType { get; set; } = "";

    [MaxLength(450)]
    public string EntityKey { get; set; } = "";

    public DateTime CreatedUtc { get; set; }
}

/// <summary>Where a gift goes: Tithes, Building fund, Missions...</summary>
public class GivingFund : EditableContent
{
    [MaxLength(80)]
    public string Name { get; set; } = "";

    public int SortOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// Someone who gives. Most givers have no website account, so this is separate from users:
/// name and address for the year-end statement, and an optional envelope number.
/// </summary>
public class Giver : EditableContent
{
    [MaxLength(120)]
    public string Name { get; set; } = "";

    /// <summary>Unique when set.</summary>
    [MaxLength(20)]
    public string? EnvelopeNumber { get; set; }

    [MaxLength(200)]
    public string? AddressLine1 { get; set; }

    [MaxLength(200)]
    public string? AddressLine2 { get; set; }

    [MaxLength(100)]
    public string? City { get; set; }

    [MaxLength(50)]
    public string? State { get; set; }

    [MaxLength(20)]
    public string? PostalCode { get; set; }

    [MaxLength(256)]
    public string? Email { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }

    public bool IsActive { get; set; } = true;
}

public enum GiftMethod
{
    [Display(Name = "Cash")]
    Cash = 0,

    [Display(Name = "Check")]
    Check = 1,

    [Display(Name = "Online")]
    Online = 2,

    [Display(Name = "Other")]
    Other = 3,
}

/// <summary>One bank deposit (usually a Sunday's collection) and the gifts counted into it.</summary>
public class Deposit : EditableContent
{
    public DateOnly DepositDate { get; set; }

    /// <summary>The total on the bank deposit slip, to check the gifts add up.</summary>
    public decimal? SlipTotal { get; set; }

    [MaxLength(300)]
    public string? Note { get; set; }

    /// <summary>Closed deposits can't be changed (reopen first).</summary>
    public bool IsClosed { get; set; }
}

/// <summary>One gift line in a deposit. Changes are audited against the deposit.</summary>
public class Gift
{
    public int Id { get; set; }

    public int DepositId { get; set; }

    /// <summary>Null for loose cash with no name.</summary>
    public int? GiverId { get; set; }

    public int FundId { get; set; }

    public GiftMethod Method { get; set; }

    [MaxLength(20)]
    public string? CheckNumber { get; set; }

    public decimal Amount { get; set; }

    /// <summary>One-time key from the form row: sending the same form twice never adds the gift twice.</summary>
    public Guid RequestId { get; set; }
}

/// <summary>One event in the church's story ("1903: First services held in a brush arbor").</summary>
public class HistoryMilestone : EditableContent
{
    public int Year { get; set; }

    [MaxLength(120)]
    public string Title { get; set; } = "";

    /// <summary>Plain text, blank lines between paragraphs.</summary>
    [MaxLength(2000)]
    public string? Details { get; set; }
}

public enum HistoryGroup
{
    [Display(Name = "Founders")]
    Founder = 0,

    [Display(Name = "Pastors through the years")]
    Pastor = 1,

    [Display(Name = "Other faithful servants")]
    Other = 2,
}

/// <summary>A founder, past pastor or other person in the church's story. Shown with initials, no photo.</summary>
public class HistoryPerson : EditableContent
{
    [MaxLength(120)]
    public string Name { get; set; } = "";

    public HistoryGroup Group { get; set; }

    /// <summary>e.g. "Founding pastor", "Founding deacon".</summary>
    [MaxLength(120)]
    public string? Role { get; set; }

    /// <summary>Free text such as "1903–1931" or "from 1903".</summary>
    [MaxLength(40)]
    public string? Years { get; set; }

    [MaxLength(2000)]
    public string? Bio { get; set; }

    public int SortOrder { get; set; }
}
