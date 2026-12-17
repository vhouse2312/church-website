using System.Globalization;
using System.Text;
using Church.Core.Entities;

namespace Church.Core.Content;

public sealed record FinanceCategoryInfo(int Id, int? ParentId, string Name, FinanceKind Kind, int SortOrder, bool IsActive);

public sealed record FinanceAmount(int CategoryId, decimal? Actual, decimal? Budget);

public sealed record FinanceAccountInfo(int Id, string Name, int SortOrder, bool IsActive);

/// <summary>A report line: a category with its own amounts plus its children's (rolled up).</summary>
public sealed record FinanceLine(int CategoryId, string Name, FinanceKind Kind, decimal Actual, decimal? Budget, IReadOnlyList<FinanceLine> Children)
{
    /// <summary>Budget minus actual: positive = under budget (expenses) or short of budget (income).</summary>
    public decimal? Remaining => Budget is { } budget ? budget - Actual : null;
}

public static class FinanceRules
{
    public const decimal MaxAmount = 99_999_999.99m;

    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("en-US");

    public static DateOnly MonthOf(DateOnly date) => new(date.Year, date.Month, 1);

    public static string MonthName(DateOnly month) => month.ToString("MMMM yyyy", Culture);

    public static string ShortMonth(DateOnly month) => month.ToString("MMM yyyy", Culture);

    /// <summary>"$1,234.56", "-$12.00".</summary>
    public static string Money(decimal value) => value.ToString("C", Culture);

    /// <summary>"yyyy-MM" for addresses (/members/finance?month=2026-11).</summary>
    public static string MonthKey(DateOnly month) => month.ToString("yyyy-MM", CultureInfo.InvariantCulture);

    public static DateOnly? ParseMonthKey(string? value) =>
        DateOnly.TryParseExact((value ?? "") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    /// <summary>"Electric (Utilities)" for a child, "Utilities" for a top-level category.</summary>
    public static string Label(FinanceCategoryInfo category, IReadOnlyDictionary<int, FinanceCategoryInfo> all) =>
        category.ParentId is int parent && all.TryGetValue(parent, out var group) ? $"{category.Name} ({group.Name})" : category.Name;

    /// <summary>Top-level categories (income first), each followed by its children, in their set order.</summary>
    public static IReadOnlyList<FinanceCategoryInfo> Ordered(IEnumerable<FinanceCategoryInfo> categories)
    {
        var list = categories.ToList();
        var result = new List<FinanceCategoryInfo>();
        foreach (var top in list.Where(c => c.ParentId is null).OrderBy(c => c.Kind).ThenBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase))
        {
            result.Add(top);
            result.AddRange(list.Where(c => c.ParentId == top.Id).OrderBy(c => c.SortOrder).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase));
        }

