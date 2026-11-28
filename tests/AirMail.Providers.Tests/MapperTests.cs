using System.Text.Json;
using AirMail.Core.Model;
using AirMail.Providers.Gmail;
using AirMail.Providers.Microsoft;
using GmailMessage = Google.Apis.Gmail.v1.Data.Message;
using Google.Apis.Gmail.v1.Data;

namespace AirMail.Providers.Tests;

public class GmailMapperTests
{
    [Fact]
    public void MapsHeadersLabelsAndDate()
    {
        var m = new GmailMessage
        {
            Id = "g1",
            ThreadId = "t1",
            InternalDate = 1_764_000_000_000,
            Snippet = "See you &amp; bring snacks",
            LabelIds = ["INBOX", "STARRED"],
            Payload = new MessagePart
            {
                Headers =
                [
                    new MessagePartHeader { Name = "From", Value = "Alice Smith <alice@example.com>" },
                    new MessagePartHeader { Name = "To", Value = "me@gmail.com, \"Bob\" <bob@example.com>" },
                    new MessagePartHeader { Name = "Subject", Value = "Picnic" },
                    new MessagePartHeader { Name = "Message-Id", Value = "<p1@mail.example.com>" },
                    new MessagePartHeader { Name = "References", Value = "<a@x>\r\n <b@x>" },
                ],
            },
        };

        var mail = GmailMapper.ToMailMessage("gmail:me@gmail.com", m);

        Assert.Equal("alice@example.com", mail.From.Address);
        Assert.Equal("Alice Smith", mail.From.Name);
        Assert.Equal(["me@gmail.com", "bob@example.com"], mail.To.Select(a => a.Address));
        Assert.Equal("<p1@mail.example.com>", mail.InternetMessageId);
        Assert.Equal(["<a@x>", "<b@x>"], mail.References);
        Assert.Equal("See you & bring snacks", mail.Snippet);
        Assert.True(mail.IsRead); // No UNREAD label.
        Assert.True(mail.IsFlagged);
        Assert.Equal(FolderRole.Inbox, mail.Folder);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_764_000_000_000), mail.Date);
    }

    [Theory]
    [InlineData(new[] { "INBOX", "UNREAD" }, FolderRole.Inbox)]
    [InlineData(new[] { "SENT" }, FolderRole.Sent)]
    [InlineData(new[] { "SENT", "INBOX" }, FolderRole.Inbox)]
    [InlineData(new[] { "CATEGORY_UPDATES" }, FolderRole.Archive)]
    [InlineData(new[] { "TRASH", "INBOX" }, FolderRole.Trash)]
    [InlineData(new[] { "SPAM" }, FolderRole.Spam)]
    public void LabelsPickOneFolder(string[] labels, FolderRole expected) =>
        Assert.Equal(expected, GmailMapper.FolderFor(labels.ToHashSet()));

    [Fact]
    public void BadAddressHeaderDoesNotThrow() =>
        Assert.Single(GmailMapper.ParseAddresses("not an address <<"));
}

public class GraphMapperTests
{
    [Fact]
    public void MapsDeltaJson()
    {
        const string json = """
            {
              "value": [
                {
                  "id": "AAMk1",
                  "subject": "Quarterly numbers",
                  "bodyPreview": "Attached are...",
                  "from": { "emailAddress": { "name": "Finance", "address": "finance@contoso.com" } },
                  "toRecipients": [ { "emailAddress": { "address": "me@contoso.com" } } ],
                  "receivedDateTime": "2026-11-20T08:15:00Z",
                  "isRead": true,
                  "flag": { "flagStatus": "flagged" },
                  "hasAttachments": true,
                  "conversationId": "conv-9",
                  "internetMessageId": "<q4@contoso.com>"
                },
                { "id": "AAMk2", "@removed": { "reason": "deleted" } }
              ],
              "@odata.deltaLink": "https://graph.microsoft.com/v1.0/me/mailFolders/inbox/messages/delta?$deltatoken=abc"
            }
            """;

        var page = JsonSerializer.Deserialize<GraphPage<GraphMessage>>(json)!;
        Assert.NotNull(page.DeltaLink);
        Assert.NotNull(page.Value[1].Removed);

        var mail = GraphMapper.ToMailMessage("ms:x", page.Value[0], FolderRole.Inbox);
        Assert.Equal("finance@contoso.com", mail.From.Address);
        Assert.Equal("conv-9", mail.ProviderThreadId);
        Assert.Equal("<q4@contoso.com>", mail.InternetMessageId);
        Assert.True(mail.IsRead);
        Assert.True(mail.IsFlagged);
        Assert.True(mail.HasAttachments);
        Assert.Equal(new DateTimeOffset(2026, 11, 20, 8, 15, 0, TimeSpan.Zero), mail.Date);
    }

    [Fact]
    public void SyncsTheFourV1Folders() =>
        Assert.Equal(["inbox", "sentitems", "archive", "deleteditems"], GraphProvider.Folders.Keys);
}
