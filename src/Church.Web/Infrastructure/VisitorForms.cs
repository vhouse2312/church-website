using System.ComponentModel.DataAnnotations;

namespace Church.Web.Infrastructure;

/// <summary>Shared fields and checks for the public contact and plan-a-visit forms.</summary>
public abstract class VisitorFormInput : IValidatableObject
{
    [Required, StringLength(100), Display(Name = "Your name")]
    public string Name { get; set; } = "";

    [EmailAddress, StringLength(256), Display(Name = "Email")]
    public string? Email { get; set; }

    [Phone, StringLength(30), Display(Name = "Phone")]
    public string? Phone { get; set; }

    /// <summary>Hidden from people; bots fill it in. Anything here means the message is dropped quietly.</summary>
    public string? Website { get; set; }

    public bool IsBot => !string.IsNullOrWhiteSpace(Website);

    public virtual IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Email) && string.IsNullOrWhiteSpace(Phone))
        {
            yield return new ValidationResult("Please give an email address or a phone number so we can reply.", [nameof(Email)]);
        }
    }

    protected static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
