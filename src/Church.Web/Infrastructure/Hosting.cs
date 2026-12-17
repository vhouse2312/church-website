using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;
using Church.Core.Abstractions;

namespace Church.Web.Infrastructure;

/// <summary>Email server settings (section "Email"). Secrets live in user-secrets or the server-only config file.</summary>
public sealed class SmtpSettings
{
    public string? Host { get; set; }

    public int Port { get; set; } = 587;

    /// <summary>STARTTLS / SSL. Leave on unless the mail server says otherwise.</summary>
    public bool UseSsl { get; set; } = true;

    public string? UserName { get; set; }

    public string? Password { get; set; }

    /// <summary>Sender address; defaults to <see cref="UserName"/> (most hosts require the signed-in mailbox).</summary>
    public string? FromAddress { get; set; }

    public string? FromName { get; set; }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host);

    public string? Sender => string.IsNullOrWhiteSpace(FromAddress) ? UserName : FromAddress;
}

/// <summary>
/// Sends email through any SMTP server (the web host's mailbox, Microsoft 365, Gmail, SendGrid...).
/// Used when Email:Host is set; otherwise emails are written to a folder (development).
/// A failed send is logged (Admin → System check shows it) and not shown to the visitor.
/// </summary>
public sealed class SmtpEmailSender(Microsoft.Extensions.Options.IOptions<SmtpSettings> options, ILogger<SmtpEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(string toAddress, string subject, string htmlBody, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(settings.Sender!, settings.FromName),
                Subject = subject,
                Body = htmlBody,
                IsBodyHtml = true,
                BodyEncoding = Encoding.UTF8,
                SubjectEncoding = Encoding.UTF8,
            };
            message.To.Add(toAddress);
            using var client = new SmtpClient(settings.Host, settings.Port)
            {
                EnableSsl = settings.UseSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 30_000,
            };
            if (!string.IsNullOrEmpty(settings.UserName))
            {
                client.Credentials = new NetworkCredential(settings.UserName, settings.Password);
            }

            await client.SendMailAsync(message, cancellationToken);
            logger.LogInformation("Email \"{Subject}\" sent", subject);
        }
        catch (Exception ex) when (ex is SmtpException or InvalidOperationException or FormatException or IOException)
        {
            logger.LogError(ex, "Email \"{Subject}\" could not be sent through {Host}", subject, settings.Host);
        }
    }
}

/// <summary>
/// Writes errors to App_Data/logs/errors-yyyyMMdd.log. Shared hosting has no event log to read, so this is
/// where failures show up (Admin → System check lists the latest). Files older than 30 days are deleted.
/// </summary>
public sealed class FileErrorLoggerProvider(string folder) : ILoggerProvider
{
    private const int KeepDays = 30;
    private readonly Lock gate = new();
    private string? currentFile;

    public string Folder => folder;

    public ILogger CreateLogger(string categoryName) => new FileErrorLogger(this, categoryName);

    public void Dispose()
    {
    }

    internal void Write(string category, LogLevel level, string message, Exception? exception)
    {
        var now = DateTime.UtcNow;
        var path = Path.Combine(folder, $"errors-{now:yyyyMMdd}.log");
        var text = new StringBuilder()
            .Append(now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(" UTC [").Append(level).Append("] ")
            .Append(category).Append(": ").AppendLine(message.ReplaceLineEndings(" "));
        if (exception is not null)
        {
            text.AppendLine(exception.ToString());
        }

        text.AppendLine("---");
        try
        {
            lock (gate)
            {
                if (currentFile != path)
                {
                    Directory.CreateDirectory(folder);
                    currentFile = path;
                    foreach (var old in Directory.EnumerateFiles(folder, "errors-*.log").Where(f => File.GetLastWriteTimeUtc(f) < now.AddDays(-KeepDays)))
                    {
                        File.Delete(old);
                    }
                }

                File.AppendAllText(path, text.ToString());
            }
        }
        catch (IOException)
        {
            // Logging must never break a request.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The newest error headlines (time, category, message; no stack traces), newest first.</summary>
    public static IReadOnlyList<string> Recent(string folder, int count)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var lines = new List<string>();
        foreach (var file in Directory.EnumerateFiles(folder, "errors-*.log").OrderDescending())
        {
            try
            {
                lines.AddRange(File.ReadLines(file).Where(l => l.Contains(" UTC [", StringComparison.Ordinal)).Reverse());
            }
            catch (IOException)
            {
                continue;
            }

            if (lines.Count >= count)
            {
                break;
            }
        }

        return lines.Take(count).ToList();
    }

    private sealed class FileErrorLogger(FileErrorLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                provider.Write(category, logLevel, formatter(state, exception), exception);
            }
        }
    }
}

/// <summary>Folders the app writes to (checked on Admin → System check).</summary>
public sealed record HostingPaths(string Uploads, string Keys, string Logs);
