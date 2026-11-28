using AirMail.Core.Model;

namespace AirMail.Core.Abstractions;

/// <summary>
/// One adapter per provider family. Adapters only translate between the provider
/// and <see cref="MailMessage"/>; dedupe, threading and storage live in the core.
/// </summary>
public interface IMailProvider
{
    ProviderKind Kind { get; }

    /// <summary>Fetch changes since <paramref name="cursor"/>, or the initial window when it is null.</summary>
    Task<SyncResult> SyncAsync(Account account, string? cursor, SyncOptions options, CancellationToken ct);

    Task SendAsync(Account account, OutgoingMessage message, CancellationToken ct);

    Task ApplyAsync(Account account, MailAction action, CancellationToken ct);
}

/// <summary>Interactive sign-in that ends with a usable <see cref="Account"/>.</summary>
public interface IAccountAuthenticator
{
    ProviderKind Kind { get; }

    Task<Account> SignInAsync(CancellationToken ct);

    Task SignOutAsync(Account account, CancellationToken ct);
}
