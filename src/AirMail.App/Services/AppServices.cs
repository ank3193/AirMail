using AirMail.Core.Abstractions;
using AirMail.Core.Model;
using AirMail.Core.Services;
using AirMail.Providers.Gmail;
using AirMail.Providers.Microsoft;
using AirMail.Storage;
using Microsoft.Identity.Client;
using Microsoft.Identity.Client.Broker;

namespace AirMail.App.Services;

/// <summary>Composition root: builds the store, adapters and engine once at startup.</summary>
public sealed class AppServices : IDisposable
{
    private AppServices(SqliteMailStore store, SyncEngine engine, MailActions actions, IReadOnlyDictionary<ProviderKind, IAccountAuthenticator> authenticators, string? setupProblem)
    {
        Store = store;
        Engine = engine;
        Actions = actions;
        Authenticators = authenticators;
        SetupProblem = setupProblem;
    }

    public IMailStore Store { get; }

    public SyncEngine Engine { get; }

    public MailActions Actions { get; }

    public IReadOnlyDictionary<ProviderKind, IAccountAuthenticator> Authenticators { get; }

    /// <summary>Set when OAuth client ids are missing, so the UI can explain how to add them.</summary>
    public string? SetupProblem { get; }

    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AirMail");

    /// <param name="windowHandle">The main window, so the Windows sign-in dialog opens over it.</param>
    public static AppServices Create(Func<IntPtr> windowHandle)
    {
        Directory.CreateDirectory(DataFolder);
        var store = new SqliteMailStore(Path.Combine(DataFolder, "airmail.db"));
        var secrets = new DpapiSecretStore(Path.Combine(DataFolder, "secrets"));
        var clients = OAuthClients.Load(DataFolder);

        var providers = new List<IMailProvider>();
        var authenticators = new Dictionary<ProviderKind, IAccountAuthenticator>();
        var missing = new List<string>();

        if (clients.Microsoft is { ClientId.Length: > 0 } ms)
        {
            var auth = new MicrosoftAuth(
                new MicrosoftOptions(ms.ClientId, builder => builder
                    .WithRedirectUri($"ms-appx-web://microsoft.aad.brokerplugin/{ms.ClientId}")
                    .WithBroker(new BrokerOptions(BrokerOptions.OperatingSystems.Windows) { Title = "AirMail" })
                    .WithParentActivityOrWindow(windowHandle)),
                secrets);
            authenticators[ProviderKind.Microsoft] = auth;
            providers.Add(new GraphProvider(auth, new HttpClient()));
        }
        else
        {
            missing.Add("Microsoft");
        }

        if (clients.Google is { ClientId.Length: > 0 } g)
        {
            var factory = new GmailClientFactory(new GmailOptions(g.ClientId, g.ClientSecret), secrets);
            authenticators[ProviderKind.Gmail] = new GmailAuthenticator(factory);
            providers.Add(new GmailProvider(factory));
        }
        else
        {
            missing.Add("Google");
        }

        var problem = missing.Count == 0
            ? null
            : $"Add your {string.Join(" and ", missing)} OAuth client id to {Path.Combine(DataFolder, "oauth-clients.json")} to add those accounts. See the README.";

        return new AppServices(store, new SyncEngine(store, providers), new MailActions(store, providers), authenticators, problem);
    }

    public void Dispose() => (Store as IDisposable)?.Dispose();
}
