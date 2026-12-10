using System.Text.RegularExpressions;
using Church.Core.Abstractions;

namespace Church.Data.Services;

/// <summary>Stores photos as WebP files in a folder outside wwwroot. Keys are 32 hex characters.</summary>
public sealed partial class FileSystemPhotoStore(string rootFolder) : IPhotoStore
{
    public async Task SaveAsync(string key, byte[] full, byte[] thumbnail, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Folder);
        await File.WriteAllBytesAsync(PathFor(key, thumbnail: false), full, cancellationToken);
        await File.WriteAllBytesAsync(PathFor(key, thumbnail: true), thumbnail, cancellationToken);
    }

    public Stream? OpenRead(string key, bool thumbnail)
    {
        var path = PathFor(key, thumbnail);
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    public void Delete(string key)
    {
        File.Delete(PathFor(key, thumbnail: false));
        File.Delete(PathFor(key, thumbnail: true));
    }

    private string Folder => Path.Combine(rootFolder, "profile");

    private string PathFor(string key, bool thumbnail)
    {
        if (!KeyPattern().IsMatch(key))
        {
            throw new ArgumentException("Invalid photo key.", nameof(key));
        }

        return Path.Combine(Folder, thumbnail ? $"{key}.thumb.webp" : $"{key}.webp");
    }

    [GeneratedRegex("^[a-f0-9]{32}$")]
    private static partial Regex KeyPattern();
}
