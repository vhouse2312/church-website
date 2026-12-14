using System.ComponentModel.DataAnnotations;
using Church.Core;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Church.Web.Pages;

[EnableRateLimiting(RateLimits.Forms)]
public class VisitModel(SiteSettingsService settings, MessageService messages, TimeProvider clock) : PageModel
{
    public SiteSettings Site { get; private set; } = new();

    public IReadOnlyList<string> ServiceTimes { get; private set; } = [];

    public string? MapUrl { get; private set; }

    public bool Sent { get; private set; }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public Guid RequestId { get; set; }

    public sealed class InputModel : VisitorFormInput
    {
        [Display(Name = "When do you plan to come?")]
        public DateOnly? VisitDate { get; set; }

        [Range(1, 50), Display(Name = "How many people?")]
        public int? PartySize { get; set; }

        [StringLength(2000), Display(Name = "Anything we should know? (optional)")]
        public string? Message { get; set; }

        public VisitorMessage ToMessage(Guid requestId) => new()
        {
            Kind = MessageKind.PlanVisit,
            Name = Name.Trim(),
            Email = Clean(Email),
            Phone = Clean(Phone),
            VisitDate = VisitDate,
            PartySize = PartySize,
            Message = Clean(Message),
            RequestId = requestId,
        };
    }

    public async Task OnGetAsync(bool sent, CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        Sent = sent;
        RequestId = Guid.NewGuid();
        var today = ChurchTime.Today(clock, ChurchTime.Resolve(Site.TimeZoneId));
        Input = new InputModel { VisitDate = today.AddDays(((int)DayOfWeek.Sunday - (int)today.DayOfWeek + 7) % 7), PartySize = 1 };
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        await LoadAsync(cancellationToken);
        var today = ChurchTime.Today(clock, ChurchTime.Resolve(Site.TimeZoneId));
        if (Input.VisitDate is { } date && date < today)
        {
            ModelState.AddModelError("Input.VisitDate", "Choose today or a later date.");
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        if (!Input.IsBot)
        {
            await messages.SubmitAsync(Input.ToMessage(RequestId), cancellationToken);
        }

        return RedirectToPage(new { sent = true });
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        Site = await settings.GetAsync(cancellationToken);
        ServiceTimes = (Site.ServiceTimes ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        MapUrl = SiteLinks.MapUrl(Site);
    }
}
