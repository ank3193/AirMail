using AirMail.Core.Abstractions;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Gmail.v1;
using Google.Apis.Services;

namespace AirMail.Providers.Gmail;

/// <summary>Creates authorised Gmail clients. Sign-in opens the system browser and listens on a loopback port.</summary>
public sealed class GmailClientFactory(GmailOptions options, ISecretStore secrets)
{
    private readonly SecretDataStore _store = new(secrets);

    /// <param name="userKey">Key the refresh token is stored under. Use a fresh key for a new sign-in.</param>
    public async Task<GmailService> CreateAsync(string userKey, CancellationToken ct)
    {
        var credential = await GoogleWebAuthorizationBroker.AuthorizeAsync(
            new ClientSecrets { ClientId = options.ClientId, ClientSecret = options.ClientSecret },
            GmailOptions.Scopes,
            userKey,
            ct,
            _store).ConfigureAwait(false);

        return new GmailService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "AirMail",
        });
    }

    public Task ForgetAsync(string userKey) => _store.DeleteAsync<TokenResponse>(userKey);

    /// <summary>Move a stored token to a new key, so a sign-in made under a temporary key belongs to the account.</summary>
    public async Task RenameAsync(string fromKey, string toKey)
    {
        var token = await _store.GetAsync<TokenResponse>(fromKey).ConfigureAwait(false);
        if (token is not null)
        {
            await _store.StoreAsync(toKey, token).ConfigureAwait(false);
            await _store.DeleteAsync<TokenResponse>(fromKey).ConfigureAwait(false);
        }
    }
}
