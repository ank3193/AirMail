using AirMail.Core.Model;

namespace AirMail.Core.Tests;

internal static class TestMail
{
    public static readonly DateTimeOffset T0 = new(2026, 11, 1, 9, 0, 0, TimeSpan.Zero);

    public static MailMessage Message(
        string account,
        string id,
        string? messageId = null,
        string subject = "Hello",
        string from = "alice@example.com",
        string[]? to = null,
        string[]? cc = null,
        int minutes = 0,
        string? inReplyTo = null,
        string[]? references = null,
        string? thread = null,
        FolderRole folder = FolderRole.Inbox,
        bool read = false) => new()
        {
            AccountId = account,
            ProviderMessageId = id,
            ProviderThreadId = thread,
            InternetMessageId = messageId,
            InReplyTo = inReplyTo,
            References = references ?? [],
            Subject = subject,
            From = new EmailAddress(from),
            To = (to ?? ["me@outlook.com"]).Select(a => new EmailAddress(a)).ToList(),
            Cc = (cc ?? []).Select(a => new EmailAddress(a)).ToList(),
            Date = T0.AddMinutes(minutes),
            Snippet = "snippet of " + subject,
            Folder = folder,
            IsRead = read,
        };
}
