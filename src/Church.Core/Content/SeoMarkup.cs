using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;

namespace Church.Core.Content;

public sealed record SitemapEntry(string Url, DateTime? LastModifiedUtc = null);

/// <summary>Facts about the church for search engines (schema.org "Church").</summary>
public sealed record ChurchFacts(
    string Name,
    string Url,
    string? Description,
    string? Telephone,
    string? Email,
    string? StreetAddress,
    string? City,
    string? State,
    string? PostalCode,
    string? LogoUrl,
    string? ImageUrl,
    IReadOnlyList<string> SameAs,
    int? FoundingYear = null);

public static class SeoMarkup
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        // The default encoder escapes <, >, & and quotes, so the JSON can't close the <script> block.
        Encoder = JavaScriptEncoder.Default,
        WriteIndented = false,
    };

    /// <summary>XML sitemap (sitemaps.org 0.9) for absolute URLs.</summary>
    public static string Sitemap(IEnumerable<SitemapEntry> entries)
    {
        var sb = new StringBuilder();
        using (var writer = XmlWriter.Create(sb, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = false, Encoding = Encoding.UTF8 }))
        {
            writer.WriteStartElement("urlset", "http://www.sitemaps.org/schemas/sitemap/0.9");
            foreach (var entry in entries.DistinctBy(e => e.Url))
            {
                writer.WriteStartElement("url");
                writer.WriteElementString("loc", entry.Url);
                if (entry.LastModifiedUtc is { } modified)
                {
                    writer.WriteElementString("lastmod", modified.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                }

                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }

        // StringBuilder output is UTF-16; search engines expect the declaration to say UTF-8.
        return sb.ToString().Replace("encoding=\"utf-16\"", "encoding=\"utf-8\"", StringComparison.Ordinal);
    }

    public static string RobotsTxt(string sitemapUrl) =>
        "User-agent: *\n" +
        "Disallow: /account/\n" +
        "Disallow: /admin/\n" +
        "Disallow: /content/\n" +
        "Disallow: /site/\n" +
        "Disallow: /photos/\n" +
        $"Sitemap: {sitemapUrl}\n";

    /// <summary>JSON-LD for a &lt;script type="application/ld+json"&gt; block. Safe to insert as-is.</summary>
    public static string ChurchJsonLd(ChurchFacts facts)
    {
        var data = new Dictionary<string, object?>
        {
            ["@context"] = "https://schema.org",
            ["@type"] = "Church",
            ["name"] = facts.Name,
            ["url"] = facts.Url,
        };
        Add(data, "description", facts.Description);
        Add(data, "telephone", facts.Telephone);
        Add(data, "email", facts.Email);
        Add(data, "foundingDate", facts.FoundingYear?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Add(data, "logo", facts.LogoUrl);
        Add(data, "image", facts.ImageUrl ?? facts.LogoUrl);
        if (!string.IsNullOrWhiteSpace(facts.StreetAddress) || !string.IsNullOrWhiteSpace(facts.City))
        {
            var address = new Dictionary<string, object?> { ["@type"] = "PostalAddress" };
            Add(address, "streetAddress", facts.StreetAddress);
            Add(address, "addressLocality", facts.City);
            Add(address, "addressRegion", facts.State);
            Add(address, "postalCode", facts.PostalCode);
            data["address"] = address;
        }

        if (facts.SameAs.Count > 0)
        {
            data["sameAs"] = facts.SameAs;
        }

        return JsonSerializer.Serialize(data, JsonOptions);
    }

    private static void Add(Dictionary<string, object?> data, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            data[key] = value.Trim();
        }
    }
}