        return result;
    }

    /// <summary>
    /// The report tree. Top-level lines add up their own amounts and their children's. Lines with
    /// no actual and no budget are left out unless <paramref name="includeEmpty"/>.
    /// </summary>
    public static IReadOnlyList<FinanceLine> Build(IEnumerable<FinanceCategoryInfo> categories, IEnumerable<FinanceAmount> amounts, bool includeEmpty = false)
    {
        var byCategory = amounts.GroupBy(a => a.CategoryId).ToDictionary(g => g.Key, g => g.Last());
        var ordered = Ordered(categories);
        var lines = new List<FinanceLine>();
        foreach (var top in ordered.Where(c => c.ParentId is null))
        {
            var children = ordered.Where(c => c.ParentId == top.Id)
                .Select(c => Line(c, byCategory.GetValueOrDefault(c.Id), []))
                .Where(l => includeEmpty || HasAmount(l))
                .ToList();
            var line = Line(top, byCategory.GetValueOrDefault(top.Id), children);
            if (includeEmpty || HasAmount(line))
            {
                lines.Add(line);
            }
        }

        return lines;
    }

    public static decimal Total(IEnumerable<FinanceLine> lines, FinanceKind kind) =>
        lines.Where(l => l.Kind == kind).Sum(l => l.Actual);

    public static decimal? BudgetTotal(IEnumerable<FinanceLine> lines, FinanceKind kind)
    {
        var budgets = lines.Where(l => l.Kind == kind && l.Budget is not null).Select(l => l.Budget!.Value).ToList();
        return budgets.Count == 0 ? null : budgets.Sum();
    }

    /// <summary>Amounts are kept to the cent.</summary>
    public static decimal? Cents(decimal? value) => value is { } v ? decimal.Round(v, 2, MidpointRounding.AwayFromZero) : null;

    /// <summary>Reads "$1,234.56", "1234.5", "(45.00)" or "-45". Empty → null (no value).</summary>
    public static bool TryParseAmount(string? text, out decimal? value)
    {
        value = null;
        var s = (text ?? "").Trim();
        if (s.Length == 0)
        {
            return true;
        }

        var negative = s.StartsWith('(') && s.EndsWith(')');
        if (negative)
        {
            s = s[1..^1];
        }

        s = s.Replace("$", "", StringComparison.Ordinal).Replace(",", "", StringComparison.Ordinal).Trim();
        if (!decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed)
            || Math.Abs(parsed) > MaxAmount)
        {
            return false;
        }

        value = Cents(negative ? -parsed : parsed);
        return true;
    }

    /// <summary>A common starting list (generic; leaders rename, add or turn off lines on screen).</summary>
    public static readonly IReadOnlyList<(string Name, FinanceKind Kind, string[] Children)> StarterCategories =
    [
        ("Tithes", FinanceKind.Income, []),
        ("Offerings", FinanceKind.Income, []),
        ("Building fund", FinanceKind.Income, []),
        ("Other income", FinanceKind.Income, []),
        ("Salaries", FinanceKind.Expense, ["Pastor", "Secretary", "Musician", "Custodian"]),
        ("Utilities", FinanceKind.Expense, ["Electric", "Water", "Gas", "Phone and internet"]),
        ("Building and grounds", FinanceKind.Expense, ["Repairs", "Insurance", "Mortgage or rent"]),
        ("Ministries", FinanceKind.Expense, ["Missions", "Benevolence", "Youth"]),
        ("Office and supplies", FinanceKind.Expense, []),
    ];

    private static FinanceLine Line(FinanceCategoryInfo category, FinanceAmount? own, IReadOnlyList<FinanceLine> children)
    {
        var actual = (own?.Actual ?? 0) + children.Sum(c => c.Actual);
        var budgets = children.Where(c => c.Budget is not null).Select(c => c.Budget!.Value).ToList();
        if (own?.Budget is { } ownBudget)
        {
            budgets.Add(ownBudget);
        }

        return new FinanceLine(category.Id, category.Name, category.Kind, actual, budgets.Count == 0 ? null : budgets.Sum(), children);
    }

    private static bool HasAmount(FinanceLine line) => line.Actual != 0 || line.Budget is not null || line.Children.Count > 0;
}

/// <summary>One row of a CSV import that could not be used, with its line number in the file.</summary>
public sealed record FinanceCsvError(int Row, string Message);

public sealed record FinanceCsvResult(
    IReadOnlyDictionary<int, (decimal? Actual, decimal? Budget)> Lines,
    IReadOnlyDictionary<int, decimal> Balances,
    IReadOnlyList<FinanceCsvError> Errors);

/// <summary>
/// Reads a month from a spreadsheet saved as CSV. Columns: Line, Actual, Budget (optional). A line is a
/// category ("Electric", or "Utilities / Electric" when the name is used twice) or "Balance: account name".
/// A first row starting with "Line" or "Category" is a header and is skipped.
/// </summary>
public static class FinanceCsv
{
    public const int MaxRows = 500;

