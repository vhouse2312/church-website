namespace Church.Data.Services;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));

    public bool HasPrevious => Page > 1;

    public bool HasNext => Page < TotalPages;
}

/// <summary>Who last saved a record and when — shown when a save hits a concurrency conflict.</summary>
public sealed record ConflictInfo(string? ByName, DateTime? AtUtc);

/// <summary>
/// Result of an edit. On a concurrency conflict, <see cref="Current"/> holds the values now in the
/// database so the page can show them next to the user's own values.
/// </summary>
public sealed record SaveOutcome<T>(bool Succeeded, T? Current, ConflictInfo? Conflict, IReadOnlyList<string> Errors)
    where T : class
{
    public static SaveOutcome<T> Success() => new(true, null, null, []);

    public static SaveOutcome<T> Failed(params string[] errors) => new(false, null, null, errors);

    public static SaveOutcome<T> Conflicted(T current, ConflictInfo info) => new(false, current, info, []);

    public bool IsConflict => Conflict is not null;
}

public static class DbErrors
{
    /// <summary>SQL Server unique index (2601) or unique constraint (2627) violation.</summary>
    public static bool IsUniqueViolation(Exception ex) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 };
}

/// <summary>What to do with an item's card image when saving.</summary>
public sealed record ImageChange(ImageChangeKind Kind, byte[]? Webp = null)
{
    public static readonly ImageChange Keep = new(ImageChangeKind.Keep);

    public static readonly ImageChange Remove = new(ImageChangeKind.Remove);

    public static ImageChange Replace(byte[] webp) => new(ImageChangeKind.Replace, webp);
}

public enum ImageChangeKind
{
    Keep,
    Remove,
    Replace,
}

/// <summary>Result of a create. <see cref="AlreadyExisted"/> is true when the form was submitted twice.</summary>
public sealed record CreateOutcome(int Id, bool AlreadyExisted, string? Error)
{
    public bool Succeeded => Error is null;
}

public static class ContentImages
{
    public static string Url(string fileKey) => $"/images/{fileKey}.webp";
}

internal static class Paging
{
    public const int MaxPageSize = 100;

    public static (int Page, int PageSize) Clamp(int page, int pageSize) =>
        (Math.Max(1, page), Math.Clamp(pageSize, 1, MaxPageSize));
}
