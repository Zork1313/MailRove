using MailRove.Models;

namespace MailRove.Filtering;

public enum TextMatchMode
{
    Contains,
    NotContains,
    Equals,
    StartsWith,
    EndsWith,
    Regex
}

public enum LogicalOperator
{
    And,
    Or
}

public enum DateRangeKind
{
    All,
    Last7Days,
    Last30Days,
    Last90Days,
    Last365Days,
    CurrentYear,
    Custom
}

public sealed class TextCondition
{
    public TextMatchMode Mode { get; set; } = TextMatchMode.Contains;
    public string Value { get; set; } = string.Empty;

    public TextCondition() { }

    public TextCondition(TextMatchMode mode, string value)
    {
        Mode = mode;
        Value = value;
    }
}

/// <summary>Gruppo di condizioni su un campo testuale (oggetto o corpo), combinate in AND oppure OR.</summary>
public sealed class TextFilterGroup
{
    public LogicalOperator Operator { get; set; } = LogicalOperator.And;
    public List<TextCondition> Conditions { get; set; } = new();
}

/// <summary>
/// Filtro mittente. <see cref="Include"/> e <see cref="Exclude"/> accettano domini (es. "example.com")
/// oppure indirizzi completi (es. "mario@example.com"). Le voci incluse sono combinate in OR.
/// </summary>
public sealed class SenderFilter
{
    public List<string> Include { get; set; } = new();
    public List<string> Exclude { get; set; } = new();
    public bool IncludeSubdomains { get; set; }
}

public sealed class DateFilter
{
    public DateRangeKind Kind { get; set; } = DateRangeKind.All;
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
}

public sealed class FolderRef
{
    public string EntryId { get; set; } = string.Empty;
    public string StoreId { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
}

public sealed class FolderSelection
{
    public string? MailboxId { get; set; }
    public bool AllFolders { get; set; } = true;
    public bool IncludeSubfolders { get; set; } = true;
    public List<FolderRef> SelectedFolders { get; set; } = new();
    public List<SpecialFolderKind> ExcludedSpecialFolders { get; set; } = DefaultExclusions.ToList();

    public static IReadOnlyList<SpecialFolderKind> DefaultExclusions { get; } = new[]
    {
        SpecialFolderKind.SentMail,
        SpecialFolderKind.Drafts,
        SpecialFolderKind.DeletedItems,
        SpecialFolderKind.Junk,
        SpecialFolderKind.Outbox,
        SpecialFolderKind.SyncIssues,
        SpecialFolderKind.Conflicts,
        SpecialFolderKind.LocalFailures,
        SpecialFolderKind.ServerFailures
    };
}

/// <summary>Configurazione completa di una ricerca. I gruppi mittente, oggetto, corpo e data sono combinati in AND.</summary>
public sealed class SearchCriteria
{
    public SenderFilter Sender { get; set; } = new();
    public TextFilterGroup Subject { get; set; } = new();
    public TextFilterGroup Body { get; set; } = new();
    public DateFilter Date { get; set; } = new();
    public FolderSelection Folders { get; set; } = new();

    /// <summary>Scarta le copie dello stesso messaggio (stesso Internet Message-ID) presenti in più cartelle.</summary>
    public bool DeduplicateByMessageId { get; set; } = true;
}
