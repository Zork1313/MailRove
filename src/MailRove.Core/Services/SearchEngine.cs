using MailRove.Filtering;
using MailRove.Infrastructure;
using MailRove.Models;

namespace MailRove.Services;

public sealed class SearchSummary
{
    public long Scanned { get; init; }
    public long Matched { get; init; }
    public long Errors { get; init; }
    public long Duplicates { get; init; }
    public int FoldersScanned { get; init; }
    public int FoldersFailed { get; init; }
    public int RegexTimeouts { get; init; }
    public bool Cancelled { get; init; }
}

public sealed class SearchEngineOptions
{
    /// <summary>Invocato periodicamente durante la scansione (es. per eseguire richieste in coda sul thread COM).</summary>
    public Action? Heartbeat { get; init; }
    public int HeartbeatInterval { get; init; } = 50;
    public int PreviewLength { get; init; } = 200;
    public IAppLogger? Logger { get; init; }
}

/// <summary>
/// Motore di ricerca indipendente da Outlook: applica i filtri nell'ordine più economico
/// (data, oggetto, mittente, corpo), previene duplicati e isola gli errori sui singoli elementi.
/// Viene eseguito in modo sincrono sul thread chiamante (il thread STA nel caso di Outlook).
/// </summary>
public sealed class SearchEngine
{
    public SearchSummary Run(
        IMailStoreReader reader,
        IReadOnlyList<FolderScanTarget> targets,
        MailFilter filter,
        bool deduplicateByMessageId,
        SearchProgress progress,
        SearchEngineOptions? options,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(filter);
        ArgumentNullException.ThrowIfNull(progress);
        options ??= new SearchEngineOptions();

        var seenItems = new HashSet<string>(StringComparer.Ordinal);
        var seenMessageIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var folders = targets.Where(t => seenFolders.Add(t.Key)).ToList();

        progress.SetFolderCount(folders.Count);
        int foldersScanned = 0, foldersFailed = 0;
        long counter = 0;
        bool cancelled = false;

        for (int i = 0; i < folders.Count; i++)
        {
            if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
            var folder = folders[i];
            progress.StartFolder(i + 1, folder.Path);

            try
            {
                foreach (var row in reader.ReadRows(folder, filter.Range.Start, filter.Range.EndExclusive,
                             ex => { progress.AddError(); options.Logger?.Warn("Errore di lettura su un elemento", ex); },
                             cancellationToken))
                {
                    if (cancellationToken.IsCancellationRequested) { cancelled = true; break; }
                    progress.AddScanned();
                    if (++counter % options.HeartbeatInterval == 0) options.Heartbeat?.Invoke();

                    try
                    {
                        var record = Evaluate(reader, row, filter, folder, seenItems, seenMessageIds, deduplicateByMessageId, progress, options);
                        if (record is not null) progress.AddMatch(record);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        progress.AddError();
                        options.Logger?.Warn("Errore durante la valutazione di un elemento", ex);
                    }
                }
                if (cancelled) break;
                foldersScanned++;
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                break;
            }
            catch (Exception ex)
            {
                foldersFailed++;
                progress.AddError();
                progress.AddWarning(Localization.Localizer.T("Search.Warning.FolderFailed", folder.Path, ex.Message));
                options.Logger?.Error("Errore durante l'analisi di una cartella", ex);
            }
        }

        return new SearchSummary
        {
            Scanned = progress.Scanned,
            Matched = progress.Matched,
            Errors = progress.Errors,
            Duplicates = progress.Duplicates,
            FoldersScanned = foldersScanned,
            FoldersFailed = foldersFailed,
            RegexTimeouts = filter.RegexTimeouts,
            Cancelled = cancelled || cancellationToken.IsCancellationRequested
        };
    }

    private static MailRecord? Evaluate(
        IMailStoreReader reader, RawMailRow row, MailFilter filter, FolderScanTarget folder,
        HashSet<string> seenItems, HashSet<string> seenMessageIds, bool dedupeByMessageId,
        SearchProgress progress, SearchEngineOptions options)
    {
        if (string.IsNullOrEmpty(row.EntryId)) return null;

        // Solo messaggi di posta (IPM.Note e derivati: firmati, crittografati, ecc.).
        if (!string.IsNullOrEmpty(row.MessageClass) &&
            !row.MessageClass.StartsWith("IPM.Note", StringComparison.OrdinalIgnoreCase))
            return null;

        if (!filter.MatchesDate(row.ReceivedTime)) return null;

        var key = row.StoreId + "|" + row.EntryId;
        if (seenItems.Contains(key))
        {
            progress.AddDuplicate();
            return null;
        }

        if (!filter.MatchesSubject(row.Subject)) return null;

        // Risoluzione indirizzo SMTP: proprietà SMTP del mittente, indirizzo SMTP diretto,
        // quindi risoluzione tramite rubrica Exchange (con cache) e infine il mittente "per conto di".
        var address = SmtpAddress.SelectBest(row.SenderSmtpAddress,
            IsSmtpType(row.SenderAddressType) || !SmtpAddress.IsExchangeLegacyDn(row.SenderEmailAddress) ? row.SenderEmailAddress : null);
        if (address.Length == 0)
        {
            string? resolved = null;
            try
            {
                resolved = reader.ResolveSenderSmtp(row);
            }
            catch (Exception ex)
            {
                options.Logger?.Warn("Impossibile risolvere l'indirizzo SMTP del mittente", ex);
            }
            address = SmtpAddress.SelectBest(resolved, row.SentRepresentingSmtpAddress);
        }
        var domain = address.Length > 0 ? address[(address.LastIndexOf('@') + 1)..] : string.Empty;

        if (!filter.MatchesSender(address, domain)) return null;

        string? preview = row.BodyPreview;
        if (filter.RequiresBody)
        {
            string? body;
            try
            {
                body = reader.ReadBody(row);
            }
            catch (Exception ex)
            {
                // Il corpo non è leggibile: l'elemento non può essere verificato, viene escluso e conteggiato come errore.
                progress.AddError();
                options.Logger?.Warn("Impossibile leggere il corpo di un elemento", ex);
                return null;
            }
            if (!filter.MatchesBody(body)) return null;
            preview = body;
        }

        if (dedupeByMessageId && !string.IsNullOrWhiteSpace(row.InternetMessageId))
        {
            if (!seenMessageIds.Add(row.InternetMessageId.Trim()))
            {
                progress.AddDuplicate();
                return null;
            }
        }
        seenItems.Add(key);

        return new MailRecord
        {
            EntryId = row.EntryId,
            StoreId = row.StoreId,
            ReceivedTime = row.ReceivedTime,
            SenderName = row.SenderName?.Trim() ?? string.Empty,
            SenderAddress = address.Length > 0 ? address : (row.SenderEmailAddress ?? string.Empty),
            SenderDomain = domain,
            Subject = row.Subject ?? string.Empty,
            FolderPath = string.IsNullOrEmpty(row.FolderPath) ? folder.Path : row.FolderPath,
            InternetMessageId = row.InternetMessageId,
            BodyPreview = TextUtils.MakePreview(preview, options.PreviewLength)
        };
    }

    private static bool IsSmtpType(string? type) => string.Equals(type, "SMTP", StringComparison.OrdinalIgnoreCase);
}
