using AirMail.Core.Abstractions;
using AirMail.Core.Model;
using AirMail.Core.Services;
using AirMail.Core.Tests;

namespace AirMail.Storage.Tests;

/// <summary>End-to-end: fake providers feed the real sync engine and the real SQLite store.</summary>
public sealed class MergedInboxTests : IDisposable
{
    private static readonly Account Gmail = new("gmail:me@gmail.com", ProviderKind.Gmail, "me@gmail.com", "Gmail", "#D93025", 0);
    private static readonly Account Outlook = new("ms:me@outlook.com", ProviderKind.Microsoft, "me@outlook.com", "Outlook", "#0F6CBD", 1);

    private readonly SqliteMailStore _store = new(":memory:");
    private readonly FakeProvider _gmail = new(ProviderKind.Gmail);
    private readonly FakeProvider _outlook = new(ProviderKind.Microsoft);
    private readonly SyncEngine _engine;

    public MergedInboxTests()
    {
        _store.SaveAccount(Gmail);
        _store.SaveAccount(Outlook);
        _engine = new SyncEngine(_store, [_gmail, _outlook]);
    }

    public void Dispose() => _store.Dispose();

    [Fact]
    public async Task InboxMergesAccountsNewestFirst()
    {
        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<1@x>", "From Gmail", minutes: 1));
        _outlook.Next(TestMail.Message(Outlook.Id, "m1", "<2@x>", "From Outlook", minutes: 2));

        await _engine.SyncAllAsync(CancellationToken.None);

        var inbox = _store.GetInbox(50);
        Assert.Equal(["From Outlook", "From Gmail"], inbox.Select(r => r.Subject));
        Assert.Single(_store.GetInbox(50, accountId: Gmail.Id));
    }

    [Fact]
    public async Task SameEmailInTwoAccountsShowsOnceWithBothAccounts()
    {
        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<same@x>", "Team lunch"));
        _outlook.Next(TestMail.Message(Outlook.Id, "m1", "<same@x>", "Team lunch"));

        await _engine.SyncAllAsync(CancellationToken.None);

        var row = Assert.Single(_store.GetInbox(50));
        Assert.Equal(1, row.MessageCount);
        Assert.Equal([Gmail.Id, Outlook.Id], row.AccountIds.Order());
    }

    [Fact]
    public async Task ReplyInAnotherAccountJoinsTheConversation()
    {
        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<root@x>", "Trip plan", minutes: 0));
        _outlook.Next(TestMail.Message(Outlook.Id, "m1", "<r1@x>", "Re: Trip plan", minutes: 5, inReplyTo: "<root@x>", references: ["<root@x>"]));

        await _engine.SyncAllAsync(CancellationToken.None);

        var row = Assert.Single(_store.GetInbox(50));
        Assert.Equal(2, row.MessageCount);
        Assert.Equal("Re: Trip plan", row.Subject);
    }

    [Fact]
    public async Task ParentArrivingAfterItsReplyStillJoins()
    {
        _outlook.Next(TestMail.Message(Outlook.Id, "m1", "<r1@x>", "Re: Budget", minutes: 5, inReplyTo: "<root@x>"));
        await _engine.SyncAllAsync(CancellationToken.None);

        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<root@x>", "Budget", minutes: 0));
        await _engine.SyncAllAsync(CancellationToken.None);

        Assert.Single(_store.GetInbox(50));
    }

    [Fact]
    public async Task ProviderThreadGroupsMessagesWithoutHeaders()
    {
        // Graph does not return In-Reply-To in delta sync; the conversation id still groups them.
        _outlook.Next(
            TestMail.Message(Outlook.Id, "m1", "<a@x>", "Status", thread: "conv-1"),
            TestMail.Message(Outlook.Id, "m2", "<b@x>", "RE: Status", thread: "conv-1", minutes: 3));

        await _engine.SyncAllAsync(CancellationToken.None);

        Assert.Equal(2, Assert.Single(_store.GetInbox(50)).MessageCount);
    }

    [Fact]
    public async Task SubjectFallbackNeedsAReplyAndASharedParticipant()
    {
        _gmail.Next(
            TestMail.Message(Gmail.Id, "g1", "<a@x>", "Invoice", from: "billing@shop.com"),
            TestMail.Message(Gmail.Id, "g2", "<b@x>", "Invoice", from: "other@vendor.com", minutes: 1),
            TestMail.Message(Gmail.Id, "g3", "<c@x>", "Re: Invoice", from: "me@gmail.com", to: ["billing@shop.com"], minutes: 2));

        await _engine.SyncAllAsync(CancellationToken.None);

        // g2 has the same subject but is not a reply: it stays on its own. g3 joins g1.
        var counts = _store.GetInbox(50).Select(r => r.MessageCount).Order();
        Assert.Equal([1, 2], counts);
    }

