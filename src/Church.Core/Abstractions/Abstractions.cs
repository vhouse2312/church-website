namespace Church.Core.Abstractions;

/// <summary>Sends email. The provider is not chosen yet; development writes messages to a folder.</summary>
public interface IEmailSender
{
    Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken cancellationToken);
}

/// <summary>The signed-in user, for audit entries. Null outside a request (e.g. background jobs).</summary>
public interface ICurrentUser
{
    string? UserId { get; }

    string? UserName { get; }
}

/// <summary>Stores site and content images (WebP) outside wwwroot. Keys are 32 hex characters.</summary>
public interface IImageStore
{
    Task SaveAsync(string key, byte[] webp, CancellationToken cancellationToken);

    Stream? OpenRead(string key);

    void Delete(string key);
}

/// <summary>Stores profile photos outside wwwroot.</summary>
public interface IPhotoStore
{
    Task SaveAsync(string key, byte[] full, byte[] thumbnail, CancellationToken cancellationToken);

    Stream? OpenRead(string key, bool thumbnail);

    void Delete(string key);
}

/// <summary>Stores uploaded documents (program PDFs) outside wwwroot. Keys are 32 hex characters.</summary>
public interface IDocumentStore
{
    Task SaveAsync(string key, byte[] content, CancellationToken cancellationToken);

    Stream? OpenRead(string key);

    void Delete(string key);
}
