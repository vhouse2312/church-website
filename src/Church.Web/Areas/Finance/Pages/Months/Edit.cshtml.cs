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

namespace Church.Web.Areas.Finance.Pages.Months;

/// <summary>One month's figures: actual and budget per line, month-end balances, a note; publish when ready.</summary>
public class EditModel(
    FinanceMonthService months,
    FinanceSetupService setup,
    SiteSettingsService settings,
    AuditService audit) : PageModel
{
    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; }

    public int Id { get; private set; }

    public FinanceMonthDetail Detail { get; private set; } = default!;

    public IReadOnlyDictionary<int, FinanceCategoryInfo> Categories { get; private set; } = new Dictionary<int, FinanceCategoryInfo>();

    public IReadOnlyDictionary<int, string> AccountNames { get; private set; } = new Dictionary<int, string>();

    /// <summary>Saved totals (not the unsaved form values).</summary>
    public IReadOnlyList<FinanceLine> SavedLines { get; private set; } = [];

    public sealed class InputModel
    {
        [StringLength(1000), Display(Name = "Note to members (optional)")]
        public string? Note { get; set; }

        public List<LineInput> Lines { get; set; } = [];

        public List<BalanceInput> Balances { get; set; } = [];

        public static InputModel From(FinanceMonthDetail detail, IEnumerable<int> categoryIds, IEnumerable<int> accountIds) => new()
        {
            Note = detail.Month.Note,
            Lines = categoryIds.Select(id => new LineInput
            {
                CategoryId = id,
                Actual = detail.Amounts.GetValueOrDefault(id)?.Actual,
                Budget = detail.Amounts.GetValueOrDefault(id)?.Budget,
            }).ToList(),
            Balances = accountIds.Select(id => new BalanceInput
            {
                AccountId = id,
                Balance = detail.Balances.TryGetValue(id, out var b) ? b : null,
            }).ToList(),
        };

        public FinanceMonthChanges ToChanges() => new(
            Note,
            Lines.Select(l => new FinanceAmount(l.CategoryId, l.Actual, l.Budget)).ToList(),
            Balances.GroupBy(b => b.AccountId).ToDictionary(g => g.Key, g => g.Last().Balance));
    }

    public sealed class LineInput
    {
        public int CategoryId { get; set; }

        [Range(typeof(decimal), "-99999999.99", "99999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "Enter an amount up to 99,999,999.99.")]
        public decimal? Actual { get; set; }

        [Range(typeof(decimal), "-99999999.99", "99999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "Enter an amount up to 99,999,999.99.")]
        public decimal? Budget { get; set; }
    }

    public sealed class BalanceInput
    {
        public int AccountId { get; set; }

        [Range(typeof(decimal), "-99999999.99", "99999999.99", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true, ErrorMessage = "Enter an amount up to 99,999,999.99.")]
        public decimal? Balance { get; set; }
    }

    public string MonthName => FinanceRules.MonthName(Detail.Month.Month);

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(id, cancellationToken))
        {
            return NotFound();
        }

        var (categoryIds, accountIds) = await EditableAsync(cancellationToken);
        Input = InputModel.From(Detail, categoryIds, accountIds);
        RowVersion = Convert.ToBase64String(Detail.RowVersion);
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

        // Only lines and accounts that exist can be posted; anything else is ignored.
        Input.Lines = Input.Lines.Where(l => Categories.ContainsKey(l.CategoryId)).ToList();
        Input.Balances = Input.Balances.Where(b => AccountNames.ContainsKey(b.AccountId)).ToList();
        if (!ModelState.IsValid)
        {
            await TrackAsync(cancellationToken);
            return Page();
        }

        var outcome = await months.SaveAsync(id, ContentPages.DecodeRowVersion(RowVersion), Input.ToChanges(), cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = Detail.Month.IsPublished
                ? $"{MonthName} was saved. Members see it marked Revised."
                : $"{MonthName} was saved as a draft.";
            return RedirectToPage(new { id });
        }

        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            Detail = current;
            SavedLines = Lines(current);
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            var theirs = InputModel.From(current, Input.Lines.Select(l => l.CategoryId), Input.Balances.Select(b => b.AccountId));
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, theirs, conflict, zone));
            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("../Index");
    }

    public Task<IActionResult> OnPostPublishAsync(int id, CancellationToken cancellationToken) => PublishAsync(id, true, cancellationToken);

    public Task<IActionResult> OnPostUnpublishAsync(int id, CancellationToken cancellationToken) => PublishAsync(id, false, cancellationToken);

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await months.DeleteAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this month while you were looking at it.";
            return RedirectToPage(new { id });
        }

        if (!outcome.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The draft month was deleted.";
        return RedirectToPage("../Index");
    }

    public FinanceCategoryInfo? GroupOf(FinanceCategoryInfo category) =>
        category.ParentId is int parent ? Categories.GetValueOrDefault(parent) : null;

    public static string Money(decimal value) => FinanceRules.Money(value);

    private async Task<IActionResult> PublishAsync(int id, bool publish, CancellationToken cancellationToken)
    {
        if (!await LoadAsync(id, cancellationToken))
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("../Index");
        }

        if (publish && !Detail.Amounts.Values.Any(a => a.Actual is not null))
        {
            TempData["ErrorMessage"] = "Enter and save the month's figures before publishing it.";
            return RedirectToPage(new { id });
        }

        var outcome = await months.PublishAsync(id, ContentPages.DecodeRowVersion(RowVersion), publish, cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not changed: {conflict.ByName} saved this month while you were looking at it. Check it and try again.";
        }
        else if (!outcome.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        }
        else
        {
            TempData["StatusMessage"] = publish
                ? $"{MonthName} is published. Members can see it now."
                : $"{MonthName} is a draft again. Members no longer see it.";
        }

        return RedirectToPage(new { id });
    }

    private async Task<bool> LoadAsync(int id, CancellationToken cancellationToken)
    {
        zone = ChurchTime.Resolve((await settings.GetAsync(cancellationToken)).TimeZoneId);
        var detail = await months.GetAsync(id, cancellationToken);
        if (detail is null)
        {
            return false;
        }

        Id = id;
        Detail = detail;
        Categories = (await setup.CategoriesAsync(cancellationToken)).ToDictionary(c => c.Id);
        AccountNames = (await setup.AccountsAsync(cancellationToken)).ToDictionary(a => a.Id, a => a.Name);
        SavedLines = Lines(detail);
        return true;
    }

    private IReadOnlyList<FinanceLine> Lines(FinanceMonthDetail detail) => FinanceRules.Build(Categories.Values, detail.Amounts.Values);

    /// <summary>Lines without sub-lines that are in use or have an amount this month, in report order; likewise accounts.</summary>
    private async Task<(List<int> Categories, List<int> Accounts)> EditableAsync(CancellationToken cancellationToken)
    {
        var parents = Categories.Values.Where(c => c.ParentId is not null).Select(c => c.ParentId!.Value).ToHashSet();
        var categoryIds = FinanceRules.Ordered(Categories.Values)
            .Where(c => (!parents.Contains(c.Id) && c.IsActive) || Detail.Amounts.ContainsKey(c.Id))
            .Select(c => c.Id)
            .ToList();
        var accountIds = (await setup.AccountsAsync(cancellationToken))
            .Where(a => a.IsActive || Detail.Balances.ContainsKey(a.Id))
            .Select(a => a.Id)
            .ToList();
        return (categoryIds, accountIds);
    }

    private async Task TrackAsync(CancellationToken cancellationToken)
    {
        var original = InputModel.From(Detail, Input.Lines.Select(l => l.CategoryId), Input.Balances.Select(b => b.AccountId));

        // Audit rows are written as "Electric (Utilities): actual"; point each at its box in the form.
        var map = new Dictionary<string, string[]>(StringComparer.Ordinal);
        for (var i = 0; i < original.Lines.Count; i++)
        {
            if (Categories.TryGetValue(original.Lines[i].CategoryId, out var category))
            {
                var label = FinanceRules.Label(category, Categories);
                map[$"{label}: actual"] = [$"Lines[{i}].Actual"];
                map[$"{label}: budget"] = [$"Lines[{i}].Budget"];
            }
        }

        for (var i = 0; i < original.Balances.Count; i++)
        {
            if (AccountNames.TryGetValue(original.Balances[i].AccountId, out var name))
            {
                map[$"Balance, {name}"] = [$"Balances[{i}].Balance"];
            }
        }

        var changes = await audit.LastChangesAsync(nameof(FinanceMonth), Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(original).WithLastChanges(changes, zone, fieldMap: map));
    }
}
