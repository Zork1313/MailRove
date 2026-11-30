using MailRove.Models;

namespace MailRove.Services;

/// <summary>Metadati grezzi di un messaggio, letti senza aprire l'elemento (es. tramite Outlook Table).</summary>
public sealed class RawMailRow
{
    public required string EntryId { get; init; }
    public required string StoreId { get; init; }
    public DateTime ReceivedTime { get; init; }
    public string? Subject { get; init; }
    public string? SenderName { get; init; }
    public string? SenderEmailAddress { get; init; }
    public string? SenderAddressType { get; init; }
    public string? SenderSmtpAddress { get; init; }
    public string? SentRepresentingSmtpAddress { get; init; }
    public string? MessageClass { get; init; }
    public string? InternetMessageId { get; init; }
    /// <summary>Prime righe del corpo, se disponibili senza aprire l'elemento.</summary>
    public string? BodyPreview { get; init; }
    public string FolderPath { get; init; } = string.Empty;
}

/// <summary>
/// Sorgente dei messaggi. L'implementazione Outlook viene invocata esclusivamente sul thread STA proprietario.
/// </summary>
public interface IMailStoreReader
{
    /// <summary>
    /// Enumera i messaggi della cartella. L'intervallo è un suggerimento per il prefiltraggio
    /// (il filtro esatto viene sempre riapplicato). Gli errori sui singoli elementi vanno segnalati
    /// tramite <paramref name="onRowError"/> senza interrompere l'enumerazione.
    /// </summary>
    IEnumerable<RawMailRow> ReadRows(FolderScanTarget folder, DateTime? start, DateTime? endExclusive,
        Action<Exception> onRowError, CancellationToken cancellationToken);

    /// <summary>Legge il corpo in testo semplice.</summary>
    string? ReadBody(RawMailRow row);

    /// <summary>Risolve l'indirizzo SMTP del mittente quando non presente nei metadati (es. mittenti Exchange interni).</summary>
    string? ResolveSenderSmtp(RawMailRow row);
}
