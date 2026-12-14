using System.ComponentModel.DataAnnotations;
using Church.Core.Entities;
using Church.Data.Services;
using Church.Web.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace Church.Web.Pages;

[EnableRateLimiting(RateLimits.Forms)]
public class ContactModel(SiteSettingsService settings, MessageService messages) : PageModel
{
    public SiteSettings Site { get; private set; } = new();

    public bool Sent { get; private set; }

    [BindProperty]
    public InputModel Input { get; set; } = new();

    [BindProperty]
    public Guid RequestId { get; set; }

    public sealed class InputModel : VisitorFormInput
    {
        [Required, StringLength(4000), Display(Name = "Your message")]
        public string Message { get; set; } = "";

        public VisitorMessage ToMessage(Guid requestId) => new()
        {
            Kind = MessageKind.Contact,
            Name = Name.Trim(),
            Email = Clean(Email),
            Phone = Clean(Phone),
            Message = Message.Trim(),
            RequestId = requestId,
        };
    }

    public async Task OnGetAsync(bool sent, CancellationToken cancellationToken)
    {
        Site = await settings.GetAsync(cancellationToken);
        Sent = sent;
        RequestId = Guid.NewGuid();
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken cancellationToken)
    {
        Site = await settings.GetAsync(cancellationToken);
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
}
