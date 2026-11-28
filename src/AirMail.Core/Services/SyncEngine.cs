using AirMail.Core.Abstractions;
using AirMail.Core.Model;

namespace AirMail.Core.Services;

/// <summary>
/// Pulls changes from every account into the local store. The UI reads the store and
/// listens to <see cref="Changed"/>; it never waits on the network to show mail.
/// </summary>
public sealed class SyncEngine
{
    private readonly IMailStore _store;
    private readonly IReadOnlyDictionary<ProviderKind, IMailProvider> _providers;
    private readonly ThreadResolver _threads;
    private readonly SyncOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public SyncEngine(IMailStore store, IEnumerable<IMailProvider> providers, SyncOptions? options = null)
    {
        _store = store;
        _providers = providers.ToDictionary(p => p.Kind);
        _threads = new ThreadResolver(store);
        _options = options ?? new SyncOptions();
    }

    /// <summary>Raised after an account's changes are written to the store.</summary>
    public event EventHandler<string>? Changed;

    /// <summary>Raised when one account fails to sync. Other accounts keep syncing.</summary>
    public event EventHandler<(string AccountId, Exception Error)>? Failed;

    /// <summary>Sync all accounts in parallel; one slow or failing account does not hold up the others.</summary>
    public async Task SyncAllAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var accounts = _store.GetAccounts();
            var fetches = accounts.Select(a => FetchAsync(a, ct)).ToList();

            // Fetch concurrently, then write to the store one account at a time as each finishes.
            while (fetches.Count > 0)
            {
                var done = await Task.WhenAny(fetches).ConfigureAwait(false);
                fetches.Remove(done);
                var (account, result, error) = await done.ConfigureAwait(false);
                if (error is not null)
                {
                    Failed?.Invoke(this, (account.Id, error));
                    continue;
                }

                Apply(account, result!);
                Changed?.Invoke(this, account.Id);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SyncAccountAsync(Account account, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var (_, result, error) = await FetchAsync(account, ct).ConfigureAwait(false);
            if (error is not null)
            {
                Failed?.Invoke(this, (account.Id, error));
                return;
            }

            Apply(account, result!);
            Changed?.Invoke(this, account.Id);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<(Account Account, SyncResult? Result, Exception? Error)> FetchAsync(Account account, CancellationToken ct)
    {
        try
        {
            if (!_providers.TryGetValue(account.Provider, out var provider))
            {
                throw new NotSupportedException($"No adapter for {account.Provider} accounts yet.");
            }

            var cursor = _store.GetSyncCursor(account.Id);
            var result = await provider.SyncAsync(account, cursor, _options, ct).ConfigureAwait(false);
            return (account, result, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return (account, null, ex);
        }
    }

    /// <summary>Write one sync result. Removals go first, so a message moved between folders is not lost.</summary>
    public void Apply(Account account, SyncResult result)
    {
        if (result.IsFullResync)
        {
            _store.ClearAccountMessages(account.Id);
        }

        _store.RemoveMessages(account.Id, result.RemovedProviderMessageIds);

        // Oldest first, so parents are stored before replies and replies find their thread.
        foreach (var message in result.Upserts.OrderBy(m => m.Date))
        {
            // A message already stored finds its own conversation through its Message-ID or thread id.
            _store.UpsertMessage(message, MessageKeys.DedupeKey(message), _threads.Resolve(message));
        }

        _store.SetSyncCursor(account.Id, result.NextCursor);
    }
}
