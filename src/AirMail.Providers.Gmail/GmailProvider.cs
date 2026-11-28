using System.Net;
using AirMail.Core.Abstractions;
using AirMail.Core.Model;
using AirMail.Core.Services;
using Google;
using Google.Apis.Gmail.v1;
using Google.Apis.Gmail.v1.Data;
using GmailMessage = Google.Apis.Gmail.v1.Data.Message;

namespace AirMail.Providers.Gmail;

/// <summary>
/// Gmail adapter. First sync lists the initial window; later syncs read the history log from the
/// saved historyId, which returns only what changed. The cursor is that historyId.
/// </summary>
public sealed class GmailProvider(GmailClientFactory clients) : IMailProvider
{
    private const int Parallelism = 8;

    public ProviderKind Kind => ProviderKind.Gmail;

    public async Task<SyncResult> SyncAsync(Account account, string? cursor, SyncOptions options, CancellationToken ct)
    {
        using var gmail = await clients.CreateAsync(account.Id, ct).ConfigureAwait(false);

        if (cursor is not null && ulong.TryParse(cursor, out var historyId))
        {
            try
            {
                return await IncrementalAsync(gmail, account, historyId, ct).ConfigureAwait(false);
            }
            catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.NotFound)
            {
                // History is only kept for a limited time; start over.
                var full = await FullAsync(gmail, account, options, ct).ConfigureAwait(false);
                return full with { IsFullResync = true };
            }
        }

        return await FullAsync(gmail, account, options, ct).ConfigureAwait(false);
    }

    private static async Task<SyncResult> FullAsync(GmailService gmail, Account account, SyncOptions options, CancellationToken ct)
    {
        // Take the historyId first, so nothing that changes during the listing is missed next time.
        var profile = await gmail.Users.GetProfile("me").ExecuteAsync(ct).ConfigureAwait(false);
        var days = Math.Max(1, (int)options.InitialWindow.TotalDays);

        var ids = new List<string>();
        string? page = null;
        do
        {
            var list = gmail.Users.Messages.List("me");
            list.Q = $"newer_than:{days}d";
            list.MaxResults = 500;
            list.PageToken = page;
            var response = await list.ExecuteAsync(ct).ConfigureAwait(false);
            ids.AddRange(response.Messages?.Select(m => m.Id) ?? []);
            page = response.NextPageToken;
        }
        while (page is not null);

        var messages = await FetchAsync(gmail, account, ids, ct).ConfigureAwait(false);
        return new SyncResult(messages, [], profile.HistoryId?.ToString() ?? "");
    }

    private static async Task<SyncResult> IncrementalAsync(GmailService gmail, Account account, ulong startHistoryId, CancellationToken ct)
    {
        var changed = new HashSet<string>();
        var deleted = new HashSet<string>();
        var latest = startHistoryId;
        string? page = null;
        do
        {
            var req = gmail.Users.History.List("me");
            req.StartHistoryId = startHistoryId;
            req.PageToken = page;
            req.MaxResults = 500;
            var response = await req.ExecuteAsync(ct).ConfigureAwait(false);
            foreach (var h in response.History ?? [])
            {
                foreach (var m in h.MessagesAdded ?? [])
                {
                    changed.Add(m.Message.Id);
                }

                foreach (var m in h.LabelsAdded ?? [])
                {
                    changed.Add(m.Message.Id);
                }

                foreach (var m in h.LabelsRemoved ?? [])
                {
                    changed.Add(m.Message.Id);
                }

                foreach (var m in h.MessagesDeleted ?? [])
                {
                    deleted.Add(m.Message.Id);
                }
            }

            latest = Math.Max(latest, response.HistoryId ?? latest);
            page = response.NextPageToken;
        }
        while (page is not null);

        changed.ExceptWith(deleted);
        var messages = await FetchAsync(gmail, account, changed, ct).ConfigureAwait(false);
        return new SyncResult(messages, [.. deleted], latest.ToString());
    }

    // TODO(perf): switch to Gmail batch requests (up to 100 per HTTP call) for large first syncs.
    private static async Task<IReadOnlyList<MailMessage>> FetchAsync(GmailService gmail, Account account, IEnumerable<string> ids, CancellationToken ct)
    {
        var results = new List<MailMessage>();
        var gate = new SemaphoreSlim(Parallelism);
        var tasks = ids.Select(async id =>
        {
            await gate.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var get = gmail.Users.Messages.Get("me", id);
                get.Format = UsersResource.MessagesResource.GetRequest.FormatEnum.Metadata;
                get.MetadataHeaders = GmailMapper.MetadataHeaders;
                return await get.ExecuteAsync(ct).ConfigureAwait(false);
            }
            catch (GoogleApiException ex) when (ex.HttpStatusCode == HttpStatusCode.NotFound)
            {
                return null; // Deleted between listing and fetching.
            }
            finally
            {
                gate.Release();
            }
        });

        foreach (var m in await Task.WhenAll(tasks).ConfigureAwait(false))
        {
            if (m is not null)
            {
                results.Add(GmailMapper.ToMailMessage(account.Id, m));
            }
        }

        return results;
    }

    public async Task SendAsync(Account account, OutgoingMessage message, CancellationToken ct)
    {
        using var gmail = await clients.CreateAsync(account.Id, ct).ConfigureAwait(false);
        var raw = MimeBuilder.ToBase64Url(MimeBuilder.Build(message));
        var body = new GmailMessage { Raw = raw, ThreadId = message.ReplyTo?.ProviderThreadId };
        await gmail.Users.Messages.Send(body, "me").ExecuteAsync(ct).ConfigureAwait(false);
    }

    public async Task ApplyAsync(Account account, MailAction action, CancellationToken ct)
    {
        using var gmail = await clients.CreateAsync(account.Id, ct).ConfigureAwait(false);
        if (action.Kind == MailActionKind.Trash)
        {
            await gmail.Users.Messages.Trash("me", action.ProviderMessageId).ExecuteAsync(ct).ConfigureAwait(false);
            return;
        }

        var (add, remove) = action.Kind switch
        {
            MailActionKind.MarkRead => (Array.Empty<string>(), new[] { "UNREAD" }),
            MailActionKind.MarkUnread => (["UNREAD"], []),
            MailActionKind.Flag => (["STARRED"], []),
            MailActionKind.Unflag => ([], ["STARRED"]),
            MailActionKind.Archive => ([], ["INBOX"]),
            _ => throw new NotSupportedException(action.Kind.ToString()),
        };

        var request = new ModifyMessageRequest { AddLabelIds = add, RemoveLabelIds = remove };
        await gmail.Users.Messages.Modify(request, "me", action.ProviderMessageId).ExecuteAsync(ct).ConfigureAwait(false);
    }
}
