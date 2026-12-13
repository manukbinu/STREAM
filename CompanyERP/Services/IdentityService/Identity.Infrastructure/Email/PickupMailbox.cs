using System.Text;
using CompanyERP.Identity.Application.Abstractions;

namespace CompanyERP.Identity.Infrastructure.Email;

/// <summary>
/// On a machine that is not a production server and has no mail server, a message is written into a folder instead of being sent: a reset link or an enquiry in a file is as good as the account to
/// whoever is developing. The text goes in one file; the files that went with it go in a folder beside it with the same name, so that what was attached can be read too.
/// </summary>
internal static class PickupMailbox
{
    public static async Task<string> WriteAsync(string folder, TimeProvider time, string? fromAddress, string? fromName, EmailMessage message, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(folder);
        var stem = $"{time.GetUtcNow():yyyyMMdd-HHmmss}-{Guid.NewGuid():N}";

        var text = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(fromAddress))
        {
            text.Append("From: ").Append(string.IsNullOrWhiteSpace(fromName) ? fromAddress : $"{fromName} <{fromAddress}>").Append('\n');
        }

        text.Append("To: ").Append(message.To).Append('\n');
        if (message.Cc.Count > 0)
        {
            text.Append("Cc: ").Append(string.Join(", ", message.Cc)).Append('\n');
        }

        text.Append("Subject: ").Append(message.Subject).Append('\n');

        if (message.Attachments.Count > 0)
        {
            var files = Path.Combine(folder, stem + "-files");
            Directory.CreateDirectory(files);
            foreach (var attachment in message.Attachments)
            {
                await File.WriteAllBytesAsync(Path.Combine(files, Path.GetFileName(attachment.FileName)), attachment.Content, cancellationToken);
            }

            text.Append("Attachments: ").Append(string.Join(", ", message.Attachments.Select(attachment => $"{Path.GetFileName(attachment.FileName)} ({attachment.Content.Length} bytes)"))).Append('\n');
        }

        text.Append('\n').Append(message.Body).Append('\n');

        var path = Path.Combine(folder, stem + ".txt");
        await File.WriteAllTextAsync(path, text.ToString(), cancellationToken);
        return path;
    }
}
