<p align="center">
  <img src="docs/images/logo.png" alt="MailRove logo" width="112" />
</p>

<h1 align="center">MailRove</h1>

<p align="center"><strong>Search. Discover. Extract.</strong></p>

<p align="center">
  <a href="../../actions/workflows/ci.yml"><img src="../../actions/workflows/ci.yml/badge.svg" alt="CI" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue.svg" alt="MIT License" /></a>
  <img src="https://img.shields.io/badge/platform-Windows%20x64-0F6CBD.svg" alt="Windows x64" />
  <img src="https://img.shields.io/badge/.NET-10-512BD4.svg" alt=".NET 10" />
</p>

MailRove is a Windows desktop app that **searches, reviews and exports** the emails you received from specific domains, using the **classic Outlook** profile that is already configured on your PC. It works read-only and entirely on your machine: no passwords, no cloud services, no app registration.

![MailRove showing synthetic demo results](docs/images/screenshot-search.png)

<sub>The screenshot uses MailRove's built-in synthetic demo data (`--demo`); it does not show any real mailbox.</sub>

---

## Features

- **Uses your existing Outlook profile** through MAPI/COM: shared and delegated mailboxes in the profile, online archives, PST files, and shared mailboxes opened by address. Internal Exchange addresses and distribution lists are resolved to SMTP addresses.
- **Sender filters**: one or more domains or full addresses (combined with OR), exact or subdomain matching, exclusions, case-insensitive.
- **Subject and body filters**: contains, does not contain, matches exactly, starts with, ends with, regular expression, combined with AND or OR.
- **Date filters**: last 7/30/90/365 days, current year or a custom range.
- **Folder selection**: Inbox, Archive, any custom folders, recursive subfolders, with Sent Items, Drafts, Deleted Items and Junk Email excluded by default.
- **Fast on large mailboxes**: reads only the needed columns through `Folder.GetTable`, pre-filters by date, opens a message only when its body is needed, streams results to the UI and can be cancelled at any time.
- **Results grid**: virtualized, sortable, resizable columns, quick filter, multi-selection, per-domain counts, copy to clipboard, open the original message in Outlook, plain-text preview pane.
- **Export** to Excel (XLSX), CSV (UTF-8, configurable separator and BOM), JSON and TXT. Excel exports have formatted headers, auto filters, a frozen header row, a per-domain summary sheet and **no silent data loss** above Excel's 32,767-character cell limit. Excel and CSV exports are protected against **formula injection**.
- **Saved filters**: save, edit, duplicate, delete, import and export presets as JSON.
- **Fluent UI**: dark (default), light or system theme, five languages: **English, Italiano, Français, Deutsch, Español**.

## Requirements

| | |
|---|---|
| OS | Windows 10 or 11, x64 |
| Mail client | **Classic** Outlook for Windows (Microsoft 365 / Outlook 2016 or later) with a configured profile. The new Outlook for Windows has no COM interface and is not supported. |
| Runtime | None for the portable build (self-contained). |

MailRove does not need administrator rights. Run it with the **same privilege level as Outlook** (neither elevated), otherwise Windows blocks the COM connection.

## Getting started

1. Download `MailRove-<version>-win-x64-portable.zip` from the [Releases](../../releases) page and extract it anywhere.
2. Start `MailRove.exe` and click **Connect**. No mailbox is accessed before you do.
3. Choose the mailbox and folders, enter sender domains or addresses, optional subject/body conditions and a period.
4. Click **Search emails**. Results appear while the search runs; **Cancel** stops it at any time.
5. Click **Export** to save the displayed or selected results.

To try MailRove without Outlook, start it with `MailRove.exe --demo`: it uses fully synthetic data and separate settings.

## Privacy

MailRove runs locally and never sends email content anywhere. It does not modify, move or delete messages, does not change their read status, never opens attachments and never renders HTML or remote images. Message content is written to disk only when you explicitly export it. Diagnostic logs contain no message bodies, subjects or addresses.

MailRove does **not** use Microsoft Graph, EWS or IMAP and needs no Azure app registration or API permissions. See [docs/PRIVACY.md](docs/PRIVACY.md) for details.

Local files (settings, saved filters and logs only) are stored in `%LOCALAPPDATA%\MailRove`.

## Known limitations

- **Exchange cached mode**: only messages synchronized to the local OST file are searched (MailRove shows a notice when this applies).
- **Online archives** need a connection to the server and are slower.
- **Shared mailboxes opened by address** expose only the Inbox and its subfolders. Add the mailbox to the Outlook profile to search every folder.
- Some organizations' policies may show Outlook's *programmatic access* security prompt.
- Opening a message in Outlook (double-click) may mark it as read, depending on your Outlook settings. Searching and previewing never do.
- Very large XLSX exports with full bodies are built in memory; prefer CSV or JSON, which are streamed to disk.

## Building from source

Prerequisites: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows. Visual Studio 2022 (17.14+) or 2026 is optional.

```powershell
.\scripts\build.ps1            # restore, build (Release) and run the tests
.\scripts\publish.ps1 -Zip     # portable self-contained single-file build in .\publish
.\scripts\check-licenses.ps1   # verify the licenses of all shipped dependencies
```

Project layout:

```
src/MailRove.Core      Models, filtering, search engine, export, configuration, localization (no Outlook/WPF dependency)
src/MailRove.Outlook   Outlook COM integration on a dedicated STA thread (late binding, no PIA)
src/MailRove           WPF app (MVVM with CommunityToolkit.Mvvm, WPF UI)
tests/MailRove.Tests   xUnit tests, synthetic data only
```

## Versioning and releases

MailRove follows [Semantic Versioning](https://semver.org/). The version lives in `Directory.Build.props`; pushing a tag such as `v0.3.0` runs the release workflow, which builds, tests and publishes a portable Windows x64 package to GitHub Releases. Changes are listed in [CHANGELOG.md](CHANGELOG.md).

## Contributing

Contributions are welcome. Please read [CONTRIBUTING.md](CONTRIBUTING.md), and report security issues as described in [SECURITY.md](SECURITY.md).

## License

MailRove is released under the [MIT License](LICENSE). Third-party components and their licenses are listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

MailRove is an independent project and is not affiliated with or endorsed by Microsoft. Outlook and Exchange are trademarks of the Microsoft group of companies.
