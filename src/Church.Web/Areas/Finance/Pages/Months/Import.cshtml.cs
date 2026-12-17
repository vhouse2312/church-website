using System.ComponentModel.DataAnnotations;
using System.Text;
using Church.Core.Content;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Finance.Pages.Months;

/// <summary>
/// Fills a month from a spreadsheet saved as CSV (pasted or uploaded). All rows must be valid, or nothing
/// is saved. Lines not in the file keep their current values.
/// </summary>
[RequestFormLimits(MultipartBodyLengthLimit = MaxBytes + 64 * 1024)]
[RequestSizeLimit(MaxBytes + 64 * 1024)]
public class ImportModel(FinanceMonthService months, FinanceSetupService setup) : PageModel
{
    public const int MaxBytes = 256 * 1024;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; }

    public int Id { get; private set; }

    public string MonthName { get; private set; } = "";

    public IReadOnlyList<FinanceCsvError> Problems { get; private set; } = [];

    public sealed class InputModel
    {
        [StringLength(MaxBytes), Display(Name = "Paste the rows here")]
        public string? Text { get; set; }
    }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken cancellationToken)
    {
        var detail = await months.GetAsync(id, cancellationToken);
        if (detail is null)
        {
            return NotFound();
        }

        Show(detail);
        RowVersion = Convert.ToBase64String(detail.RowVersion);
        ViewData.SetFieldTracking(FieldTrackingData.From(Input));
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int id, IFormFile? file, CancellationToken cancellationToken)
    {
        var detail = await months.GetAsync(id, cancellationToken);
        if (detail is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("../Index");
        }

        Show(detail);
        ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel()));
        var text = Input.Text;
        if (file is { Length: > 0 })
        {
            if (file.Length > MaxBytes)
            {
                ModelState.AddModelError(string.Empty, "The file is too big. A month's report is usually a few kilobytes.");
                return Page();
            }

            using var reader = new StreamReader(file.OpenReadStream(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            text = await reader.ReadToEndAsync(cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            ModelState.AddModelError(string.Empty, "Choose a CSV file or paste the rows.");
            return Page();
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        var result = FinanceCsv.Parse(text, await setup.CategoriesAsync(cancellationToken), await setup.AccountsAsync(cancellationToken));
        if (result.Errors.Count > 0)
        {
            Problems = result.Errors;
            ModelState.AddModelError(string.Empty, "Nothing was saved. Fix the rows listed below and try again.");
            return Page();
        }

        if (result.Lines.Count == 0 && result.Balances.Count == 0)
        {
            ModelState.AddModelError(string.Empty, "No amounts were found in the file.");
            return Page();
        }

        var changes = new FinanceMonthChanges(
            detail.Month.Note,
            result.Lines.Select(l => new FinanceAmount(l.Key, l.Value.Actual, l.Value.Budget)).ToList(),
            result.Balances.ToDictionary(b => b.Key, b => (decimal?)b.Value));
        var outcome = await months.SaveAsync(id, ContentPages.DecodeRowVersion(RowVersion), changes, cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            RowVersion = Convert.ToBase64String(outcome.Current!.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            ModelState.AddModelError(string.Empty, $"Nothing was saved: {conflict.ByName} changed this month while you were importing. Check the month, then import again.");
            return Page();
        }

        if (!outcome.Succeeded)
        {
            TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
            return RedirectToPage("../Index");
        }

        TempData["StatusMessage"] = $"Imported {result.Lines.Count} {(result.Lines.Count == 1 ? "line" : "lines")} and {result.Balances.Count} {(result.Balances.Count == 1 ? "balance" : "balances")} into {MonthName}. Check the figures below.";
        return RedirectToPage("Edit", new { id });
    }

    private void Show(FinanceMonthDetail detail)
    {
        Id = detail.Month.Id;
        MonthName = FinanceRules.MonthName(detail.Month.Month);
    }
}
