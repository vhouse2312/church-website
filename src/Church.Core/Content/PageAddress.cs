using System.Text;
using Church.Core.Entities;

namespace Church.Core.Content;

/// <summary>Web addresses for leader-written pages: /about/our-pastor, /ministries/youth, /info/some-page.</summary>
public static class PageAddress
{
    public const int MaxSlugLength = 80;

    private static readonly Dictionary<PageSection, string> Paths = new()
    {
        [PageSection.About] = "about",
        [PageSection.Ministries] = "ministries",
        [PageSection.Connect] = "connect",
        [PageSection.Hidden] = "info",
    };

    /// <summary>Route constraint matching every section path.</summary>
    public const string SectionPattern = "^(about|ministries|connect|info)$";

    public static string SectionPath(PageSection section) => Paths[section];

    public static string SectionName(PageSection section) => section switch
    {
        PageSection.About => "About",
        PageSection.Ministries => "Ministries",
        PageSection.Connect => "Connect",
        _ => "Pages",
    };

    public static PageSection? ParseSection(string? path) =>
        Paths.FirstOrDefault(p => string.Equals(p.Value, path, StringComparison.OrdinalIgnoreCase)) is { Value: not null } match
            ? match.Key
            : null;

    public static string Url(PageSection section, string slug) => $"/{SectionPath(section)}/{slug}";

    /// <summary>Turns a title such as "Our Pastor & Family" into "our-pastor-family".</summary>
    public static string Slugify(string? text)
    {
        var sb = new StringBuilder();
        var dash = false;
        foreach (var c in (text ?? "").Normalize(NormalizationForm.FormD).ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (sb.Length + (dash && sb.Length > 0 ? 2 : 1) > MaxSlugLength)
                {
                    break;
                }

                if (dash && sb.Length > 0)
                {
                    sb.Append('-');
                }

                sb.Append(c);
                dash = false;
            }
            else if (char.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                dash = true;
            }
        }

        return sb.ToString().TrimEnd('-');
    }

    public static bool IsValidSlug(string? slug) =>
        !string.IsNullOrEmpty(slug) && slug.Length <= MaxSlugLength && Slugify(slug) == slug;
}
