using AirMail.Core.Abstractions;
using AirMail.Core.Model;

namespace AirMail.Providers.Gmail;

public sealed class GmailAuthenticator(GmailClientFactory clients) : IAccountAuthenticator
{
    public ProviderKind Kind => ProviderKind.Gmail;

    public async Task<Account> SignInAsync(CancellationToken ct)
    {
        // We only learn the address after sign-in, so sign in under a temporary key and then move the token.
        var tempKey = "pending-" + Guid.NewGuid().ToString("N");
        string email;
        using (var service = await clients.CreateAsync(tempKey, ct).ConfigureAwait(false))
        {
            var profile = await service.Users.GetProfile("me").ExecuteAsync(ct).ConfigureAwait(false);
            email = profile.EmailAddress;
        }

        var id = AccountId(email);
        await clients.RenameAsync(tempKey, id).ConfigureAwait(false);
        return new Account(id, ProviderKind.Gmail, email, email, "#D93025");
    }

    public Task SignOutAsync(Account account, CancellationToken ct) => clients.ForgetAsync(account.Id);

    public static string AccountId(string email) => "gmail:" + email.ToLowerInvariant();
}
