using System.Text.RegularExpressions;

namespace Church.Core.Content;

/// <summary>A run of text; <see cref="Url"/> is set when the run is a web address to link.</summary>
public sealed record TextSegment(string Text, string? Url);

/// <summary>
/// Turns plain text typed by leaders into paragraphs, lines and links — no HTML is ever accepted, so
/// nothing typed can inject markup. Views render each segment HTML-encoded.
/// </summary>
public static partial class TextFormatter
{
    /// <summary>Paragraphs (split on blank lines) → lines → segments.</summary>
    public static IReadOnlyList<IReadOnlyList<IReadOnlyList<TextSegment>>> Format(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        return BlankLines().Split(text.ReplaceLineEndings("\n").Trim())
            .Select(p => (IReadOnlyList<IReadOnlyList<TextSegment>>)p.Split('\n')
                .Select(line => Linkify(line.TrimEnd()))
                .ToList())
            .ToList();
    }

    public static IReadOnlyList<TextSegment> Linkify(string line)
    {
        var segments = new List<TextSegment>();
        var position = 0;
        foreach (Match match in WebAddress().Matches(line))
        {
            var url = match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', '"', '\'');
            if (url.Length == 0)
            {
                continue;
            }

            if (match.Index > position)
            {
                segments.Add(new TextSegment(line[position..match.Index], null));
            }

            var href = url.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + url : url;
            segments.Add(new TextSegment(url, href));
            position = match.Index + url.Length;
        }

        if (position < line.Length)
        {
            segments.Add(new TextSegment(line[position..], null));
        }

        return segments;
    }

    /// <summary>Short plain-text excerpt (first paragraph, cut at a word boundary).</summary>
    public static string Excerpt(string? text, int maxLength = 200)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        var first = BlankLines().Split(text.ReplaceLineEndings("\n").Trim())[0].Replace('\n', ' ');
        if (first.Length <= maxLength)
        {
            return first;
        }

        var cut = first.LastIndexOf(' ', maxLength);
        return (cut > maxLength / 2 ? first[..cut] : first[..maxLength]).TrimEnd(',', ';', ':', ' ') + "…";
    }

    [GeneratedRegex(@"\n[ \t]*\n\s*")]
    private static partial Regex BlankLines();

    [GeneratedRegex(@"\b(?:https?://|www\.)[^\s<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex WebAddress();
}
