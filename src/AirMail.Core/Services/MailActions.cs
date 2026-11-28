using AirMail.Core.Abstractions;
using AirMail.Core.Model;

namespace AirMail.Core.Services;

/// <summary>
/// Applies a user action to every copy of a message across accounts. The local store changes
/// first so the UI responds at once; the provider calls follow in the background.
/// </summary>
public sealed class MailActions(IMailStore store, IEnumerable<IMailProvider> providers)
{
    private readonly Dictionary<ProviderKind, IMailProvider> _providers = providers.ToDictionary(p => p.Kind);

    public event EventHandler<(string AccountId, Exception Error)>? Failed;

    /// <summary>Apply an action to a whole conversation (every copy in every account). Returns the server task.</summary>
    public Task ApplyToConversationAsync(string conversationKey, MailActionKind kind, CancellationToken ct)
    {
        var accounts = store.GetAccounts().ToDictionary(a => a.Id);
        var copies = store.GetConversation(conversationKey);
        var pending = new List<(Account Account, MailAction Action)>();

        foreach (var copy in copies)
        {
            if (!accounts.TryGetValue(copy.AccountId, out var account))
            {
                continue;
            }

            var updated = kind switch
            {
                MailActionKind.MarkRead => copy with { IsRead = true },
                MailActionKind.MarkUnread => copy with { IsRead = false },
                MailActionKind.Flag => copy with { IsFlagged = true },
                MailActionKind.Unflag => copy with { IsFlagged = false },
                MailActionKind.Archive when copy.Folder == FolderRole.Inbox => copy with { Folder = FolderRole.Archive },
                MailActionKind.Trash => copy with { Folder = FolderRole.Trash },
                _ => copy,
            };

            if (updated != copy)
            {
                store.UpsertMessage(updated, MessageKeys.DedupeKey(updated), conversationKey);
                pending.Add((account, new MailAction(copy.ProviderMessageId, kind)));
            }
        }

        return SendAsync(pending, ct);
    }

    // TODO(v1): persist pending actions in a queue table so they survive restarts and retry when offline.
    private async Task SendAsync(List<(Account Account, MailAction Action)> pending, CancellationToken ct)
    {
        foreach (var (account, action) in pending)
        {
            try
            {
                if (_providers.TryGetValue(account.Provider, out var provider))
                {
                    await provider.ApplyAsync(account, action, ct).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Failed?.Invoke(this, (account.Id, ex));
            }
        }
    }
}
