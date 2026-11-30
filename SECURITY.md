# Security policy

## Supported versions

Security fixes are released for the latest published version of MailRove.

| Version | Supported |
|---|---|
| 0.3.x | ✅ |
| < 0.3 | ❌ |

## Reporting a vulnerability

Please **do not open a public issue** for security problems.

Report vulnerabilities privately through GitHub: open the repository's **Security** tab and choose **Report a vulnerability** (GitHub private vulnerability reporting). Include:

- a description of the issue and its impact;
- the steps to reproduce it, using synthetic data only;
- the MailRove version and Windows/Outlook versions.

Never attach real emails, mailbox exports, logs containing personal data, credentials or tokens.

You should receive an acknowledgement within a few days. Once a fix is available it will be released and credited in the changelog, unless you prefer to stay anonymous.

## Scope

Relevant reports include, for example:

- content from an email being executed, rendered as active content or injected into exported files;
- email content being written to disk or logs without an explicit export;
- MailRove modifying, moving or deleting mailbox data;
- vulnerabilities in the build or release pipeline.

MailRove relies on Outlook's own security model: issues in Outlook, Exchange or Windows themselves should be reported to Microsoft.