    public static FinanceCsvResult Parse(string text, IReadOnlyList<FinanceCategoryInfo> categories, IReadOnlyList<FinanceAccountInfo> accounts)
    {
        var lines = new Dictionary<int, (decimal?, decimal?)>();
        var balances = new Dictionary<int, decimal>();
        var errors = new List<FinanceCsvError>();
        var byId = categories.ToDictionary(c => c.Id);
        var hasChildren = categories.Where(c => c.ParentId is not null).Select(c => c.ParentId!.Value).ToHashSet();

        var rows = text.ReplaceLineEndings("\n").Split('\n');
        if (rows.Length > MaxRows)
        {
            return new FinanceCsvResult(lines, balances, [new FinanceCsvError(0, $"The file has more than {MaxRows} rows.")]);
        }

        for (var i = 0; i < rows.Length; i++)
        {
            var rowNumber = i + 1;
            // Cells pasted straight from a spreadsheet are separated by tabs.
            var cells = rows[i].Contains('\t', StringComparison.Ordinal) ? rows[i].Split('\t').ToList() : SplitRow(rows[i]);
            if (cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var name = cells[0].Trim();
            if (i == 0 && (name.Equals("Line", StringComparison.OrdinalIgnoreCase) || name.Equals("Category", StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            if (!FinanceRules.TryParseAmount(cells.ElementAtOrDefault(1), out var actual) || !FinanceRules.TryParseAmount(cells.ElementAtOrDefault(2), out var budget))
            {
                errors.Add(new FinanceCsvError(rowNumber, $"\"{name}\": the amount isn't a number (use 1234.56)."));
                continue;
            }

            if (name.StartsWith("Balance:", StringComparison.OrdinalIgnoreCase))
            {
                var accountName = name["Balance:".Length..].Trim();
                var account = accounts.FirstOrDefault(a => a.Name.Equals(accountName, StringComparison.OrdinalIgnoreCase));
                if (account is null)
                {
                    errors.Add(new FinanceCsvError(rowNumber, $"No bank account is called \"{accountName}\"."));
                }
                else if (actual is null)
                {
                    errors.Add(new FinanceCsvError(rowNumber, $"\"{name}\" has no balance."));
                }
                else if (!balances.TryAdd(account.Id, actual.Value))
                {
                    errors.Add(new FinanceCsvError(rowNumber, $"\"{name}\" is in the file twice."));
                }

                continue;
            }

            var matches = Match(name, categories, byId);
            if (matches.Count == 0)
            {
                errors.Add(new FinanceCsvError(rowNumber, $"No category is called \"{name}\". Add it under Categories first, or fix the spelling."));
            }
            else if (matches.Count > 1)
            {
                errors.Add(new FinanceCsvError(rowNumber, $"\"{name}\" is in more than one group. Write it as \"Group / {name}\"."));
            }
            else if (hasChildren.Contains(matches[0].Id))
            {
                errors.Add(new FinanceCsvError(rowNumber, $"\"{name}\" is a group. Put amounts on the lines under it."));
            }
            else if (actual is null && budget is null)
            {
                errors.Add(new FinanceCsvError(rowNumber, $"\"{name}\" has no amount."));
            }
            else if (!lines.TryAdd(matches[0].Id, (actual, budget)))
            {
                errors.Add(new FinanceCsvError(rowNumber, $"\"{name}\" is in the file twice."));
            }
        }

        return new FinanceCsvResult(lines, balances, errors);
    }

    private static List<FinanceCategoryInfo> Match(string name, IReadOnlyList<FinanceCategoryInfo> categories, IReadOnlyDictionary<int, FinanceCategoryInfo> byId)
    {
        var parts = name.Split(['/', '>'], 2, StringSplitOptions.TrimEntries);
        if (parts.Length == 2)
        {
            return categories.Where(c => c.Name.Equals(parts[1], StringComparison.OrdinalIgnoreCase)
                && c.ParentId is int p && byId[p].Name.Equals(parts[0], StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return categories.Where(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>Splits one CSV row; handles "quoted, values" and doubled quotes.</summary>
    internal static List<string> SplitRow(string row)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < row.Length; i++)
        {
            var c = row[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < row.Length && row[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else
            {
                cell.Append(c);
            }
        }

        cells.Add(cell.ToString());
        return cells;
    }
}
