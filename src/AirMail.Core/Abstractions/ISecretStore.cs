namespace AirMail.Core.Abstractions;

/// <summary>
/// Encrypted storage for refresh tokens, token caches and app passwords.
/// On Windows this is backed by DPAPI, so secrets are readable only by the signed-in Windows user.
/// </summary>
public interface ISecretStore
{
    byte[]? Get(string key);

    void Set(string key, byte[] value);

    void Delete(string key);
}
