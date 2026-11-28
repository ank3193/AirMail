using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AirMail.Core.Abstractions;
using AirMail.Core.Model;

namespace AirMail.Providers.Microsoft;

/// <summary>
/// Microsoft Graph adapter for Hotmail, Outlook.com and Microsoft 365. Each synced folder has
/// its own delta link; the cursor is those links as JSON. Immutable ids keep a message's id
/// stable when it moves between folders.
/// </summary>
public sealed class GraphProvider(MicrosoftAuth auth, HttpClient http) : IMailProvider
{
    private const string Graph = "https://graph.microsoft.com/v1.0";
    private const string Select = "subject,bodyPreview,from,toRecipients,ccRecipients,receivedDateTime,isRead,flag,hasAttachments,conversationId,internetMessageId";

    /// <summary>Folders synced in v1, by Graph well-known name.</summary>
    internal static readonly IReadOnlyDictionary<string, FolderRole> Folders = new Dictionary<string, FolderRole>
    {
        ["inbox"] = FolderRole.Inbox,
        ["sentitems"] = FolderRole.Sent,
        ["archive"] = FolderRole.Archive,
        ["deleteditems"] = FolderRole.Trash,
    };

    public ProviderKind Kind => ProviderKind.Microsoft;

    public async Task<SyncResult> SyncAsync(Account account, string? cursor, SyncOptions options, CancellationToken ct)
    {
        var token = await auth.GetTokenAsync(account, ct).ConfigureAwait(false);
        var links = cursor is null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(cursor) ?? [];
        var since = DateTimeOffset.UtcNow - options.InitialWindow;

        var upserts = new List<MailMessage>();
        var removed = new List<string>();
        var next = new Dictionary<string, string>();

        foreach (var (folder, role) in Folders)
        {
            var url = links.GetValueOrDefault(folder)
                ?? $"{Graph}/me/mailFolders/{folder}/messages/delta?$select={Select}&$filter=receivedDateTime+ge+{since.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}";

            while (true)
            {
                var page = await GetAsync<GraphPage<GraphMessage>>(url, token, ct).ConfigureAwait(false);
                foreach (var m in page.Value)
                {
                    if (m.Removed is not null)
                    {
                        removed.Add(m.Id);
                    }
                    else
                    {
                        upserts.Add(GraphMapper.ToMailMessage(account.Id, m, role));
                    }
                }

                if (page.NextLink is not null)
                {
                    url = page.NextLink;
                    continue;
                }

                if (page.DeltaLink is not null)
                {
                    next[folder] = page.DeltaLink;
                }

                break;
            }
        }

        // A message moved from Inbox to Archive shows as removed from one folder and added to the other.
        // The engine applies removals before upserts, so it ends up in the right place.
        return new SyncResult(upserts, removed, JsonSerializer.Serialize(next));
    }

    public async Task SendAsync(Account account, OutgoingMessage message, CancellationToken ct)
    {
        var token = await auth.GetTokenAsync(account, ct).ConfigureAwait(false);
        var graphMessage = new
        {
            subject = message.Subject,
            body = new { contentType = "Text", content = message.TextBody },
            toRecipients = message.To.Select(Recipient),
            ccRecipients = message.Cc.Select(Recipient),
            bccRecipients = message.Bcc.Select(Recipient),
        };

        if (message.ReplyTo is { } parent)
        {
            // Graph's reply keeps the conversation and the threading headers; the text goes in as the comment.
            await PostAsync($"{Graph}/me/messages/{Uri.EscapeDataString(parent.ProviderMessageId)}/reply", token,
                new { message = new { toRecipients = graphMessage.toRecipients, ccRecipients = graphMessage.ccRecipients }, comment = message.TextBody }, ct).ConfigureAwait(false);
            return;
        }

        await PostAsync($"{Graph}/me/sendMail", token, new { message = graphMessage, saveToSentItems = true }, ct).ConfigureAwait(false);
    }

    public async Task ApplyAsync(Account account, MailAction action, CancellationToken ct)
    {
        var token = await auth.GetTokenAsync(account, ct).ConfigureAwait(false);
        var url = $"{Graph}/me/messages/{Uri.EscapeDataString(action.ProviderMessageId)}";
        switch (action.Kind)
        {
            case MailActionKind.MarkRead or MailActionKind.MarkUnread:
                await PatchAsync(url, token, new { isRead = action.Kind == MailActionKind.MarkRead }, ct).ConfigureAwait(false);
                break;
            case MailActionKind.Flag or MailActionKind.Unflag:
                await PatchAsync(url, token, new { flag = new { flagStatus = action.Kind == MailActionKind.Flag ? "flagged" : "notFlagged" } }, ct).ConfigureAwait(false);
                break;
            case MailActionKind.Archive:
                await PostAsync(url + "/move", token, new { destinationId = "archive" }, ct).ConfigureAwait(false);
                break;
            case MailActionKind.Trash:
                await PostAsync(url + "/move", token, new { destinationId = "deleteditems" }, ct).ConfigureAwait(false);
                break;
        }
    }

    private static object Recipient(EmailAddress a) => new { emailAddress = new { address = a.Address, name = a.Name } };

    private async Task<T> GetAsync<T>(string url, string token, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Get, url, token);
        request.Headers.Add("Prefer", "odata.maxpagesize=100");
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(ct).ConfigureAwait(false))!;
    }

    private async Task PostAsync(string url, string token, object body, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Post, url, token);
        request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    private async Task PatchAsync(string url, string token, object body, CancellationToken ct)
    {
        using var request = Request(HttpMethod.Patch, url, token);
        request.Content = JsonContent.Create(body);
        using var response = await http.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }

    private static HttpRequestMessage Request(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Prefer", "IdType=\"ImmutableId\"");
        return request;
    }
}

internal static class GraphMapper
{
    public static MailMessage ToMailMessage(string accountId, GraphMessage m, FolderRole folder) => new()
    {
        AccountId = accountId,
        ProviderMessageId = m.Id,
        ProviderThreadId = m.ConversationId,
        InternetMessageId = m.InternetMessageId,
        Subject = m.Subject ?? "",
        From = Address(m.From) ?? new EmailAddress("unknown"),
        To = (m.ToRecipients ?? []).Select(Address).OfType<EmailAddress>().ToList(),
        Cc = (m.CcRecipients ?? []).Select(Address).OfType<EmailAddress>().ToList(),
        Date = m.ReceivedDateTime ?? DateTimeOffset.UtcNow,
        Snippet = m.BodyPreview ?? "",
        IsRead = m.IsRead ?? false,
        IsFlagged = string.Equals(m.Flag?.FlagStatus, "flagged", StringComparison.OrdinalIgnoreCase),
        Folder = folder,
        HasAttachments = m.HasAttachments ?? false,
    };

    private static EmailAddress? Address(GraphRecipient? r) =>
        r?.EmailAddress?.Address is { Length: > 0 } address ? new EmailAddress(address, r.EmailAddress.Name) : null;
}
