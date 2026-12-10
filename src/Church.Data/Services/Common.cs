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

internal static class Paging
{
    public const int MaxPageSize = 100;

    public static (int Page, int PageSize) Clamp(int page, int pageSize) =>
        (Math.Max(1, page), Math.Clamp(pageSize, 1, MaxPageSize));
}
