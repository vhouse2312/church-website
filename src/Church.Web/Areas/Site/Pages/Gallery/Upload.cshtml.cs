using System.ComponentModel.DataAnnotations;
using Church.Core.Imaging;
using Church.Data.Services;
using Church.Web.FieldTracking;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Church.Web.Areas.Site.Pages.Gallery;

/// <summary>Multi-photo upload for the gallery.</summary>
[RequestSizeLimit(MaxRequestBytes)]
[RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
public class UploadModel(GalleryService gallery) : PageModel
{
    /// <summary>Stays under IIS's default 30,000,000-byte request limit on the shared host.</summary>
    public const long MaxRequestBytes = 28 * 1024 * 1024;

    public const int MaxFiles = 12;

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public Guid RequestId { get; set; }

    [BindProperty]
    [Display(Name = "Photos")]
    public List<IFormFile> Uploads { get; set; } = [];

    public sealed class InputModel
    {
        [StringLength(200), Display(Name = "Caption (optional, used for every photo in this upload)")]
        public string? Caption { get; set; }

        [Range(0, 999), Display(Name = "Position")]
        public int SortOrder { get; set; }
    }

    public void OnGet()
    {
        RequestId = Guid.NewGuid();
        ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel()));
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        var files = Uploads.Where(f => f.Length > 0).ToList();
        if (files.Count == 0)
        {
            ModelState.AddModelError(nameof(Uploads), "Choose one or more photos to upload.");
        }
        else if (files.Count > MaxFiles)
        {
            ModelState.AddModelError(nameof(Uploads), $"Upload up to {MaxFiles} photos at a time.");
        }

        var processed = new List<GalleryUpload>();
        if (ModelState.IsValid)
        {
            foreach (var file in files)
            {
                await using var stream = file.OpenReadStream();
                var result = await SlotImageProcessor.ProcessAsync(stream, ImageSlots.GalleryPhoto, cancellationToken);
                if (result.Webp is null)
                {
                    ModelState.AddModelError(nameof(Uploads), $"{Path.GetFileName(file.FileName)}: {result.Error}");
                }
                else
                {
                    processed.Add(new GalleryUpload(result.Webp, Input.Caption));
                }
            }
        }

        if (!ModelState.IsValid)
        {
            if (processed.Count > 0)
            {
                ModelState.AddModelError(nameof(Uploads), "Nothing was saved. Leave out the photos listed above and try again.");
            }

            ViewData.SetFieldTracking(FieldTrackingData.From(new InputModel()));
            return Page();
        }

        var outcome = await gallery.UploadAsync(processed, RequestId, Input.SortOrder, cancellationToken);
        TempData["StatusMessage"] = outcome.Added switch
        {
            0 => "Those photos were already saved.",
            1 => "1 photo was added to the gallery.",
            var n => $"{n} photos were added to the gallery.",
        };
        return RedirectToPage("Index");
    }
}
