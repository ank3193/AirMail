using System.Text;
using System.Text.Json;
using AirMail.Core.Abstractions;
using Google.Apis.Util.Store;

namespace AirMail.Providers.Gmail;

/// <summary>Keeps Google's refresh tokens in AirMail's encrypted secret store instead of plain files.</summary>
internal sealed class SecretDataStore(ISecretStore secrets) : IDataStore
{
    private static string Key<T>(string key) => $"google:{typeof(T).Name}:{key}";

    public Task StoreAsync<T>(string key, T value)
    {
        secrets.Set(Key<T>(key), Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)));
        return Task.CompletedTask;
    }

    public Task DeleteAsync<T>(string key)
    {
        secrets.Delete(Key<T>(key));
        return Task.CompletedTask;
    }

    public Task<T> GetAsync<T>(string key)
    {
        var bytes = secrets.Get(Key<T>(key));
        return Task.FromResult(bytes is null ? default! : JsonSerializer.Deserialize<T>(bytes)!);
    }

    public Task ClearAsync() => Task.CompletedTask;
}
