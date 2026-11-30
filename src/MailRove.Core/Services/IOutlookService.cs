using MailRove.Filtering;
using MailRove.Models;

namespace MailRove.Services;

/// <summary>User-friendly error about Outlook availability.</summary>
public sealed class OutlookUnavailableException : Exception
{
    public OutlookUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Read-only access to classic Outlook. All COM calls run on a dedicated STA thread.</summary>
public interface IOutlookService : IDisposable
{
    bool IsConnected { get; }

    Task<OutlookConnectionInfo> ConnectAsync(CancellationToken cancellationToken = default);

    /// <summary>Mailboxes (stores) in the Outlook profile, including shared mailboxes added to the profile.</summary>
    Task<IReadOnlyList<MailboxInfo>> GetMailboxesAsync(CancellationToken cancellationToken = default);

    /// <summary>Opens the Inbox of a shared mailbox by address (requires read permission).</summary>
    Task<MailboxInfo> OpenSharedMailboxAsync(string smtpAddress, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FolderNode>> GetFolderTreeAsync(MailboxInfo mailbox, CancellationToken cancellationToken = default);

    Task<SearchSummary> SearchAsync(IReadOnlyList<FolderScanTarget> targets, MailFilter filter, bool deduplicateByMessageId,
        SearchProgress progress, CancellationToken cancellationToken);

    Task<string> GetBodyAsync(MailRecord record, CancellationToken cancellationToken = default);

    Task OpenInOutlookAsync(MailRecord record);
}
