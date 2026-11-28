using AirMail.Core.Abstractions;
using AirMail.Core.Model;
using Microsoft.Identity.Client;

namespace AirMail.Providers.Microsoft;

/// <summary>Settings for the Microsoft Entra app registration (personal and work accounts).</summary>
/// <param name="ClientId">Application (client) id of the multi-tenant public client app.</param>
/// <param name="Configure">
/// Lets the Windows app plug in the Windows sign-in broker (WAM) and the parent window,
/// so users can pick an account already signed in to Windows.
/// </param>
public sealed record MicrosoftOptions(string ClientId, Func<PublicClientApplicationBuilder, PublicClientApplicationBuilder>? Configure = null)
{
    public static readonly string[] Scopes = ["Mail.ReadWrite", "Mail.Send", "offline_access", "User.Read"];
}

/// <summary>
/// One MSAL client for every Microsoft account. The "common" authority accepts Hotmail and
/// Outlook.com accounts as well as Microsoft 365 work and school accounts.
/// </summary>
public sealed class MicrosoftAuth : IAccountAuthenticator
{
    private const string CacheKey = "msal:cache";
    private readonly IPublicClientApplication _app;
    private readonly ISecretStore _secrets;

    public MicrosoftAuth(MicrosoftOptions options, ISecretStore secrets)
    {
        _secrets = secrets;
        var builder = PublicClientApplicationBuilder.Create(options.ClientId)
            .WithAuthority(AzureCloudInstance.AzurePublic, "common")
            .WithRedirectUri("http://localhost");
        _app = (options.Configure?.Invoke(builder) ?? builder).Build();

        // Keep MSAL's token cache encrypted in the secret store.
        _app.UserTokenCache.SetBeforeAccess(args => args.TokenCache.DeserializeMsalV3(_secrets.Get(CacheKey)));
        _app.UserTokenCache.SetAfterAccess(args =>
        {
            if (args.HasStateChanged)
            {
                _secrets.Set(CacheKey, args.TokenCache.SerializeMsalV3());
            }
        });
    }

    public ProviderKind Kind => ProviderKind.Microsoft;

    public async Task<Account> SignInAsync(CancellationToken ct)
    {
        var result = await _app.AcquireTokenInteractive(MicrosoftOptions.Scopes)
            .WithPrompt(Prompt.SelectAccount)
            .ExecuteAsync(ct).ConfigureAwait(false);

        var email = result.Account.Username;
        return new Account(AccountId(result.Account), ProviderKind.Microsoft, email, email, "#0F6CBD");
    }

    public async Task SignOutAsync(Account account, CancellationToken ct)
    {
        var msal = await FindAsync(account).ConfigureAwait(false);
        if (msal is not null)
        {
            await _app.RemoveAsync(msal).ConfigureAwait(false);
        }
    }

    /// <summary>A Graph access token for this account, refreshed silently when needed.</summary>
    public async Task<string> GetTokenAsync(Account account, CancellationToken ct)
    {
        var msal = await FindAsync(account).ConfigureAwait(false)
            ?? throw new InvalidOperationException($"Sign in again to {account.Email}.");
        try
        {
            var result = await _app.AcquireTokenSilent(MicrosoftOptions.Scopes, msal).ExecuteAsync(ct).ConfigureAwait(false);
            return result.AccessToken;
        }
        catch (MsalUiRequiredException ex)
        {
            throw new InvalidOperationException($"Sign in again to {account.Email}.", ex);
        }
    }

    private async Task<IAccount?> FindAsync(Account account)
    {
        var all = await _app.GetAccountsAsync().ConfigureAwait(false);
        return all.FirstOrDefault(a => AccountId(a) == account.Id);
    }

    private static string AccountId(IAccount a) => "ms:" + a.HomeAccountId.Identifier;
}
