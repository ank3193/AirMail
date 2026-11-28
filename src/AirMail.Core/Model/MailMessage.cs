namespace AirMail.Core.Model;

public sealed record EmailAddress(string Address, string? Name = null)
{
    public override string ToString() => string.IsNullOrWhiteSpace(Name) ? Address : $"{Name} <{Address}>";
}

/// <summary>The small set of folders AirMail v1 understands. Everything else maps to <see cref="Archive"/>.</summary>
public enum FolderRole
{
    Inbox = 0,
    Sent = 1,
    Archive = 2,
    Trash = 3,
    Drafts = 4,
    Spam = 5,
}

/// <summary>
/// A message as every adapter reports it. This is the one model the sync engine,
/// the store and the UI share, whatever the provider.
/// </summary>
public sealed record MailMessage
{
    public required string AccountId { get; init; }

    /// <summary>The provider's own id for this copy of the message (Gmail id, Graph immutable id, IMAP UID).</summary>
    public required string ProviderMessageId { get; init; }

    /// <summary>The provider's thread id within this account (Gmail threadId, Graph conversationId), if any.</summary>
    public string? ProviderThreadId { get; init; }

    /// <summary>The RFC 5322 Message-ID header, used to spot the same email in two accounts.</summary>
    public string? InternetMessageId { get; init; }

    public string? InReplyTo { get; init; }

    public IReadOnlyList<string> References { get; init; } = [];

    public string Subject { get; init; } = "";

    public required EmailAddress From { get; init; }

    public IReadOnlyList<EmailAddress> To { get; init; } = [];

    public IReadOnlyList<EmailAddress> Cc { get; init; } = [];

    public required DateTimeOffset Date { get; init; }

    public string Snippet { get; init; } = "";

    public bool IsRead { get; init; }

    public bool IsFlagged { get; init; }

    public FolderRole Folder { get; init; } = FolderRole.Inbox;

    public bool HasAttachments { get; init; }
}
