using System.Text.Json;
using System.Text.Json.Serialization;

namespace AirMail.App.Services;

/// <summary>
/// OAuth client ids for the Microsoft and Google app registrations. Read from oauth-clients.json
/// next to the app or in %LOCALAPPDATA%\AirMail. The file is git-ignored; see oauth-clients.example.json.
/// </summary>
public sealed class OAuthClients
{
    [JsonPropertyName("microsoft")] public MicrosoftClient? Microsoft { get; set; }

    [JsonPropertyName("google")] public GoogleClient? Google { get; set; }

    public sealed class MicrosoftClient
    {
        [JsonPropertyName("clientId")] public string ClientId { get; set; } = "";
    }

    public sealed class GoogleClient
    {
        [JsonPropertyName("clientId")] public string ClientId { get; set; } = "";

        [JsonPropertyName("clientSecret")] public string ClientSecret { get; set; } = "";
    }

    public static OAuthClients Load(string dataFolder)
    {
        foreach (var path in new[] { Path.Combine(AppContext.BaseDirectory, "oauth-clients.json"), Path.Combine(dataFolder, "oauth-clients.json") })
        {
            if (File.Exists(path))
            {
                return JsonSerializer.Deserialize<OAuthClients>(File.ReadAllText(path)) ?? new OAuthClients();
            }
        }

        return new OAuthClients();
    }
}
