using MailRove.Localization;

namespace MailRove.Models;

public enum MailboxKind
{
    Primary,
    Delegate,
    SharedByAddress,
    OnlineArchive,
    PublicFolders,
    DataFile,
    Other
}

/// <summary>Casella di posta (store) disponibile nel profilo Outlook.</summary>
public sealed class MailboxInfo
{
    public required string Id { get; init; }
    public required string DisplayName { get; init; }
    public MailboxKind Kind { get; init; }
    public bool IsCachedExchange { get; init; }
    public string? SharedAddress { get; init; }

    public string KindLabel => Localizer.T("Mailbox.Kind." + Kind);

    public override string ToString() => DisplayName;
}

public enum SpecialFolderKind
{
    None,
    Root,
    Inbox,
    SentMail,
    Drafts,
    DeletedItems,
    Junk,
    Outbox,
    SyncIssues,
    Conflicts,
    LocalFailures,
    ServerFailures,
    Archive
}

/// <summary>Cartella di posta nel albero di una casella.</summary>
public sealed class FolderNode
{
    public required string EntryId { get; init; }
    public required string StoreId { get; init; }
    public required string Name { get; init; }
    public required string Path { get; init; }
    public SpecialFolderKind Kind { get; init; }
    public List<FolderNode> Children { get; } = new();

    public string Key => StoreId + "|" + EntryId;
}

/// <summary>Cartella effettivamente analizzata durante una ricerca.</summary>
public sealed record FolderScanTarget(string EntryId, string StoreId, string Path)
{
    public string Key => StoreId + "|" + EntryId;
}

public sealed class OutlookConnectionInfo
{
    public bool IsConnected { get; init; }
    public string? OutlookVersion { get; init; }
    public string? ProfileName { get; init; }
    public int ExchangeConnectionMode { get; init; }
    public bool StartedByApplication { get; init; }

    public string ConnectionModeLabel => ExchangeConnectionMode is 0 or 100 or 200 or 300 or 400 or 500 or 600 or 700 or 800
        ? Localizer.T("Connection.Mode." + ExchangeConnectionMode)
        : Localizer.T("Connection.Mode.Unknown");

    public bool IsOfflineMode => ExchangeConnectionMode is 100 or 200 or 300 or 400;
    public bool IsCachedMode => ExchangeConnectionMode is >= 200 and <= 700 and not 300;
}
