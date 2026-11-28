namespace AirMail.Core.Model;

/// <summary>One row of the merged inbox: a conversation, possibly present in several accounts.</summary>
public sealed record InboxRow(
    string ConversationKey,
    string Subject,
    EmailAddress LatestFrom,
    string Snippet,
    DateTimeOffset LatestDate,
    int MessageCount,
    bool HasUnread,
    bool IsFlagged,
    IReadOnlyList<string> AccountIds);
