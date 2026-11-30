using MailRove.Filtering;
using MailRove.Models;

namespace MailRove.Services;

/// <summary>Errore comprensibile all'utente relativo alla disponibilità di Outlook.</summary>
public sealed class OutlookUnavailableException : Exception
{
    public OutlookUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}

/// <summary>Accesso in sola lettura a Outlook classico. Tutte le chiamate COM avvengono su un thread STA dedicato.</summary>
public interface IOutlookService : IDisposable
{
    bool IsConnected { get; }

    Task<OutlookConnectionInfo> ConnectAsync(CancellationToken cancellationToken = default);

    /// <summary>Caselle (store) presenti nel profilo Outlook, incluse quelle condivise aggiunte al profilo.</summary>
    Task<IReadOnlyList<MailboxInfo>> GetMailboxesAsync(CancellationToken cancellationToken = default);

    /// <summary>Apre la Posta in arrivo di una casella condivisa tramite indirizzo (richiede permessi di lettura).</summary>
    Task<MailboxInfo> OpenSharedMailboxAsync(string smtpAddress, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FolderNode>> GetFolderTreeAsync(MailboxInfo mailbox, CancellationToken cancellationToken = default);

    Task<SearchSummary> SearchAsync(IReadOnlyList<FolderScanTarget> targets, MailFilter filter, bool deduplicateByMessageId,
        SearchProgress progress, CancellationToken cancellationToken);

    Task<string> GetBodyAsync(MailRecord record, CancellationToken cancellationToken = default);

    Task OpenInOutlookAsync(MailRecord record);
}
