using MailAddressCollection = System.Net.Mail.MailAddressCollection;
using AirMail.Core.Model;

using GmailMessage = Google.Apis.Gmail.v1.Data.Message;

namespace AirMail.Providers.Gmail;

/// <summary>Turns Gmail API messages (metadata format) into AirMail's message model.</summary>
internal static class GmailMapper
{
    public static readonly string[] MetadataHeaders = ["From", "To", "Cc", "Subject", "Date", "Message-ID", "In-Reply-To", "References"];

    public static MailMessage ToMailMessage(string accountId, GmailMessage m)
    {
        var headers = (m.Payload?.Headers ?? []).GroupBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Value, StringComparer.OrdinalIgnoreCase);
        var labels = (m.LabelIds ?? []).ToHashSet();

        return new MailMessage
        {
            AccountId = accountId,
            ProviderMessageId = m.Id,
            ProviderThreadId = m.ThreadId,
            InternetMessageId = headers.GetValueOrDefault("Message-ID"),
            InReplyTo = headers.GetValueOrDefault("In-Reply-To"),
            References = SplitReferences(headers.GetValueOrDefault("References")),
            Subject = headers.GetValueOrDefault("Subject") ?? "",
            From = ParseAddresses(headers.GetValueOrDefault("From")).FirstOrDefault() ?? new EmailAddress("unknown"),
            To = ParseAddresses(headers.GetValueOrDefault("To")),
            Cc = ParseAddresses(headers.GetValueOrDefault("Cc")),
            Date = m.InternalDate is long ms ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : DateTimeOffset.UtcNow,
            Snippet = System.Net.WebUtility.HtmlDecode(m.Snippet ?? ""),
            IsRead = !labels.Contains("UNREAD"),
            IsFlagged = labels.Contains("STARRED"),
            Folder = FolderFor(labels),
            HasAttachments = m.Payload?.Parts?.Any(p => !string.IsNullOrEmpty(p.Filename)) ?? false,
        };
    }

    /// <summary>Gmail has labels, not folders. Pick the one folder AirMail shows the message in.</summary>
    public static FolderRole FolderFor(IReadOnlySet<string> labels) =>
        labels.Contains("TRASH") ? FolderRole.Trash
        : labels.Contains("SPAM") ? FolderRole.Spam
        : labels.Contains("DRAFT") ? FolderRole.Drafts
        : labels.Contains("INBOX") ? FolderRole.Inbox
        : labels.Contains("SENT") ? FolderRole.Sent
        : FolderRole.Archive;

    public static IReadOnlyList<string> SplitReferences(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

    public static IReadOnlyList<EmailAddress> ParseAddresses(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        try
        {
            var collection = new MailAddressCollection();
            collection.Add(value);
            return collection.Select(a => new EmailAddress(a.Address, string.IsNullOrEmpty(a.DisplayName) ? null : a.DisplayName)).ToList();
        }
        catch (FormatException)
        {
            return [new EmailAddress(value.Trim())];
        }
    }
}
