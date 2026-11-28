# AirMail

A fast, minimal email client for Windows 11 with one merged inbox for all your accounts:
Outlook.com / Hotmail, Microsoft 365, Gmail, and (next) Yahoo and Rediffmail.

AirMail is local-first. Mail is synced into a SQLite database on your PC and the window always
draws from that database, so opening the app, switching accounts and searching never wait on
the network. There is no AirMail server: the app talks to each provider directly.

## Status

Early skeleton. Working today:

- Add Microsoft (Outlook.com, Hotmail, Microsoft 365) and Gmail accounts
- Sync the last 90 days of Inbox, Sent, Archive and Trash
- Merged inbox with a colour dot per account, plus a per-account view
- The same email delivered to two accounts shows once
- Conversations that cross accounts are grouped
- Archive, delete, flag, mark read/unread (synced back)
- Search across all accounts

Next: full message bodies (WebView2), compose and reply with a From picker, Yahoo and Rediffmail
over IMAP, an offline action queue, notifications, and MSIX packaging.

## Layout

| Project | What it does |
| --- | --- |
| `src/AirMail.Core` | Message model, dedupe and threading rules, sync engine, reply-account picker |
| `src/AirMail.Storage` | SQLite store with FTS5 search; the merged inbox is a query here |
| `src/AirMail.Providers.Gmail` | Gmail API adapter (history-based incremental sync) |
| `src/AirMail.Providers.Microsoft` | Microsoft Graph adapter (delta sync, immutable ids, MSAL) |
| `src/AirMail.App` | WinUI 3 app: three panes, linked inbox, Mica |
| `tests/*` | xUnit tests; these run on any OS |

## Building

Requirements: Windows 11, the .NET 10 SDK, and Visual Studio 2022 or later with the
"Windows application development" workload (or just the .NET SDK for command-line builds).

```powershell
dotnet test tests/AirMail.Core.Tests
dotnet test tests/AirMail.Storage.Tests
dotnet test tests/AirMail.Providers.Tests
dotnet build src/AirMail.App/AirMail.App.csproj -c Debug -p:Platform=x64
```

Run `src/AirMail.App/bin/x64/Debug/net10.0-windows10.0.22621.0/win-x64/AirMail.exe`,
or set AirMail.App as the startup project in Visual Studio.

## Setting up sign-in

AirMail needs its own OAuth app registrations. Copy `oauth-clients.example.json` to
`oauth-clients.json` in the repository root (it is git-ignored and copied next to the app on build),
or to `%LOCALAPPDATA%\AirMail\oauth-clients.json`, and fill in the ids below.

### Microsoft (Outlook.com, Hotmail, Microsoft 365)

1. In the [Microsoft Entra admin center](https://entra.microsoft.com), go to App registrations, New registration.
2. Supported account types: "Accounts in any organizational directory and personal Microsoft accounts".
3. Under Authentication, add the platform "Mobile and desktop applications" with these redirect URIs:
   - `ms-appx-web://microsoft.aad.brokerplugin/<your client id>` (Windows sign-in broker)
   - `http://localhost`
4. Under API permissions, add Microsoft Graph delegated permissions `Mail.ReadWrite`, `Mail.Send`, `User.Read`, `offline_access`.
5. Put the Application (client) id in `microsoft.clientId`.

Some work tenants block user consent; their admin has to approve AirMail once.

### Google (Gmail)

1. In the [Google Cloud console](https://console.cloud.google.com), create a project and enable the Gmail API.
2. Configure the OAuth consent screen (External, Testing) and add your Gmail address as a test user.
3. Create an OAuth client id of type "Desktop app".
4. Put the client id and secret in `google.clientId` and `google.clientSecret`.

The Gmail scope AirMail uses (`gmail.modify`) is restricted. In testing mode only listed test users can
sign in; a public release needs Google's verification and security assessment.

## Where data lives

- Mail database: `%LOCALAPPDATA%\AirMail\airmail.db`
- Tokens: `%LOCALAPPDATA%\AirMail\secrets`, encrypted with Windows DPAPI for the current user
