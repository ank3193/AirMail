namespace AirMail.Providers.Gmail;

/// <summary>The Google Cloud "Desktop app" OAuth client. Read from local settings, never committed.</summary>
public sealed record GmailOptions(string ClientId, string ClientSecret)
{
    /// <summary>gmail.modify covers read, label changes and send. It is a restricted scope (needs Google verification for public release).</summary>
    public static readonly string[] Scopes = [Google.Apis.Gmail.v1.GmailService.Scope.GmailModify];
}
