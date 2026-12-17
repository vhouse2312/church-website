using Church.Core.Entities;

namespace Church.Core.Content;

/// <summary>Rules for the attendance list: which services can be counted, and how dates are labeled.</summary>
public static class Attendance
{
    /// <summary>Used when Site settings lists no services.</summary>
    public const string DefaultService = "Worship service";

    public const int MaxServiceNameLength = 80;

    /// <summary>Services from Site settings (one per line), trimmed, without duplicates; never empty.</summary>
    public static IReadOnlyList<string> Services(string? text)
    {
        var services = (text ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.Length > MaxServiceNameLength ? s[..MaxServiceNameLength].TrimEnd() : s)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return services.Count > 0 ? services : [DefaultService];
    }

    /// <summary>The Sunday on or before <paramref name="today"/>.</summary>
    public static DateOnly MostRecentSunday(DateOnly today) => today.AddDays(-(int)today.DayOfWeek);

    /// <summary>"Today", "Last Sunday", or "Sunday, December 7" for older dates.</summary>
    public static string DateLabel(DateOnly date, DateOnly today)
    {
        if (date == today)
        {
            return "Today";
        }

        if (date.DayOfWeek == DayOfWeek.Sunday && date < today && date >= today.AddDays(-7))
        {
            return "Last Sunday";
        }

        return ChurchTime.FormatLongDate(date);
    }

    /// <summary>For a sentence: "today", "last Sunday" or "on Sunday, December 7".</summary>
    public static string WhenPhrase(DateOnly date, DateOnly today) => DateLabel(date, today) switch
    {
        "Today" => "today",
        "Last Sunday" => "last Sunday",
        var label => "on " + label,
    };

    public static string DuplicateMessage(string serviceName, DateOnly date) =>
        $"{serviceName} on {ChurchTime.FormatLongDate(date)} is already entered. Edit that entry instead.";
}

/// <summary>Who may see and change a prayer request.</summary>
public static class PrayerRules
{
    public const string HiddenName = "A member of our church family";

    public static bool CanSee(PrayerAudience audience, string submittedBy, string viewerId, bool viewerIsPastor) =>
        audience == PrayerAudience.Church || submittedBy == viewerId || viewerIsPastor;

    /// <summary>Only the person who wrote a request can change its words.</summary>
    public static bool CanEdit(string submittedBy, string viewerId) => submittedBy == viewerId;

    /// <summary>The writer can remove it; so can leaders (church requests) or the pastor (pastor-only ones).</summary>
    public static bool CanRemove(PrayerAudience audience, string submittedBy, string viewerId, bool viewerIsPastor, bool viewerManagesContent) =>
        submittedBy == viewerId || (audience == PrayerAudience.Church ? viewerManagesContent || viewerIsPastor : viewerIsPastor);

    /// <summary>The name other members see. The writer and the pastor always see the real name.</summary>
    public static string DisplayName(bool showName, string name, bool viewerSeesNames) =>
        showName || viewerSeesNames ? name : HiddenName;
}
