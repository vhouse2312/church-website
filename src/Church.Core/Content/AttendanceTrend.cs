namespace Church.Core.Content;

public sealed record AttendancePoint(DateOnly Date, string Service, int Count, int? Visitors);

/// <summary>Figures for one service over the chosen period.</summary>
public sealed record ServiceSummary(string Service, int Times, int Average, int Highest, DateOnly HighestOn, int Latest, DateOnly LatestOn);

/// <summary>
/// Attendance arranged for the trend charts: one column per date that has any count, one row per
/// service (null where a service had no count that day), and first-time visitors per month.
/// </summary>
public sealed class AttendanceTrend
{
    private AttendanceTrend(
        IReadOnlyList<DateOnly> dates,
        IReadOnlyList<string> services,
        IReadOnlyDictionary<string, int?[]> counts,
        IReadOnlyList<DateOnly> months,
        IReadOnlyList<int> visitorsByMonth,
        IReadOnlyList<ServiceSummary> summaries)
    {
        Dates = dates;
        Services = services;
        this.counts = counts;
        Months = months;
        VisitorsByMonth = visitorsByMonth;
        Summaries = summaries;
    }

    private readonly IReadOnlyDictionary<string, int?[]> counts;

    public IReadOnlyList<DateOnly> Dates { get; }

    /// <summary>Services in Site settings order, then any others (renamed or removed since) by name.</summary>
    public IReadOnlyList<string> Services { get; }

    /// <summary>First day of each month in the period, oldest first.</summary>
    public IReadOnlyList<DateOnly> Months { get; }

    public IReadOnlyList<int> VisitorsByMonth { get; }

    public IReadOnlyList<ServiceSummary> Summaries { get; }

    public int TotalVisitors => VisitorsByMonth.Sum();

    public bool IsEmpty => Dates.Count == 0;

    /// <summary>Counts for one service, lined up with <see cref="Dates"/>.</summary>
    public IReadOnlyList<int?> CountsFor(string service) => counts.TryGetValue(service, out var values) ? values : [];

    public static AttendanceTrend Build(IEnumerable<AttendancePoint> points, IReadOnlyList<string> serviceOrder, DateOnly from, DateOnly to)
    {
        var list = points.Where(p => p.Date >= from && p.Date <= to).ToList();
        var dates = list.Select(p => p.Date).Distinct().Order().ToList();
        var present = list.Select(p => p.Service).Distinct(StringComparer.Ordinal).ToList();
        var services = serviceOrder.Where(s => present.Contains(s, StringComparer.Ordinal))
            .Concat(present.Where(s => !serviceOrder.Contains(s, StringComparer.Ordinal)).Order(StringComparer.Ordinal))
            .ToList();

        var index = dates.Select((d, i) => (d, i)).ToDictionary(x => x.d, x => x.i);
        var counts = services.ToDictionary(s => s, _ => new int?[dates.Count], StringComparer.Ordinal);
        foreach (var point in list)
        {
            counts[point.Service][index[point.Date]] = point.Count;
        }

        var months = new List<DateOnly>();
        for (var month = new DateOnly(from.Year, from.Month, 1); month <= to; month = month.AddMonths(1))
        {
            months.Add(month);
        }

        var visitors = months
            .Select(m => list.Where(p => p.Date.Year == m.Year && p.Date.Month == m.Month).Sum(p => p.Visitors ?? 0))
            .ToList();

        var summaries = services.Select(service =>
        {
            var rows = list.Where(p => p.Service == service).OrderBy(p => p.Date).ToList();
            var highest = rows.OrderByDescending(p => p.Count).ThenByDescending(p => p.Date).First();
            return new ServiceSummary(
                service,
                rows.Count,
                (int)Math.Round(rows.Average(p => p.Count), MidpointRounding.AwayFromZero),
                highest.Count,
                highest.Date,
                rows[^1].Count,
                rows[^1].Date);
        }).ToList();

        return new AttendanceTrend(dates, services, counts, months, visitors, summaries);
    }
}
