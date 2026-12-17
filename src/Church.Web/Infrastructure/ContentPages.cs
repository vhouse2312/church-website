using System.Globalization;
using System.Security.Claims;
using Church.Core.Imaging;
using Church.Core.Security;
using Church.Data.Services;
using Microsoft.AspNetCore.Authorization;

namespace Church.Web.Infrastructure;

/// <summary>What the current visitor may see of content: members-only items, and drafts (leaders).</summary>
public sealed record Viewer(bool IsMember, bool CanManageContent);

public static class ContentPages
{
    public static async Task<Viewer> ViewerAsync(this IAuthorizationService authorization, ClaimsPrincipal user)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            return new Viewer(false, false);
        }

        var member = (await authorization.AuthorizeAsync(user, Permissions.ViewMembersArea)).Succeeded;
        var manage = (await authorization.AuthorizeAsync(user, Permissions.ManageContent)).Succeeded;
        return new Viewer(member || manage, manage);
    }

    public static byte[] DecodeRowVersion(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return [];
        }

        try
        {
            return Convert.FromBase64String(value);
        }
        catch (FormatException)
        {
            return [];
        }
    }

    /// <summary>Turns the image fields of an edit form into an <see cref="ImageChange"/>, or an error for ModelState.</summary>
    public static async Task<(ImageChange Change, string? Error)> CardImageAsync(
        IFormFile? upload, bool remove, CancellationToken cancellationToken, ImageSlot? slot = null)
    {
        if (upload is { Length: > 0 })
        {
            if (upload.Length > SlotImageProcessor.MaxBytes)
            {
                return (ImageChange.Keep, "The image must be 10 MB or smaller.");
            }

            await using var stream = upload.OpenReadStream();
            var result = await SlotImageProcessor.ProcessAsync(stream, slot ?? ImageSlots.Card, cancellationToken);
            return result.Webp is null ? (ImageChange.Keep, result.Error) : (ImageChange.Replace(result.Webp), null);
        }

        return (remove ? ImageChange.Remove : ImageChange.Keep, null);
    }

    /// <summary>"yyyy-MM-dd" route/query value → date, or null.</summary>
    public static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    public static string IsoDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}

/// <summary>Model for the shared _Pager partial; <see cref="Route"/> carries other query values (filters).</summary>
public sealed record PagerModel(int Page, int TotalPages, IDictionary<string, string> Route)
{
    public PagerModel(int page, int totalPages)
        : this(page, totalPages, new Dictionary<string, string>())
    {
    }

    public IDictionary<string, string> For(int page) =>
        new Dictionary<string, string>(Route) { ["page"] = page.ToString(CultureInfo.InvariantCulture) };
}

/// <summary>Model for the _CardImageFields partial: the item's current picture, if any.</summary>
public sealed record CardImageFields(string? ImageKey);

/// <summary>Model for the _NewsCard partial.</summary>
public sealed record NewsCardView(Church.Data.Services.NewsCard Post, Church.Data.Services.SlotImageMap Images, TimeZoneInfo Zone);

/// <summary>Model for the _HistoryButton partial: the audit log's record type (entity class name) and key.</summary>
public sealed record HistoryLink(string Entity, object? Key)
{
    public string? KeyText => Key is null ? null : Convert.ToString(Key, CultureInfo.InvariantCulture);
}
