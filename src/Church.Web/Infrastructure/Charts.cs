using System.Text.Json;

namespace Church.Web.Infrastructure;

/// <summary>One line or set of bars. Null values are gaps.</summary>
public sealed record ChartSeries(string Name, IReadOnlyList<int?> Data);

/// <summary>
/// What wwwroot/js/charts.js draws on a &lt;canvas data-chart="..."&gt;. Passed as JSON in an attribute
/// (strict CSP: no inline scripts). Colors are assigned there, in a fixed order.
/// </summary>
public sealed record ChartData(string Type, IReadOnlyList<string> Labels, IReadOnlyList<ChartSeries> Series, string ValueLabel)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Options);
}
