using System.Globalization;
using System.Reflection;
using Church.Core;
using Church.Data.Services;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Church.Web.FieldTracking;

/// <summary>
/// Per-form data for the field-change tracker: the original value of every field, plus optional
/// "last changed" audit text and concurrency-conflict values. Keys are full field names ("Input.ChurchName").
/// </summary>
public sealed class FieldTrackingData
{
    public const string ViewDataKey = "__FieldTracking";

    public Dictionary<string, string> Originals { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, string> LastChanges { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, string> Conflicts { get; } = new(StringComparer.Ordinal);

    /// <summary>"Jane Doe at Mar 4, 2026 2:05 PM" — who saved the conflicting version.</summary>
    public string? ConflictBy { get; set; }

    /// <summary>Originals are taken from <paramref name="original"/>'s public properties.</summary>
    public static FieldTrackingData From(object original, string prefix = "Input")
    {
        var data = new FieldTrackingData();
        foreach (var (name, value) in Flatten(original))
        {
            data.Originals[$"{prefix}.{name}"] = value;
        }

        return data;
    }

    /// <param name="fieldMap">Entity field → form field, where they differ (e.g. "PublishUtc" → "PublishLocal").</param>
    public FieldTrackingData WithLastChanges(
        IReadOnlyDictionary<string, FieldLastChange> changes,
        TimeZoneInfo zone,
        string prefix = "Input",
        IReadOnlyDictionary<string, string[]>? fieldMap = null)
    {
        foreach (var (field, change) in changes)
        {
            var text = $"{ChurchTime.Format(change.UtcTime, zone)} by {change.UserName ?? "unknown"}";
            var targets = fieldMap is not null && fieldMap.TryGetValue(field, out var mapped) ? mapped : [field];
            foreach (var target in targets)
            {
                // Keep the most recent change when several entity fields map to one form field.
                var key = $"{prefix}.{target}";
                if (!LastChanges.ContainsKey(key) || !lastChangeTimes.TryGetValue(key, out var seen) || seen < change.UtcTime)
                {
                    LastChanges[key] = text;
                    lastChangeTimes[key] = change.UtcTime;
                }
            }
        }

        return this;
    }

    private readonly Dictionary<string, DateTime> lastChangeTimes = new(StringComparer.Ordinal);

    /// <summary>
    /// After a concurrency conflict: originals become the values now saved, and each field where the
    /// saved value differs from what the user submitted is flagged with the saved value.
    /// </summary>
    public static FieldTrackingData ForConflict(
        object submitted, object current, ConflictInfo info, TimeZoneInfo zone, string prefix = "Input")
    {
        var data = From(current, prefix);
        var mine = Flatten(submitted).ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
        foreach (var (name, value) in Flatten(current))
        {
            if (mine.TryGetValue(name, out var submittedValue) && !Same(submittedValue, value))
            {
                data.Conflicts[$"{prefix}.{name}"] = value;
            }
        }

        var at = info.AtUtc is { } utc ? $" at {ChurchTime.Format(utc, zone)}" : "";
        data.ConflictBy = $"{info.ByName ?? "another user"}{at}";
        return data;
    }

    public static string Format(object? value) => value switch
    {
        null => "",
        bool b => b ? "true" : "false",
        Enum e => Convert.ToInt64(e, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture), // select option values are numbers
        TimeOnly t => t.ToString("HH:mm", CultureInfo.InvariantCulture),
        DateTime dt => dt.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    private static bool Same(string a, string b) =>
        string.Equals(a.Trim().ReplaceLineEndings("\n"), b.Trim().ReplaceLineEndings("\n"), StringComparison.Ordinal);

    private static IEnumerable<(string Name, string Value)> Flatten(object model)
    {
        foreach (var property in model.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanRead || property.GetIndexParameters().Length > 0 || property.PropertyType == typeof(byte[]))
            {
                continue;
            }

            var value = property.GetValue(model);
            if (value is System.Collections.IList list && value is not string)
            {
                for (var i = 0; i < list.Count; i++)
                {
                    if (list[i] is { } item)
                    {
                        foreach (var (name, inner) in Flatten(item))
                        {
                            yield return ($"{property.Name}[{i}].{name}", inner);
                        }
                    }
                }

                continue;
            }

            yield return (property.Name, Format(value));
        }
    }
}

public static class FieldTrackingViewDataExtensions
{
    public static void SetFieldTracking(this ViewDataDictionary viewData, FieldTrackingData data) =>
        viewData[FieldTrackingData.ViewDataKey] = data;
}
