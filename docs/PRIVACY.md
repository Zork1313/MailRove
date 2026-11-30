# Privacy and permissions

This document explains what data MailRove accesses, what it stores, and which permissions it needs.

## How MailRove accesses email

MailRove talks to the **classic Outlook for Windows** that is installed and signed in on the same PC, through Outlook's local COM automation interface (MAPI). It uses the Outlook profile exactly as the user has configured it:

- It never asks for, reads or stores passwords, tokens or other credentials.
- It can only read the mailboxes and folders that the signed-in user can already open in Outlook. Existing Exchange permissions and organizational policies are respected.
- It does not change any Outlook setting.
- It does not contact any server itself. The only network traffic is the normal traffic between Outlook and its mail server, which Outlook performs on its own (for example when a folder is not cached locally).

MailRove connects to Outlook only after you click **Connect**.

## Microsoft Graph, EWS and IMAP

MailRove **does not use Microsoft Graph, Exchange Web Services (EWS) or IMAP**. Consequently:

- No Azure / Microsoft Entra app registration is required.
- No client ID, tenant ID, client secret, redirect URI or OAuth scope is configured, shipped or stored.
- No Graph API permission (such as `Mail.Read`) is requested.

If a future version adds an optional Microsoft Graph connector, it will be disabled by default, will require the user to supply their own app registration (client and tenant IDs) and will be documented here before release. No identifiers of real organizations will ever be included in the repository.

## What MailRove reads

| Data | When | Purpose |
|---|---|---|
| Mailbox and folder names | After **Connect** | Choosing where to search |
| Message metadata (date, sender, subject, Message-ID, first characters of the body) | During a search, for the selected folders | Applying the filters and showing results |
| Full plain-text body | Only when a body filter is set, when you select a message, or when you export the Body column | Body filters, preview, export |

MailRove never opens attachments, never renders HTML, never loads remote images and never executes anything contained in a message. Message content is treated as untrusted data (regular expressions have a timeout; exports are protected against formula injection).

## What MailRove writes

| Location | Content |
|---|---|
| `%LOCALAPPDATA%\MailRove\settings.json` | UI preferences, last search criteria (domains, conditions, folder paths), shared-mailbox addresses you added |
| `%LOCALAPPDATA%\MailRove\presets.json` | Saved filters |
| `%LOCALAPPDATA%\MailRove\logs\` | Technical diagnostic logs, kept for 14 days. They contain error types and codes only, never message bodies, subjects or addresses |
| `%LOCALAPPDATA%\MailRove\demo\` | Settings used by the synthetic demo mode |
| Files you choose | Exports (XLSX, CSV, JSON, TXT), written only when you explicitly export |

There is no persistent message cache: bodies read for the preview are kept in memory only, with a size limit, and are discarded when the app closes.

## What MailRove never does

- No telemetry, analytics, crash reporting or update checks.
- No modification, move or deletion of messages, and no change to their read/unread status. (Opening a message in Outlook with a double-click hands it to Outlook, which may mark it as read according to your Outlook settings.)
- No attempt to bypass Outlook's security prompts or organizational policies.

## Removing MailRove

Delete the folder where you extracted MailRove and the `%LOCALAPPDATA%\MailRove` folder. MailRove does not write to the registry and does not install anything.
