using Church.Core.Entities;

namespace Church.Core.Content;

public sealed record MilestoneInfo(int Id, int Year, string Title, string? Details);

public sealed record HistoryPersonInfo(int Id, string Name, HistoryGroup Group, string? Role, string? Years, string? Bio, int SortOrder)
{
    public string Initials => SickList.Initials(Name);
}

/// <summary>Everything the Our story page shows.</summary>
public sealed record ChurchStory(
    int? FoundedYear,
    string? Summary,
    IReadOnlyList<MilestoneInfo> Milestones,
    IReadOnlyList<HistoryPersonInfo> People)
{
    /// <summary>Hidden from visitors (menu, home page, sitemap) until something is entered.</summary>
    public bool HasContent => FoundedYear is not null || !string.IsNullOrWhiteSpace(Summary) || Milestones.Count > 0 || People.Count > 0;

    public IEnumerable<IGrouping<HistoryGroup, HistoryPersonInfo>> Groups =>
        People.GroupBy(p => p.Group).OrderBy(g => g.Key);
}

public static class ChurchHistory
{
    /// <summary>Address of the public page. Leader-written About pages can't use this slug.</summary>
    public const string Slug = "our-story";

    public const string Url = "/about/" + Slug;

    public const int EarliestYear = 1600;

    /// <summary>"Serving Mobile since 1903" / "Founded in 1903" / null.</summary>
    public static string? Since(int? foundedYear, string? city) =>
        foundedYear is not int year ? null
        : string.IsNullOrWhiteSpace(city) ? $"Founded in {year}"
        : $"Serving {city.Trim()} since {year}";

    /// <summary>Whole years since founding: 123 in 2026 for 1903; null when not set or in the future.</summary>
    public static int? YearsOfWorship(int? foundedYear, int currentYear) =>
        foundedYear is int year && year <= currentYear ? currentYear - year : null;

    /// <summary>"A", "A and B", "A, B and C".</summary>
    public static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        0 => "",
        1 => names[0],
        _ => string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1],
    };

    public static string GroupName(HistoryGroup group) => group switch
    {
        HistoryGroup.Founder => "Founders",
        HistoryGroup.Pastor => "Pastors through the years",
        _ => "Other faithful servants",
    };

    public static bool IsValidYear(int year, int currentYear) => year >= EarliestYear && year <= currentYear;
}
