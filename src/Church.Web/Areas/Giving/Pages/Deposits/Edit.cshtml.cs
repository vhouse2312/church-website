using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Church.Core;
using Church.Core.Content;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Church.Web.Areas.Giving.Pages.Deposits;

/// <summary>One deposit: the date, the slip total and a row per gift. Blank rows at the end take new gifts.</summary>
public class EditModel(GivingService giving, SiteSettingsService settings, AuditService audit) : PageModel
{
    public const int BlankRows = 8;

    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; }

    public int Id { get; private set; }

    public DepositDetail Detail { get; private set; } = null!;

    public IReadOnlyList<FundInfo> Funds { get; private set; } = [];

    public IReadOnlyList<SelectListItem> GiverOptions { get; private set; } = [];

    public IReadOnlyList<SelectListItem> FundOptions { get; private set; } = [];

    public IReadOnlyDictionary<int, string> GiverNames { get; private set; } = new Dictionary<int, string>();

    public string Title => $"Deposit, {Detail.Deposit.DepositDate.ToString("dddd, MMMM d, yyyy", ChurchTime.Culture)}";

    public sealed class InputModel
    {
        [Required, Display(Name = "Deposit date")]
        public DateOnly Date { get; set; }

        [Range(typeof(decimal), "0", "99999999", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true),
         Display(Name = "Deposit slip total (optional)")]
        public decimal? SlipTotal { get; set; }

        [StringLength(300), Display(Name = "Note")]
        public string? Note { get; set; }

        public List<GiftInput> Gifts { get; set; } = [];

        public static InputModel From(DepositDetail detail, int? defaultFund)
        {
            var input = new InputModel
            {
                Date = detail.Deposit.DepositDate,
                SlipTotal = detail.Deposit.SlipTotal,
                Note = detail.Deposit.Note,
                Gifts = detail.Gifts.Select(g => new GiftInput
                {
                    Id = g.Id,
                    RequestId = g.RequestId,
                    GiverId = g.GiverId,
                    FundId = g.FundId,
                    Method = g.Method,
                    CheckNumber = g.CheckNumber,
                    Amount = g.Amount,
                }).ToList(),
            };
            for (var i = 0; i < BlankRows; i++)
            {
                input.Gifts.Add(new GiftInput { RequestId = Guid.NewGuid(), FundId = defaultFund ?? 0, Method = GiftMethod.Check });
            }

            return input;
        }

        public DepositChanges ToChanges() => new(
            Date,
            SlipTotal,
            Note,
            Gifts.Select(g => new GiftChange(g.Id, g.GiverId, g.FundId, g.Method, g.CheckNumber, g.Amount, g.RequestId, g.Remove)).ToList());
    }

    public sealed class GiftInput
    {
        public int Id { get; set; }

        public Guid RequestId { get; set; }

        [Display(Name = "Giver")]
        public int? GiverId { get; set; }

        [Display(Name = "Fund")]
        public int FundId { get; set; }

        [Display(Name = "Method")]
        public GiftMethod Method { get; set; }

        [StringLength(20), Display(Name = "Check number")]
        public string? CheckNumber { get; set; }

        [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true), Display(Name = "Amount")]
        public decimal? Amount { get; set; }

        [Display(Name = "Remove")]
        public bool Remove { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(id, cancellationToken))
        {
            return NotFound();
        }

        RowVersion = Convert.ToBase64String(Detail.Deposit.RowVersion);
        Input = InputModel.From(Detail, Funds.FirstOrDefault(f => f.IsActive)?.Id);
        await TrackAsync(cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(id, cancellationToken))
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("../Index");
        }

        for (var i = 0; i < Input.Gifts.Count; i++)
        {
            var gift = Input.Gifts[i];
            if (gift.Amount is not null && !gift.Remove)
            {
                if (gift.Amount <= 0)
                {
                    ModelState.AddModelError($"Input.Gifts[{i}].Amount", "Enter an amount above zero, or leave it empty.");
                }

                if (!Funds.Any(f => f.Id == gift.FundId))
                {
                    ModelState.AddModelError($"Input.Gifts[{i}].FundId", "Choose a fund.");
                }
            }
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(cancellationToken);
            return Page();
        }

        var outcome = await giving.SaveDepositAsync(id, ContentPages.DecodeRowVersion(RowVersion), Input.ToChanges(), cancellationToken);
        if (outcome.Succeeded)
        {
            var saved = await giving.GetDepositAsync(id, cancellationToken);
            TempData["StatusMessage"] = saved is null
                ? "Saved."
                : $"Saved: {saved.Gifts.Count} {(saved.Gifts.Count == 1 ? "gift" : "gifts")}, {GivingRules.Money(saved.Total)}.";
            return RedirectToPage(new { id });
        }

        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            Detail = current;
            RowVersion = Convert.ToBase64String(current.Deposit.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            var now = InputModel.From(current, Funds.FirstOrDefault(f => f.IsActive)?.Id);
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, now, conflict, zone));
            return Page();
        }

        ModelState.AddModelError(string.Empty, string.Join(" ", outcome.Errors));
        await TrackAsync(cancellationToken);
        return Page();
    }

    public Task<IActionResult> OnPostCloseAsync(int id, CancellationToken cancellationToken) => SetClosedAsync(id, true, cancellationToken);

    public Task<IActionResult> OnPostReopenAsync(int id, CancellationToken cancellationToken) => SetClosedAsync(id, false, cancellationToken);

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await giving.DeleteDepositAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (!outcome.Succeeded)
        {
            TempData["ErrorMessage"] = outcome.Conflict is { } c ? $"Not deleted: {c.ByName} changed this deposit." : string.Join(" ", outcome.Errors);
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The deposit was deleted.";
        return RedirectToPage("../Index");
    }

    public string GiverName(int? giverId) =>
        giverId is int gid && GiverNames.TryGetValue(gid, out var name) ? name : "No name";

    public string FundName(int fundId) => Funds.FirstOrDefault(f => f.Id == fundId)?.Name ?? "Fund";

    private async Task<IActionResult> SetClosedAsync(int id, bool closed, CancellationToken cancellationToken)
    {
        var outcome = await giving.SetClosedAsync(id, ContentPages.DecodeRowVersion(RowVersion), closed, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = closed ? "The deposit is closed: its gifts can't be changed now." : "The deposit is open for changes again.";
        }
        else
        {
            TempData["ErrorMessage"] = outcome.Conflict is { } c
                ? $"{c.ByName} changed this deposit a moment ago. Check it, then try again."
                : string.Join(" ", outcome.Errors);
        }

        return RedirectToPage(new { id });
    }

    private async Task<bool> LoadAsync(int id, CancellationToken cancellationToken)
    {
        var detail = await giving.GetDepositAsync(id, cancellationToken);
        if (detail is null)
        {
            return false;
        }

        Id = id;
        Detail = detail;
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        var allFunds = await giving.FundsAsync(cancellationToken);
        var usedFunds = detail.Gifts.Select(g => g.FundId).ToHashSet();
        Funds = allFunds.Where(f => f.IsActive || usedFunds.Contains(f.Id)).ToList();
        FundOptions = Funds.Select(f => new SelectListItem(f.Name, f.Id.ToString(CultureInfo.InvariantCulture))).ToList();
        var givers = await giving.GiverOptionsAsync(detail.Gifts.Select(g => g.GiverId).OfType<int>(), cancellationToken);
        GiverNames = givers.ToDictionary(g => g.Id, g => g.Label);
        GiverOptions = givers.Select(g => new SelectListItem(g.Label, g.Id.ToString(CultureInfo.InvariantCulture))).ToList();
        return true;
    }

    private async Task TrackAsync(CancellationToken cancellationToken)
    {
        var changes = await audit.LastChangesAsync(nameof(Deposit), Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        var map = new Dictionary<string, string[]> { ["DepositDate"] = ["Date"] };
        var original = InputModel.From(Detail, Funds.FirstOrDefault(f => f.IsActive)?.Id);

        // Blank rows keep the one-time keys the form was given, so they count as unchanged.
        for (var i = 0; i < original.Gifts.Count && i < Input.Gifts.Count; i++)
        {
            if (original.Gifts[i].Id == 0)
            {
                original.Gifts[i].RequestId = Input.Gifts[i].RequestId;
            }
        }

        ViewData.SetFieldTracking(FieldTrackingData.From(original).WithLastChanges(changes, zone, fieldMap: map));
    }
}
