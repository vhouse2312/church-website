namespace Church.Core.Content;

/// <summary>One line of an order of service. <see cref="Detail"/> is null when the line has no "Item: detail" split.</summary>
public sealed record ProgramLine(string Item, string? Detail);

public static class ProgramFormatter
{
    /// <summary>
    /// Splits typed order-of-service text into lines. A line splits at the first ": " (colon and space),
    /// so times like 9:30 stay whole. Blank lines are skipped.
    /// </summary>
    public static IReadOnlyList<ProgramLine> ParseOrder(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var lines = new List<ProgramLine>();
        foreach (var raw in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var split = line.IndexOf(": ", StringComparison.Ordinal);
            if (split > 0 && split < line.Length - 2)
            {
                lines.Add(new ProgramLine(line[..split].Trim(), line[(split + 2)..].Trim()));
            }
            else
            {
                lines.Add(new ProgramLine(line.TrimEnd(':'), null));
            }
        }

        return lines;
    }

    /// <summary>The next Sunday on or after <paramref name="today"/>.</summary>
    public static DateOnly NextSunday(DateOnly today) => today.AddDays((7 - (int)today.DayOfWeek) % 7);
}

public static class PdfFiles
{
    public const long MaxBytes = 15 * 1024 * 1024;

    /// <summary>True when the bytes start with the PDF signature "%PDF-".</summary>
    public static bool LooksLikePdf(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 5 && bytes[..5].SequenceEqual("%PDF-"u8);

    public static string SizeLabel(long bytes) =>
        bytes >= 1024 * 1024 ? $"{bytes / (1024.0 * 1024):0.#} MB" : $"{Math.Max(1, bytes / 1024)} KB";
}

public static class SickList
{
    public const int DefaultReviewDays = 30;

    public static string KindLabel(Church.Core.Entities.SickListKind kind) =>
        kind == Church.Core.Entities.SickListKind.ShutIn ? "Shut-in" : "Sick";

    /// <summary>
    /// The value that must be unique among active entries: the linked account if there is one,
    /// otherwise the name with case and extra spaces ignored.
    /// </summary>
    public static string PersonKey(string? userId, string personName) =>
        string.IsNullOrWhiteSpace(userId)
            ? "n:" + string.Join(' ', personName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToUpperInvariant()
            : "u:" + userId.Trim();

    /// <summary>Up to two initials for the card when there is no photo: "Mary Ann Smith" → "MS".</summary>
    public static string Initials(string personName)
    {
        var parts = personName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => char.IsLetter(p[0])).ToArray();
        return parts.Length switch
        {
            0 => "?",
            1 => char.ToUpperInvariant(parts[0][0]).ToString(),
            _ => $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[^1][0])}",
        };
    }
}
