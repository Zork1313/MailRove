# Contributing to MailRove

Thanks for your interest in improving MailRove! This guide explains how to propose changes.

## Ground rules

- Be respectful and constructive in issues and pull requests.
- **Never include real email content, addresses, domains, organization names, credentials or tokens** in issues, pull requests, screenshots, tests or sample files. Use synthetic data and the reserved domains `example.com`, `example.org`, `*.example` and `*.test`. The `--demo` mode produces safe screenshots.
- Security vulnerabilities must not be reported in public issues: see [SECURITY.md](SECURITY.md).

## Development setup

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) on Windows.
2. Clone the repository and run:

   ```powershell
   .\scripts\build.ps1
   ```

3. Run the app with synthetic data (no Outlook needed):

   ```powershell
   dotnet run --project src\MailRove -- --demo
   ```

Automated tests must never access a real mailbox. Code that talks to Outlook lives in `src/MailRove.Outlook`; everything else is tested with in-memory fakes.

## Making changes

- Create a branch from `main` and keep pull requests focused on one topic.
- Follow the existing style (see `.editorconfig`): nullable reference types enabled, MVVM with CommunityToolkit.Mvvm, no blocking calls on the UI thread, COM objects only on the STA worker thread.
- Add or update tests for behavior changes. `.\scripts\build.ps1` must pass without warnings.
- User-visible text goes in `src/MailRove.Core/Localization/Strings/*.json`. Add every new key to **all** languages (`en`, `it`, `fr`, `de`, `es`); a test fails if a key or a `{0}` placeholder is missing. If you cannot translate a string, copy the English text and mention it in the pull request.
- New dependencies must use a permissive license (MIT, Apache-2.0, BSD). Run `.\scripts\check-licenses.ps1 -WriteNotices` and commit the updated `THIRD-PARTY-NOTICES.md`.
- Update `CHANGELOG.md` under **[Unreleased]**.

## Commit messages

Use short, imperative subjects (for example `Add Spanish translation for export dialog`). Reference issues with `#123` where relevant.

## Releases (maintainers)

1. Move the **[Unreleased]** entries in `CHANGELOG.md` to a new version section.
2. Update `<Version>` in `Directory.Build.props` (SemVer: `MAJOR.MINOR.PATCH`, optional `-prerelease`).
3. Commit, then tag and push: `git tag v0.3.0 && git push origin v0.3.0`.
4. The **Release** workflow builds, tests and publishes the portable package to GitHub Releases.

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
