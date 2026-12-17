using System.Globalization;
using Church.Core.Entities;

namespace Church.Core.Content;

public sealed record FundInfo(int Id, string Name, int SortOrder, bool IsActive);

public sealed record GiverInfo(int Id, string Name, string? EnvelopeNumber, bool IsActive)
{
    /// <summary>"Jane Doe (#104)" — how a giver is shown in lists and the gift form.</summary>
    public string Label => EnvelopeNumber is null ? Name : $"{Name} (#{EnvelopeNumber})";
}

public sealed record GiftLine(int Id, int? GiverId, int FundId, GiftMethod Method, string? CheckNumber, decimal Amount, Guid RequestId);

public sealed record FundTotal(string Fund, decimal Amount, int Count);

/// <summary>Rules for giving records (individual gifts, deposits, year-end statements).</summary>
public static class GivingRules
{
    public const decimal MaxGift = 1_000_000m;

    public static readonly IReadOnlyList<string> StarterFunds = ["Tithes", "Offering", "Building fund", "Missions", "Benevolence"];

    /// <summary>Printed at the bottom of every year-end statement (US wording for tax receipts).</summary>
    public const string StatementNote =
        "No goods or services were provided in exchange for these contributions other than intangible religious benefits. Please keep this statement for your tax records.";

    public static string Money(decimal value) => FinanceRules.Money(value);

    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    /// <summary>"Jane Doe (#104), Tithes, check 1234: 50.00" — how a gift appears in the change history.</summary>
    public static string Describe(GiftLine gift, IReadOnlyDictionary<int, string> givers, IReadOnlyDictionary<int, string> funds)
    {
        var giver = gift.GiverId is int id && givers.TryGetValue(id, out var name) ? name : "No name";
        var fund = funds.GetValueOrDefault(gift.FundId, "Fund");
        var method = gift.Method switch
        {
            GiftMethod.Check => gift.CheckNumber is null ? "check" : $"check {gift.CheckNumber}",
            GiftMethod.Cash => "cash",
            GiftMethod.Online => "online",
            _ => "other",
        };
        return $"{giver}, {fund}, {method}: {gift.Amount.ToString("0.00", CultureInfo.InvariantCulture)}";
    }

    /// <summary>Totals by fund, in fund order.</summary>
    public static IReadOnlyList<FundTotal> ByFund(IEnumerable<GiftLine> gifts, IReadOnlyList<FundInfo> funds) =>
        gifts.GroupBy(g => g.FundId)
            .Select(g => (Fund: funds.FirstOrDefault(f => f.Id == g.Key), Total: new FundTotal(funds.FirstOrDefault(f => f.Id == g.Key)?.Name ?? "Fund", g.Sum(x => x.Amount), g.Count())))
            .OrderBy(x => x.Fund?.SortOrder ?? int.MaxValue).ThenBy(x => x.Total.Fund, StringComparer.CurrentCultureIgnoreCase)
            .Select(x => x.Total)
            .ToList();

    /// <summary>Totals by payment method (cash, checks...), for matching the deposit slip.</summary>
    public static IReadOnlyList<(GiftMethod Method, decimal Amount, int Count)> ByMethod(IEnumerable<GiftLine> gifts) =>
        gifts.GroupBy(g => g.Method).OrderBy(g => g.Key).Select(g => (g.Key, g.Sum(x => x.Amount), g.Count())).ToList();
}
