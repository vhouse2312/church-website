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

namespace Church.Web.Areas.Content.Pages.Programs;

[RequestSizeLimit(PdfFiles.MaxBytes + (1024 * 1024))]
[RequestFormLimits(MultipartBodyLengthLimit = PdfFiles.MaxBytes + (1024 * 1024))]
public class EditModel(ProgramService programs, SiteSettingsService settings, AuditService audit, TimeProvider clock) : PageModel
{
    private const string NothingToShow = "Type the order of service or announcements, or upload the paper copy (PDF).";

    private TimeZoneInfo zone = TimeZoneInfo.Utc;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public string? RowVersion { get; set; }

    [BindProperty]
    public Guid RequestId { get; set; }

    [BindProperty]
    public IFormFile? PdfUpload { get; set; }

    [BindProperty]
    public bool RemovePdf { get; set; }

    public int? Id { get; private set; }

    public bool IsNew => Id is null;

    public string? CurrentPdfSize { get; private set; }

    public sealed class InputModel
    {
        [Required, Display(Name = "Service date")]
        public DateOnly ServiceDate { get; set; }

        [Required, StringLength(150), Display(Name = "Title")]
        public string Title { get; set; } = "";

        [StringLength(200), Display(Name = "Sermon title or theme (optional)")]
        public string? Theme { get; set; }

        [StringLength(200), Display(Name = "Speaker (optional)")]
        public string? Speaker { get; set; }

        [StringLength(10000), Display(Name = "Order of service")]
        public string? OrderOfService { get; set; }

        [StringLength(10000), Display(Name = "Announcements")]
        public string? Announcements { get; set; }

        [Display(Name = "Draft (only leaders can see it)")]
        public bool IsDraft { get; set; } = true;

        public bool HasText => !string.IsNullOrWhiteSpace(OrderOfService) || !string.IsNullOrWhiteSpace(Announcements);

        public static InputModel From(WeeklyProgram p) => new()
        {
            ServiceDate = p.ServiceDate,
            Title = p.Title,
            Theme = p.Theme,
            Speaker = p.Speaker,
            OrderOfService = p.OrderOfService,
            Announcements = p.Announcements,
            IsDraft = p.IsDraft,
        };

        public void ApplyTo(WeeklyProgram p)
        {
            p.ServiceDate = ServiceDate;
            p.Title = Title.Trim();
            p.Theme = Clean(Theme);
            p.Speaker = Clean(Speaker);
            p.OrderOfService = Clean(OrderOfService);
            p.Announcements = Clean(Announcements);
            p.IsDraft = IsDraft;
        }

        private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public async Task<IActionResult> OnGetAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        if (id is null)
        {
            Input = new InputModel { ServiceDate = ProgramFormatter.NextSunday(ChurchTime.Today(clock, zone)), Title = "Sunday Worship" };
            RequestId = Guid.NewGuid();
            ViewData.SetFieldTracking(FieldTrackingData.From(Input));
            return Page();
        }

        var program = await programs.GetForEditAsync(id.Value, cancellationToken);
        if (program is null)
        {
            return NotFound();
        }

        Show(program);
        Input = InputModel.From(program);
        RowVersion = Convert.ToBase64String(program.RowVersion);
        await TrackAsync(program, cancellationToken);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id, CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        var existing = id is null ? null : await programs.GetForEditAsync(id.Value, cancellationToken);
        if (id is not null && existing is null)
        {
            TempData["ErrorMessage"] = ContentStore.DeletedMessage;
            return RedirectToPage("Index");
        }

        if (existing is not null)
        {
            Show(existing);
        }

        var (pdf, pdfError) = await ReadPdfAsync(cancellationToken);
        if (pdfError is not null)
        {
            ModelState.AddModelError(nameof(PdfUpload), pdfError);
        }

        var willHavePdf = pdf.Kind == ImageChangeKind.Replace || (pdf.Kind == ImageChangeKind.Keep && existing?.PdfKey is not null);
        if (ModelState.IsValid && !Input.HasText && !willHavePdf)
        {
            ModelState.AddModelError("Input.OrderOfService", NothingToShow);
        }