    [Fact]
    public async Task MovingOutOfInboxRemovesTheRow()
    {
        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<a@x>", "Receipt"));
        await _engine.SyncAllAsync(CancellationToken.None);

        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<a@x>", "Receipt", folder: FolderRole.Archive));
        await _engine.SyncAllAsync(CancellationToken.None);

        Assert.Empty(_store.GetInbox(50));
        Assert.Single(_store.Search("receipt"));
    }

    [Fact]
    public async Task RemovedMessagesDisappear()
    {
        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<a@x>", "Gone soon"));
        await _engine.SyncAllAsync(CancellationToken.None);

        _gmail.NextRemoved("g1");
        await _engine.SyncAllAsync(CancellationToken.None);

        Assert.Empty(_store.GetInbox(50));
    }

    [Fact]
    public async Task CursorIsSavedAndPassedBack()
    {
        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<a@x>"));
        await _engine.SyncAllAsync(CancellationToken.None);
        await _engine.SyncAllAsync(CancellationToken.None);

        Assert.Equal([null, "cursor-1"], _gmail.CursorsSeen);
        Assert.Equal("cursor-2", _store.GetSyncCursor(Gmail.Id));
    }

    [Fact]
    public async Task OneFailingAccountDoesNotBlockTheOthers()
    {
        _gmail.FailNext = new HttpRequestException("offline");
        _outlook.Next(TestMail.Message(Outlook.Id, "m1", "<a@x>", "Still here"));
        var failures = new List<string>();
        _engine.Failed += (_, e) => failures.Add(e.AccountId);

        await _engine.SyncAllAsync(CancellationToken.None);

        Assert.Equal([Gmail.Id], failures);
        Assert.Single(_store.GetInbox(50));
    }

    [Fact]
    public async Task SearchFindsAcrossAccountsByPrefix()
    {
        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<a@x>", "Quarterly report"));
        _outlook.Next(TestMail.Message(Outlook.Id, "m1", "<b@x>", "Holiday photos"));
        await _engine.SyncAllAsync(CancellationToken.None);

        Assert.Equal("Quarterly report", Assert.Single(_store.Search("quart")).Subject);
        Assert.Empty(_store.Search("\"\"\""));
    }

    [Fact]
    public async Task ActionsApplyToEveryCopyAndReachEachProvider()
    {
        _gmail.Next(TestMail.Message(Gmail.Id, "g1", "<same@x>", "Shared"));
        _outlook.Next(TestMail.Message(Outlook.Id, "m1", "<same@x>", "Shared"));
        await _engine.SyncAllAsync(CancellationToken.None);
        var key = Assert.Single(_store.GetInbox(50)).ConversationKey;

        var actions = new MailActions(_store, [_gmail, _outlook]);
        await actions.ApplyToConversationAsync(key, MailActionKind.Archive, CancellationToken.None);

        Assert.Empty(_store.GetInbox(50));
        Assert.Equal(["g1"], _gmail.Applied.Select(a => a.ProviderMessageId));
        Assert.Equal(["m1"], _outlook.Applied.Select(a => a.ProviderMessageId));
    }

    [Fact]
    public void RemovingAnAccountRemovesItsMail()
    {
        _store.UpsertMessage(TestMail.Message(Gmail.Id, "g1", "<a@x>"), "mid:a@x", "c:1");
        _store.RemoveAccount(Gmail.Id);

        Assert.Empty(_store.GetInbox(50));
        Assert.Equal([Outlook.Id], _store.GetAccounts().Select(a => a.Id));
    }

    private sealed class FakeProvider(ProviderKind kind) : IMailProvider
    {
        private readonly Queue<SyncResult> _results = new();
        private int _cursor;

        public ProviderKind Kind => kind;

        public List<string?> CursorsSeen { get; } = [];

        public List<MailAction> Applied { get; } = [];

        public Exception? FailNext { get; set; }

        public void Next(params MailMessage[] messages) => _results.Enqueue(new SyncResult(messages, [], ""));

        public void NextRemoved(params string[] ids) => _results.Enqueue(new SyncResult([], ids, ""));

        public Task<SyncResult> SyncAsync(Account account, string? cursor, SyncOptions options, CancellationToken ct)
        {
            CursorsSeen.Add(cursor);
            if (FailNext is { } error)
            {
                FailNext = null;
                return Task.FromException<SyncResult>(error);
            }

            var next = _results.Count > 0 ? _results.Dequeue() : new SyncResult([], [], "");
            return Task.FromResult(next with { NextCursor = $"cursor-{++_cursor}" });
        }

        public Task SendAsync(Account account, OutgoingMessage message, CancellationToken ct) => Task.CompletedTask;

        public Task ApplyAsync(Account account, MailAction action, CancellationToken ct)
        {
            Applied.Add(action);
            return Task.CompletedTask;
        }
    }
}
