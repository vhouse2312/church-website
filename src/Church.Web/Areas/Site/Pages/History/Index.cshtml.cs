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

namespace Church.Web.Areas.Site.Pages.History;

/// <summary>Manage → Church history: founding year and summary, plus the timeline and people lists.</summary>
public class IndexModel(HistoryService history, SiteSettingsService settings, AuditService audit, TimeProvider clock) : PageModel
{
    private static readonly string AuditKey = SiteSettings.SingletonId.ToString(CultureInfo.InvariantCulture);

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; }

    public IReadOnlyList<MilestoneInfo> Milestones { get; private set; } = [];

    public IReadOnlyList<HistoryPersonInfo> People { get; private set; } = [];

    public sealed class InputModel
    {
        [Display(Name = "Year the church was founded")]
        public int? FoundedYear { get; set; }

        [StringLength(2000), Display(Name = "Our story in brief (home page and top of the Our story page)")]
        public string? Summary { get; set; }

        public static InputModel From(SiteSettings s) => new() { FoundedYear = s.FoundedYear, Summary = s.HistorySummary };
    }

    public async Task OnGetAsync(CancellationToken cancellationToken)
    {
        var current = await settings.GetForEditAsync(cancellationToken);
        Input = InputModel.From(current);
        RowVersion = Convert.ToBase64String(current.RowVersion);
        await LoadAsync(current, cancellationToken);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var current = await settings.GetForEditAsync(cancellationToken);
        var thisYear = ChurchTime.Today(clock, ChurchTime.Resolve(current.TimeZoneId)).Year;
        if (Input.FoundedYear is int year && !ChurchHistory.IsValidYear(year, thisYear))
        {
            ModelState.AddModelError("Input.FoundedYear", $"Enter a year from {ChurchHistory.EarliestYear} to {thisYear}, or leave it empty.");
        }

        if (!ModelState.IsValid)
        {
            await LoadAsync(current, cancellationToken);
            return Page();
        }

        var summary = string.IsNullOrWhiteSpace(Input.Summary) ? null : Input.Summary.ReplaceLineEndings("\n").Trim();
        var outcome = await history.SaveSummaryAsync(Input.FoundedYear, summary, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { IsConflict: true, Current: { } now, Conflict: { } conflict })
        {
            RowVersion = Convert.ToBase64String(now.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            Milestones = await history.MilestonesAsync(cancellationToken);
            People = await history.PeopleAsync(cancellationToken);
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(now), conflict, ChurchTime.Resolve(now.TimeZoneId)));
            return Page();
        }

        TempData["StatusMessage"] = "Our story was saved.";
        return RedirectToPage();
    }

    private async Task LoadAsync(SiteSettings current, CancellationToken cancellationToken)
    {
        Milestones = await history.MilestonesAsync(cancellationToken);
        People = await history.PeopleAsync(cancellationToken);
        var changes = await audit.LastChangesAsync(nameof(SiteSettings), AuditKey, cancellationToken);
        var map = new Dictionary<string, string[]> { ["HistorySummary"] = ["Summary"] };
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(current)).WithLastChanges(changes, ChurchTime.Resolve(current.TimeZoneId), fieldMap: map));
    }
}
