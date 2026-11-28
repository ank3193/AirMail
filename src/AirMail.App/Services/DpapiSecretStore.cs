using System.Security.Cryptography;
using System.Text;
using AirMail.Core.Abstractions;

namespace AirMail.App.Services;

/// <summary>
/// Secrets encrypted with DPAPI for the current Windows user, one file per key under
/// %LOCALAPPDATA%\AirMail\secrets. Another Windows user, or a copied file, cannot decrypt them.
/// </summary>
public sealed class DpapiSecretStore(string folder) : ISecretStore
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AirMail.secrets.v1");

    public byte[]? Get(string key)
    {
        var path = PathFor(key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public void Set(string key, byte[] value)
    {
        Directory.CreateDirectory(folder);
        var path = PathFor(key);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, ProtectedData.Protect(value, Entropy, DataProtectionScope.CurrentUser));
        File.Move(temp, path, overwrite: true);
    }

    public void Delete(string key)
    {
        var path = PathFor(key);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private string PathFor(string key) =>
        Path.Combine(folder, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".bin");
}
