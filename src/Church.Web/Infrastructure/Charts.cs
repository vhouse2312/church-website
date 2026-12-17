using System.Text.Json;

namespace Church.Web.Infrastructure;

/// <summary>One line or set of bars. Null values are gaps.</summary>
public sealed record ChartSeries(string Name, IReadOnlyList<decimal?> Data)
{
    public static ChartSeries Of(string name, IEnumerable<int?> data) => new(name, data.Select(v => (decimal?)v).ToList());
}

/// <summary>
/// What wwwroot/js/charts.js draws on a &lt;canvas data-chart="..."&gt;. Passed as JSON in an attribute
/// (strict CSP: no inline scripts). Colors are assigned there, in a fixed order.
/// </summary>
/// <param name="Horizontal">Bars run left to right (long category names stay readable on phones).</param>
/// <param name="Format">"number" or "currency" (US dollars).</param>
public sealed record ChartData(
    string Type,
    IReadOnlyList<string> Labels,
    IReadOnlyList<ChartSeries> Series,
    string ValueLabel,
    bool Horizontal = false,
    string Format = "number")
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, Options);
}
