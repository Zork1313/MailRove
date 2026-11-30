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

/// <summary>Group of conditions on a text field (subject or body), combined with AND or OR.</summary>
public sealed class TextFilterGroup
{
    public LogicalOperator Operator { get; set; } = LogicalOperator.And;
    public List<TextCondition> Conditions { get; set; } = new();
}

/// <summary>
/// Sender filter. <see cref="Include"/> and <see cref="Exclude"/> accept domains (e.g. "example.com")
/// or full addresses (e.g. "mario@example.com"). Included entries are combined with OR.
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

/// <summary>Complete search configuration. The sender, subject, body and date groups are combined with AND.</summary>
public sealed class SearchCriteria
{
    public SenderFilter Sender { get; set; } = new();
    public TextFilterGroup Subject { get; set; } = new();
    public TextFilterGroup Body { get; set; } = new();
    public DateFilter Date { get; set; } = new();
    public FolderSelection Folders { get; set; } = new();

    /// <summary>Discards copies of the same message (same Internet Message-ID) found in several folders.</summary>
    public bool DeduplicateByMessageId { get; set; } = true;
}
