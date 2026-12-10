using System.Text.RegularExpressions;
using Church.Core.Abstractions;

namespace Church.Data.Services;

/// <summary>Stores site and content images as WebP files in a folder outside wwwroot. Keys are 32 hex characters.</summary>
public sealed partial class FileSystemImageStore(string rootFolder) : IImageStore
{
    public async Task SaveAsync(string key, byte[] webp, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Folder);
        await File.WriteAllBytesAsync(PathFor(key), webp, cancellationToken);
    }

    public Stream? OpenRead(string key)
    {
        if (!IsValidKey(key))
        {
            return null;
        }

        var path = PathFor(key);
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    public void Delete(string key)
    {
        if (IsValidKey(key))
        {
            File.Delete(PathFor(key));
        }
    }

    public static bool IsValidKey(string? key) => key is not null && KeyPattern().IsMatch(key);

    public static string NewKey() => Guid.NewGuid().ToString("N");

    private string Folder => Path.Combine(rootFolder, "images");

    private string PathFor(string key) =>
        IsValidKey(key) ? Path.Combine(Folder, $"{key}.webp") : throw new ArgumentException("Invalid image key.", nameof(key));

    [GeneratedRegex("^[a-f0-9]{32}$")]
    private static partial Regex KeyPattern();
}
