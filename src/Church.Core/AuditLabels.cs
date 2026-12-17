using System.Text.RegularExpressions;

namespace Church.Core;

/// <summary>Plain-language names for audit log record types and fields ("NewsPost" → "News post").</summary>
public static partial class AuditLabels
{
    private static readonly Dictionary<string, string> Entities = new(StringComparer.Ordinal)
    {
        ["ApplicationUser"] = "User",
        ["AttendanceRecord"] = "Attendance",
        ["ChurchEvent"] = "Event",
        ["GalleryPhoto"] = "Gallery photo",
        ["NewsPost"] = "News post",
        ["FinanceMonth"] = "Finance month",
        ["FinanceCategory"] = "Finance category",
        ["FinanceAccount"] = "Bank account",
        ["GivingFund"] = "Giving fund",
        ["HistoryMilestone"] = "Timeline event",
        ["HistoryPerson"] = "Church history person",
        ["Giver"] = "Giver",
        ["Deposit"] = "Deposit",
        ["PrayerRequest"] = "Prayer request",
        ["ScriptureVerse"] = "Bible verse",
        ["SickListEntry"] = "Sick and shut-in",
        ["SiteImage"] = "Site image",
        ["SitePage"] = "Page",
        ["SiteSettings"] = "Site settings",
        ["VisitorMessage"] = "Visitor message",
        ["WeeklyProgram"] = "Weekly program",
    };

    private static readonly Dictionary<string, string> Fields = new(StringComparer.Ordinal)
    {
        ["(created)"] = "Added",
        ["(deleted)"] = "Deleted",
        ["ImageKey"] = "Picture",
        ["ImageAlt"] = "Picture description",
        ["PdfKey"] = "PDF",
        ["PdfBytes"] = "PDF size",
        ["FileKey"] = "Picture",
        ["SortOrder"] = "Position",
        ["IsDraft"] = "Draft",
        ["IsPinned"] = "Pinned",
        ["IsActive"] = "On the list",
        ["PublishUtc"] = "Show from",
        ["ExpireUtc"] = "Hide after",
        ["StartUtc"] = "Starts",
        ["PastorAbout"] = "About the pastor",
        ["MemberCount"] = "Number of members",
        ["YouTubeUrl"] = "YouTube link",
        ["YouTubeChannelId"] = "YouTube channel ID",
        ["TikTokUrl"] = "TikTok",
        ["XUrl"] = "X (Twitter)",
        ["Email"] = "Email",
        ["PhotoKey"] = "Profile photo",
        ["ListInDirectory"] = "Listed in directory",
        ["DirectoryShowPhone"] = "Phone in directory",
        ["DirectoryShowEmail"] = "Email in directory",
        ["IsAnswered"] = "Answered",
        ["IsPublished"] = "Published",
        ["RevisedUtc"] = "Revised",
        ["DepositDate"] = "Date",
        ["FoundedYear"] = "Year founded",
        ["HistorySummary"] = "Our story in brief",
        ["SlipTotal"] = "Slip total",
        ["IsClosed"] = "Closed",
        ["EnvelopeNumber"] = "Envelope number",
        ["ParentId"] = "Group",
        ["ShowName"] = "Show name",
        ["Count"] = "Attendance",
        ["Visitors"] = "First-time visitors",
    };

    public static string Entity(string type) => Entities.TryGetValue(type, out var label) ? label : Humanize(type);

    /// <summary>Field names that already read as words (e.g. "Electric (Utilities): actual") are shown as they are.</summary>
    public static string Field(string field) =>
        Fields.TryGetValue(field, out var label) ? label : field.Contains(' ', StringComparison.Ordinal) ? field : Humanize(field);

    /// <summary>"ServiceTimes" → "Service times", "FacebookUrl" → "Facebook", "ReviewOn" → "Review on".</summary>
    public static string Humanize(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var words = WordPattern().Matches(name).Select(m => m.Value).ToList();
        if (words.Count > 1 && words[^1] is "Url" or "Utc")
        {
            words.RemoveAt(words.Count - 1);
        }

        if (words.Count == 0)
        {
            return name;
        }

        return string.Join(" ", words.Select((w, i) => i == 0 || IsAcronym(w) ? w : w.ToLowerInvariant()));
    }

    private static bool IsAcronym(string word) => word.Length > 1 && word.All(char.IsUpper);

    [GeneratedRegex("[A-Z]{2,}(?=[A-Z][a-z]|\\b|[0-9])|[A-Z]?[a-z]+|[A-Z]+|[0-9]+")]
    private static partial Regex WordPattern();
}
