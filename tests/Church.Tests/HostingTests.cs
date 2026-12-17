using Church.Web.Infrastructure;
using Microsoft.Extensions.Logging;

namespace Church.Tests;

public class HostingTests
{
    [Fact]
    public void Errors_are_written_to_a_daily_file_and_listed_newest_first()
    {
        var folder = Path.Combine(Path.GetTempPath(), "church-log-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var provider = new FileErrorLoggerProvider(folder);
            var logger = provider.CreateLogger("Church.Test");
            logger.LogInformation("not written");
            logger.LogError(new InvalidOperationException("boom"), "First failure");
            logger.LogError("Second\nfailure");

            var recent = FileErrorLoggerProvider.Recent(folder, 10);
            Assert.Equal(2, recent.Count);
            Assert.EndsWith("Church.Test: Second failure", recent[0], StringComparison.Ordinal);
            Assert.Contains("First failure", recent[1], StringComparison.Ordinal);
            Assert.DoesNotContain(recent, line => line.Contains("not written", StringComparison.Ordinal));
            Assert.Contains("InvalidOperationException: boom", File.ReadAllText(Directory.GetFiles(folder).Single()), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void No_log_folder_means_no_errors() =>
        Assert.Empty(FileErrorLoggerProvider.Recent(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), 5));

    [Theory]
    [InlineData(null, "box@example.org", "box@example.org")]
    [InlineData("noreply@example.org", "box@example.org", "noreply@example.org")]
    public void Mail_is_sent_from_the_mailbox_unless_another_sender_is_set(string? from, string user, string expected) =>
        Assert.Equal(expected, new SmtpSettings { Host = "mail.example.org", UserName = user, FromAddress = from }.Sender);

    [Fact]
    public void Email_is_off_until_a_mail_server_is_set()
    {
        Assert.False(new SmtpSettings().IsConfigured);
        Assert.True(new SmtpSettings { Host = "mail.example.org" }.IsConfigured);
    }
}
