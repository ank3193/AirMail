using System.Collections.ObjectModel;
using AirMail.App.Services;
using AirMail.Core.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Media;

namespace AirMail.App.ViewModels;

/// <summary>
/// The whole window's state. Everything shown comes from the local store, so the list
/// paints immediately; network sync runs on a background thread and triggers a reload.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private const int PageSize = 300;

    /// <summary>Colours handed to accounts in the order they are added.</summary>
    private static readonly string[] Palette = ["#0F6CBD", "#D93025", "#6B4FBB", "#0B8A5F", "#C4581A", "#2B88D8", "#B4009E", "#5C7080"];

    private readonly AppServices _services;
    private readonly DispatcherQueue _ui;
    private readonly Dictionary<string, Account> _accounts = [];
    private readonly Dictionary<string, SolidColorBrush> _brushes = [];
    private string? _accountFilter;
    private string _searchText = "";
    private InboxRowItem? _selected;
    private string _status = "";
    private bool _isSyncing;
    private string? _error;

    public MainViewModel(AppServices services, DispatcherQueue ui)
    {
        _services = services;
        _ui = ui;
        _services.Engine.Changed += (_, _) => _ui.TryEnqueue(Reload);
        _services.Engine.Failed += (_, e) => _ui.TryEnqueue(() => ShowError(AccountName(e.AccountId), e.Error));
        _services.Actions.Failed += (_, e) => _ui.TryEnqueue(() => ShowError(AccountName(e.AccountId), e.Error));
        Error = services.SetupProblem;
    }

    public ObservableCollection<AccountItem> Accounts { get; } = [];

    public ObservableCollection<InboxRowItem> Rows { get; } = [];

    public ObservableCollection<MessageItem> Conversation { get; } = [];

    public string Status { get => _status; private set => SetProperty(ref _status, value); }

    public bool IsSyncing { get => _isSyncing; private set => SetProperty(ref _isSyncing, value); }

    public string? Error
    {
        get => _error;
        set
        {
            if (SetProperty(ref _error, value))
            {
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => !string.IsNullOrEmpty(_error);

    public bool HasSelection => _selected is not null;

    public string SelectedSubject => _selected?.Subject ?? "";

    public bool CanAddMicrosoft => _services.Authenticators.ContainsKey(ProviderKind.Microsoft);

    public bool CanAddGmail => _services.Authenticators.ContainsKey(ProviderKind.Gmail);

    /// <summary>Show what is already stored. Called before the window first paints.</summary>
    public void Reload()
    {
        LoadAccounts();
        LoadRows();
    }

    public async Task SyncAsync()
    {
        if (IsSyncing || _accounts.Count == 0)
        {
            return;
        }

        IsSyncing = true;
        Status = "Syncing…";
        try
        {
            await Task.Run(() => _services.Engine.SyncAllAsync(CancellationToken.None));
            Status = $"Updated {DateTime.Now:HH:mm}";
        }
        finally
        {
            IsSyncing = false;
        }
    }

    public async Task AddAccountAsync(ProviderKind kind)
    {
        if (!_services.Authenticators.TryGetValue(kind, out var authenticator))
        {
            return;
        }

        try
        {
            var signedIn = await authenticator.SignInAsync(CancellationToken.None);
            var existing = _accounts.GetValueOrDefault(signedIn.Id);
            var count = _accounts.Count;
            var account = existing ?? signedIn with { Color = Palette[count % Palette.Length], SortOrder = count };
            _services.Store.SaveAccount(account);
            Reload();
            Status = $"Added {account.Email}. Fetching mail…";
            await Task.Run(() => _services.Engine.SyncAccountAsync(account, CancellationToken.None));
            Status = $"Updated {DateTime.Now:HH:mm}";
        }
        catch (Exception ex)
        {
            ShowError(kind == ProviderKind.Gmail ? "Gmail" : "Microsoft", ex);
        }
    }

    public void SelectAccount(AccountItem? item)
    {
        _accountFilter = item?.AccountId;
        LoadRows();
    }

    public void Search(string text)
    {
        _searchText = text.Trim();
        LoadRows();
    }

    public void SelectRow(InboxRowItem? row)
    {
        _selected = row;
        Conversation.Clear();
        if (row is not null)
        {
            // Copies of the same email in two accounts show once, tagged with every account.
            foreach (var group in _services.Store.GetConversation(row.Row.ConversationKey)
                         .GroupBy(m => m.InternetMessageId ?? m.ProviderMessageId))
            {
                var first = group.First();
                var label = string.Join(", ", group.Select(m => AccountName(m.AccountId)).Distinct());
                Conversation.Add(new MessageItem(first, label, BrushFor(first.AccountId)));
            }

            if (row.Row.HasUnread)
            {
                _ = _services.Actions.ApplyToConversationAsync(row.Row.ConversationKey, MailActionKind.MarkRead, CancellationToken.None);
            }
        }

        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedSubject));
    }

    /// <summary>Archive, delete, flag or mark the selected conversation. The list updates before the server answers.</summary>
    public void Apply(MailActionKind kind)
    {
        if (_selected is null)
        {
            return;
        }

        var key = _selected.Row.ConversationKey;
        var task = _services.Actions.ApplyToConversationAsync(key, kind, CancellationToken.None);
        LoadRows();
        if (kind is MailActionKind.Archive or MailActionKind.Trash)
        {
            SelectRow(null);
        }

        _ = task;
    }

    private void LoadAccounts()
    {
        _accounts.Clear();
        Accounts.Clear();
        var all = _services.Store.GetAccounts();
        Accounts.Add(new AccountItem(null, "All inboxes", $"{all.Count} accounts", Format.Brush("#808080")));
        foreach (var a in all)
        {
            _accounts[a.Id] = a;
            _brushes[a.Id] = Format.Brush(a.Color);
            Accounts.Add(new AccountItem(a.Id, a.DisplayName, ProviderName(a.Provider), _brushes[a.Id]));
        }
    }

    private void LoadRows()
    {
        var rows = _searchText.Length > 0
            ? _services.Store.Search(_searchText, PageSize)
            : _services.Store.GetInbox(PageSize, 0, _accountFilter);

        Rows.Clear();
        foreach (var r in rows)
        {
            Rows.Add(new InboxRowItem(r, r.AccountIds.Select(BrushFor).ToList()));
        }
    }

    private SolidColorBrush BrushFor(string accountId) =>
        _brushes.TryGetValue(accountId, out var b) ? b : Format.Brush("#808080");

    private string AccountName(string accountId) =>
        _accounts.TryGetValue(accountId, out var a) ? a.Email : accountId;

    private void ShowError(string where, Exception ex) => Error = $"{where}: {ex.Message}";

    private static string ProviderName(ProviderKind kind) => kind switch
    {
        ProviderKind.Gmail => "Gmail",
        ProviderKind.Microsoft => "Outlook / Microsoft 365",
        _ => "IMAP",
    };
}
