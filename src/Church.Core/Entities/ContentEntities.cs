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
