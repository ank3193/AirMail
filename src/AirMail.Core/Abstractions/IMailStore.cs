using AirMail.Core.Model;

namespace AirMail.Core.Abstractions;

/// <summary>The local database. Everything the UI shows is read from here, never from the network.</summary>
public interface IMailStore : IThreadIndex
{
    IReadOnlyList<Account> GetAccounts();

    void SaveAccount(Account account);

    void RemoveAccount(string accountId);

    string? GetSyncCursor(string accountId);

    void SetSyncCursor(string accountId, string? cursor);

    /// <summary>Insert or update one message with its dedupe and conversation keys already worked out.</summary>
    void UpsertMessage(MailMessage message, string dedupeKey, string conversationKey);

    void RemoveMessages(string accountId, IEnumerable<string> providerMessageIds);

    /// <summary>Remove every message of an account (used before a full resync and when an account is removed).</summary>
    void ClearAccountMessages(string accountId);

    MailMessage? GetMessage(string accountId, string providerMessageId);

    /// <summary>Every copy of every message in a conversation, oldest first.</summary>
    IReadOnlyList<MailMessage> GetConversation(string conversationKey);

    /// <summary>The merged inbox: one row per conversation, newest first. Pass an account id to see one account.</summary>
    IReadOnlyList<InboxRow> GetInbox(int limit, int offset = 0, string? accountId = null);

    /// <summary>Full-text search across all accounts.</summary>
    IReadOnlyList<InboxRow> Search(string query, int limit = 50);
}

/// <summary>Lookups the thread resolver needs to place a new message in an existing conversation.</summary>
public interface IThreadIndex
{
    /// <summary>Conversation of a message with this Message-ID, or of a message that references it.</summary>
    string? FindConversationByMessageId(string internetMessageId);

    string? FindConversationByProviderThread(string accountId, string providerThreadId);

    /// <summary>Conversation with the same normalised subject, a shared participant, and a message within the window.</summary>
    string? FindConversationBySubject(string normalizedSubject, IReadOnlyCollection<string> participants, DateTimeOffset around, TimeSpan window);
}