        if (!ModelState.IsValid)
        {
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        if (existing is null)
        {
            var program = new WeeklyProgram { RequestId = RequestId };
            Input.ApplyTo(program);
            var created = await programs.CreateAsync(program, pdf, cancellationToken);
            if (!created.Succeeded)
            {
                ModelState.AddModelError("Input.ServiceDate", created.Error!);
                AddPdfNotSaved(pdf);
                await TrackAsync(null, cancellationToken);
                return Page();
            }

            TempData["StatusMessage"] = created.AlreadyExisted ? "That program was already saved." : Saved();
            return RedirectToPage("Index");
        }

        var outcome = await programs.UpdateAsync(existing.Id, ContentPages.DecodeRowVersion(RowVersion), Input.ApplyTo, pdf, cancellationToken);
        if (outcome.Succeeded)
        {
            TempData["StatusMessage"] = Saved();
            return RedirectToPage("Index");
        }

        AddPdfNotSaved(pdf);
        if (outcome is { Current: { } current, Conflict: { } conflict })
        {
            RowVersion = Convert.ToBase64String(current.RowVersion);
            ModelState.Remove(nameof(RowVersion));
            Show(current);
            ViewData.SetFieldTracking(FieldTrackingData.ForConflict(Input, InputModel.From(current), conflict, zone));
            return Page();
        }

        if (outcome.Errors.Contains(ProgramService.DuplicateDate))
        {
            ModelState.AddModelError("Input.ServiceDate", ProgramService.DuplicateDate);
            await TrackAsync(existing, cancellationToken);
            return Page();
        }

        TempData["ErrorMessage"] = string.Join(" ", outcome.Errors);
        return RedirectToPage("Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken cancellationToken)
    {
        var outcome = await programs.DeleteAsync(id, ContentPages.DecodeRowVersion(RowVersion), cancellationToken);
        if (outcome is { Conflict: { } conflict })
        {
            TempData["ErrorMessage"] = $"Not deleted: {conflict.ByName} changed this program while you were looking at it. Check it and try again.";
            return RedirectToPage(new { id });
        }

        TempData["StatusMessage"] = "The program was deleted.";
        return RedirectToPage("Index");
    }

    private string Saved() =>
        $"The program for {ChurchTime.FormatLongDate(Input.ServiceDate)} was saved{(Input.IsDraft ? " as a draft" : " and published")}.";

    private void AddPdfNotSaved(PdfChange pdf)
    {
        if (pdf.Kind == ImageChangeKind.Replace)
        {
            ModelState.AddModelError(nameof(PdfUpload), "Your PDF was not saved. Choose it again if you still want it.");
        }
    }

    private async Task<(PdfChange Change, string? Error)> ReadPdfAsync(CancellationToken cancellationToken)
    {
        if (PdfUpload is not { Length: > 0 })
        {
            return (RemovePdf ? PdfChange.Remove : PdfChange.Keep, null);
        }

        if (PdfUpload.Length > PdfFiles.MaxBytes)
        {
            return (PdfChange.Keep, $"The PDF must be {PdfFiles.SizeLabel(PdfFiles.MaxBytes)} or smaller.");
        }

        using var buffer = new MemoryStream();
        await PdfUpload.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        return PdfFiles.LooksLikePdf(bytes)
            ? (PdfChange.Replace(bytes), null)
            : (PdfChange.Keep, "That file is not a PDF. In Word or Publisher, use File → Save As → PDF, then upload that file.");
    }

    private void Show(WeeklyProgram program)
    {
        Id = program.Id;
        CurrentPdfSize = program.PdfBytes is { } size && program.PdfKey is not null ? PdfFiles.SizeLabel(size) : null;
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        var site = await settings.GetAsync(cancellationToken);
        zone = ChurchTime.Resolve(site.TimeZoneId);
    }

    private async Task TrackAsync(WeeklyProgram? program, CancellationToken cancellationToken)
    {
        if (program is null)
        {
            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel { ServiceDate = Input.ServiceDate, Title = "Sunday Worship" }));
            return;
        }

        var changes = await audit.LastChangesAsync(nameof(WeeklyProgram), program.Id.ToString(CultureInfo.InvariantCulture), cancellationToken);
        ViewData.SetFieldTracking(FieldTrackingData.From(InputModel.From(program)).WithLastChanges(changes, zone));
    }
}
