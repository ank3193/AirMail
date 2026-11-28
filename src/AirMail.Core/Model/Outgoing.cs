namespace AirMail.Core.Model;

/// <summary>A message the user is sending, already tied to the account it goes out from.</summary>
public sealed record OutgoingMessage
{
    public required EmailAddress From { get; init; }

    public IReadOnlyList<EmailAddress> To { get; init; } = [];

    public IReadOnlyList<EmailAddress> Cc { get; init; } = [];

    public IReadOnlyList<EmailAddress> Bcc { get; init; } = [];

    public string Subject { get; init; } = "";

    public string TextBody { get; init; } = "";

    /// <summary>When replying: the message being answered, in the sending account.</summary>
    public MailMessage? ReplyTo { get; init; }
}

public enum MailActionKind
{
    MarkRead,
    MarkUnread,
    Flag,
    Unflag,
    Archive,
    Trash,
}

/// <summary>A change the user made locally that must be sent to the provider.</summary>
public sealed record MailAction(string ProviderMessageId, MailActionKind Kind);

/// <summary>What one sync pass of one account returned.</summary>
/// <param name="Upserts">New or changed messages.</param>
/// <param name="RemovedProviderMessageIds">Messages that are gone from the account.</param>
/// <param name="NextCursor">Opaque provider cursor to pass to the next sync.</param>
/// <param name="IsFullResync">True when the provider could not continue from the old cursor and sent everything again.</param>
public sealed record SyncResult(
    IReadOnlyList<MailMessage> Upserts,
    IReadOnlyList<string> RemovedProviderMessageIds,
    string NextCursor,
    bool IsFullResync = false);

public sealed record SyncOptions
{
    /// <summary>How far back the first sync reaches. Older mail is fetched on demand later.</summary>
    public TimeSpan InitialWindow { get; init; } = TimeSpan.FromDays(90);
}
