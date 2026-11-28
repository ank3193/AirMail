namespace AirMail.Core.Model;

/// <summary>Which code path talks to the account's mail server.</summary>
public enum ProviderKind
{
    /// <summary>Gmail and Google Workspace, through the Gmail API.</summary>
    Gmail = 0,

    /// <summary>Hotmail, Outlook.com and Microsoft 365, through Microsoft Graph.</summary>
    Microsoft = 1,

    /// <summary>Yahoo, Rediffmail and other IMAP/SMTP servers.</summary>
    Imap = 2,
}

/// <summary>One mailbox the user has added.</summary>
/// <param name="Id">Stable local id, prefixed by provider (for example "gmail:me@example.com").</param>
/// <param name="Provider">Which adapter serves this account.</param>
/// <param name="Email">The account's primary address.</param>
/// <param name="DisplayName">Name shown in the account list.</param>
/// <param name="Color">Account colour as #RRGGBB, used for the dot in the merged inbox.</param>
/// <param name="SortOrder">Position in the account list.</param>
public sealed record Account(
    string Id,
    ProviderKind Provider,
    string Email,
    string DisplayName,
    string Color,
    int SortOrder = 0);
