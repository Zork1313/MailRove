# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.3.2] - 2026-12-01

### Fixed
- The `.sha256` checksum file now uses an LF line ending, so `sha256sum -c` works on Linux and macOS.

### Removed
- Unused internal search warning code and its translation key.

## [0.3.1] - 2026-12-01

### Changed
- Code comments and diagnostic log messages are now in English.
- GitHub Actions updated to their Node 24 versions (checkout v7, setup-dotnet v6, upload-artifact v7).
- Test runner updated to xunit.runner.visualstudio 4.0.1. Dependabot no longer proposes major updates of Microsoft.Extensions.* while MailRove targets .NET 10.

### Fixed
- A folder that could not be read during a search no longer writes the folder name and the Outlook error text to the diagnostic log. Only the error type and code are logged.
- The release workflow now restores the whole solution before the dependency license check.

## [0.3.0] - 2026-11-30

### Added
- New name and identity: **MailRove** — *Search. Discover. Extract.* — with a new logo and application icon.
- User interface, messages and export headers translated into English, Italian, French, German and Spanish. The language follows Windows by default and can be changed live in Settings.
- Open-source project files: MIT license, contributing guide, security policy, privacy documentation, third-party notices and a license check script.
- GitHub Actions workflows for continuous integration (build and tests) and for publishing a portable Windows x64 release from a version tag.
- Tests that verify every language has the same keys and placeholders.

### Changed
- Data folder renamed to `%LOCALAPPDATA%\MailRove`.
- Example and demo data use only reserved domains (`example.com`, `.example`, `.test`).
- Dates in the results grid and preview follow the Windows regional format.

## [0.2.0] - 2026-11-30

### Added
- Redesigned Fluent interface: custom accent color, page headers, connection status pill, sectioned filter panel with a summary of active filters, empty states, sender avatar in the preview, status bar icons, Windows 11 style settings and a tile-based export dialog.
- The filter panel collapses automatically when a search starts.

### Fixed
- Corrupted accented characters in some Outlook error messages.
- Primary button color after switching theme at runtime.
- Numbers formatted with the regional settings.
- Demo mode no longer overwrites the real settings.

## [0.1.0] - 2026-11-30

### Added
- First version: read-only search of classic Outlook mailboxes through COM on a dedicated STA thread, sender/subject/body/date/folder filters, virtualized results grid with preview, export to XLSX, CSV, JSON and TXT, saved filters, dark/light/system theme.

[Unreleased]: ../../compare/v0.3.2...HEAD
[0.3.2]: ../../releases/tag/v0.3.2
[0.3.1]: ../../releases/tag/v0.3.1
[0.3.0]: ../../releases/tag/v0.3.0
[0.2.0]: ../../releases/tag/v0.2.0
[0.1.0]: ../../releases/tag/v0.1.0
