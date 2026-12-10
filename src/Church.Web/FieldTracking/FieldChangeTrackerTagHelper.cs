using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Church.Web.FieldTracking;

/// <summary>
/// Adds data-original-value (and data-last-change / data-conflict-value when known) to every
/// input, select and textarea bound with asp-for, for wwwroot/js/field-change-tracker.js.
/// Active only on pages that call <c>ViewData.SetFieldTracking(...)</c>.
/// </summary>
[HtmlTargetElement("input", Attributes = ForAttributeName)]
[HtmlTargetElement("select", Attributes = ForAttributeName)]
[HtmlTargetElement("textarea", Attributes = ForAttributeName)]
public sealed class FieldChangeTrackerTagHelper : TagHelper
{
    private const string ForAttributeName = "asp-for";

    private static readonly HashSet<string> SkippedInputTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "hidden", "password", "file", "submit", "button", "reset", "image",
    };

    /// <summary>Run after the built-in tag helpers so name/type attributes exist.</summary>
    public override int Order => 1000;

    [HtmlAttributeName(ForAttributeName)]
    public ModelExpression For { get; set; } = default!;

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = default!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        if (ViewContext.ViewData[FieldTrackingData.ViewDataKey] is not FieldTrackingData data)
        {
            return;
        }

        if (output.TagName == "input"
            && output.Attributes.TryGetAttribute("type", out var type)
            && SkippedInputTypes.Contains(type.Value?.ToString() ?? ""))
        {
            return;
        }

        var name = ViewContext.ViewData.TemplateInfo.GetFullHtmlFieldName(For.Name);
        var original = data.Originals.TryGetValue(name, out var value) ? value : FieldTrackingData.Format(For.Model);
        output.Attributes.SetAttribute("data-original-value", original);

        if (data.LastChanges.TryGetValue(name, out var lastChange))
        {
            output.Attributes.SetAttribute("data-last-change", lastChange);
        }

        if (data.Conflicts.TryGetValue(name, out var conflict))
        {
            output.Attributes.SetAttribute("data-conflict-value", conflict);
            output.Attributes.SetAttribute("data-conflict-by", data.ConflictBy ?? "another user");
        }
    }
}
