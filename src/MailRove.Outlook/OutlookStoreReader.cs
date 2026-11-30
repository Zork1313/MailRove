using System.Globalization;
using MailRove.Infrastructure;
using MailRove.Models;
using MailRove.Outlook.Infrastructure;
using MailRove.Services;
using static MailRove.Outlook.OutlookConstants;

namespace MailRove.Outlook;

/// <summary>
/// Lettura dei messaggi tramite Outlook. Usa <c>Folder.GetTable</c> (lettura delle sole colonne necessarie, senza
/// aprire gli elementi) con prefiltro sulla data; se non disponibile ricade su <c>Items.Restrict</c>.
/// Da usare esclusivamente sul thread STA proprietario della sessione.
/// </summary>
internal sealed class OutlookStoreReader : IMailStoreReader
{
    private readonly dynamic _ns;
    private readonly Dictionary<string, string> _senderCache;
    private readonly IAppLogger _logger;

    private enum Col { EntryId, Subject, Received, SenderName, SenderEmail, SenderType, SenderSmtp, RepresentingSmtp, MessageClass, MessageId, Body }

    private static readonly (Col Col, string Name, string? Fallback, bool FallbackIsUtc)[] ColumnSpecs =
    {
        (Col.EntryId, "EntryID", null, false),
        (Col.Subject, "Subject", null, false),
        (Col.Received, "ReceivedTime", PR_MESSAGE_DELIVERY_TIME, true),
        (Col.SenderName, PR_SENDER_NAME, "SenderName", false),
        (Col.SenderEmail, PR_SENDER_EMAIL_ADDRESS, "SenderEmailAddress", false),
        (Col.SenderType, PR_SENDER_ADDRTYPE, null, false),
        (Col.SenderSmtp, PR_SENDER_SMTP_ADDRESS, null, false),
        (Col.RepresentingSmtp, PR_SENT_REPRESENTING_SMTP_ADDRESS, null, false),
        (Col.MessageClass, "MessageClass", PR_MESSAGE_CLASS, false),
        (Col.MessageId, PR_INTERNET_MESSAGE_ID, null, false),
        // Nelle tabelle Outlook le stringhe lunghe sono troncate: si ottiene un'anteprima senza aprire il messaggio.
        (Col.Body, PR_BODY, null, false),
    };

    public OutlookStoreReader(object ns, Dictionary<string, string> senderCache, IAppLogger logger)
    {
        _ns = ns;
        _senderCache = senderCache;
        _logger = logger;
    }

    /// <summary>Filtro Jet sulla data di ricezione (ora locale, formato data/ora delle impostazioni internazionali come richiesto da Outlook).
    /// L'intervallo è allargato di un giorno per lato: il filtro esatto viene riapplicato dal motore.</summary>
    internal static string? BuildDateFilter(DateTime? start, DateTime? endExclusive, CultureInfo culture)
    {
        var parts = new List<string>();
        if (start is { } s && s > DateTime.MinValue.AddDays(2))
            parts.Add($"[ReceivedTime] >= '{s.AddDays(-1).ToString("g", culture)}'");
        if (endExclusive is { } e && e < DateTime.MaxValue.AddDays(-2))
            parts.Add($"[ReceivedTime] < '{e.AddDays(1).ToString("g", culture)}'");
        return parts.Count == 0 ? null : string.Join(" AND ", parts);
    }

    public IEnumerable<RawMailRow> ReadRows(FolderScanTarget folder, DateTime? start, DateTime? endExclusive,
        Action<Exception> onRowError, CancellationToken cancellationToken)
    {
        using var scope = new ComScope();
        dynamic f = scope.Track(_ns.GetFolderFromID(folder.EntryId, folder.StoreId));
        string? filter = BuildDateFilter(start, endExclusive, CultureInfo.CurrentCulture);

        dynamic? table = null;
        try
        {
            table = scope.Track(filter is null ? f.GetTable() : f.GetTable(filter, olUserItems));
        }
        catch (Exception ex) when (filter is not null)
        {
            _logger.Warn("GetTable con filtro data non riuscito, nuovo tentativo senza prefiltro", ex);
            try { table = scope.Track(f.GetTable()); }
            catch (Exception ex2) { _logger.Warn("GetTable non disponibile, uso di Items", ex2); table = null; }
        }
        catch (Exception ex)
        {
            _logger.Warn("GetTable non disponibile, uso di Items", ex);
            table = null;
        }

        IEnumerable<RawMailRow> rows = table is null
            ? ReadViaItems(f, filter, folder, onRowError, cancellationToken)
            : ReadViaTable(table, folder, onRowError, cancellationToken, scope);

        foreach (var row in rows)
            yield return row;
    }

    private IEnumerable<RawMailRow> ReadViaTable(dynamic table, FolderScanTarget folder, Action<Exception> onRowError,
        CancellationToken ct, ComScope scope)
    {
        dynamic columns = scope.Track(table.Columns);
        columns.RemoveAll();
        var index = new Dictionary<Col, int>();
        var utc = new HashSet<Col>();
        int next = 0;
        foreach (var spec in ColumnSpecs)
        {
            if (TryAddColumn(columns, spec.Name)) { index[spec.Col] = next++; continue; }
            if (spec.Fallback is not null && TryAddColumn(columns, spec.Fallback))
            {
                index[spec.Col] = next++;
                if (spec.FallbackIsUtc) utc.Add(spec.Col);
            }
        }
        if (!index.ContainsKey(Col.EntryId))
            throw new InvalidOperationException("La tabella di Outlook non espone EntryID.");

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            bool end;
            try { end = (bool)table.EndOfTable; }
            catch (Exception ex) { onRowError(ex); yield break; }
            if (end) yield break;

            RawMailRow? result = null;
            object? row = null;
            try
            {
                row = table.GetNextRow();
                if (row is null) yield break;
                object values = ((dynamic)row).GetValues();
                result = MapRow((Array)values, index, utc, folder);
            }
            catch (Exception ex)
            {
                onRowError(ex);
            }
            finally
            {
                ComScope.Release(row);
            }
            if (result is not null) yield return result;
        }
    }

    private static bool TryAddColumn(dynamic columns, string name)
    {
        try
        {
            object col = columns.Add(name);
            ComScope.Release(col);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static RawMailRow? MapRow(Array values, Dictionary<Col, int> index, HashSet<Col> utc, FolderScanTarget folder)
    {
        int lb = values.GetLowerBound(0);
        object? Get(Col c) => index.TryGetValue(c, out var i) && lb + i <= values.GetUpperBound(0) ? values.GetValue(lb + i) : null;
        string? Str(Col c) => Get(c) as string;

        var entryId = Str(Col.EntryId);
        if (string.IsNullOrEmpty(entryId)) return null;

        DateTime received = DateTime.MinValue;
        if (Get(Col.Received) is DateTime dt && dt.Year < 4000)
            received = utc.Contains(Col.Received) ? DateTime.SpecifyKind(dt, DateTimeKind.Utc).ToLocalTime() : dt;

        return new RawMailRow
        {
            EntryId = entryId,
            StoreId = folder.StoreId,
            ReceivedTime = received,
            Subject = Str(Col.Subject),
            SenderName = Str(Col.SenderName),
            SenderEmailAddress = Str(Col.SenderEmail),
            SenderAddressType = Str(Col.SenderType),
            SenderSmtpAddress = Str(Col.SenderSmtp),
            SentRepresentingSmtpAddress = Str(Col.RepresentingSmtp),
            MessageClass = Str(Col.MessageClass),
            InternetMessageId = Str(Col.MessageId),
            BodyPreview = Str(Col.Body),
            FolderPath = folder.Path
        };
    }

    /// <summary>Percorso alternativo: Items.Restrict + GetFirst/GetNext (più lento, apre ogni elemento).</summary>
    private IEnumerable<RawMailRow> ReadViaItems(dynamic folder, string? filter, FolderScanTarget target,
        Action<Exception> onRowError, CancellationToken ct)
    {
        using var scope = new ComScope();
        dynamic items = scope.Track(folder.Items);
        if (filter is not null)
        {
            try { items = scope.Track(items.Restrict(filter)); }
            catch (Exception ex) { _logger.Warn("Items.Restrict non riuscito, scansione completa", ex); }
        }

        object? current = null;
        try { current = items.GetFirst(); }
        catch (Exception ex) { onRowError(ex); yield break; }

        while (current is not null)
        {
            ct.ThrowIfCancellationRequested();
            RawMailRow? result = null;
            try
            {
                result = MapItem(current, target);
            }
            catch (Exception ex)
            {
                onRowError(ex);
            }
            finally
            {
                ComScope.Release(current);
                current = null;
            }
            if (result is not null) yield return result;

            try { current = items.GetNext(); }
            catch (Exception ex) { onRowError(ex); yield break; }
        }
    }

    private static RawMailRow? MapItem(object comItem, FolderScanTarget target)
    {
        dynamic item = comItem;
        if ((int)item.Class != olMail) return null;
        using var scope = new ComScope();
        string? smtp = null, representing = null, messageId = null;
        try
        {
            dynamic pa = scope.Track(item.PropertyAccessor);
            smtp = TryGetProperty(pa, PR_SENDER_SMTP_ADDRESS);
            representing = TryGetProperty(pa, PR_SENT_REPRESENTING_SMTP_ADDRESS);
            messageId = TryGetProperty(pa, PR_INTERNET_MESSAGE_ID);
        }
        catch
        {
            // proprietà facoltative
        }

        DateTime received = item.ReceivedTime is DateTime d && d.Year < 4000 ? d : DateTime.MinValue;
        return new RawMailRow
        {
            EntryId = (string)item.EntryID,
            StoreId = target.StoreId,
            ReceivedTime = received,
            Subject = item.Subject as string,
            SenderName = item.SenderName as string,
            SenderEmailAddress = item.SenderEmailAddress as string,
            SenderAddressType = item.SenderEmailType as string,
            SenderSmtpAddress = smtp,
            SentRepresentingSmtpAddress = representing,
            MessageClass = item.MessageClass as string,
            InternetMessageId = messageId,
            FolderPath = target.Path
        };
    }

    internal static string? TryGetProperty(dynamic propertyAccessor, string schemaName)
    {
        try { return propertyAccessor.GetProperty(schemaName) as string; }
        catch { return null; }
    }

    public string? ReadBody(RawMailRow row) => ReadBody(_ns, row.EntryId, row.StoreId);

    internal static string ReadBody(dynamic ns, string entryId, string storeId)
    {
        using var scope = new ComScope();
        dynamic item = scope.Track(ns.GetItemFromID(entryId, storeId));
        // Solo testo semplice: l'HTML non viene mai caricato né interpretato.
        return (item.Body as string) ?? string.Empty;
    }

    public string? ResolveSenderSmtp(RawMailRow row)
    {
        var cacheKey = !string.IsNullOrEmpty(row.SenderEmailAddress) ? "dn:" + row.SenderEmailAddress : "id:" + row.EntryId;
        if (_senderCache.TryGetValue(cacheKey, out var cached)) return cached;

        string? smtp = null;
        using (var scope = new ComScope())
        {
            dynamic item = scope.Track(_ns.GetItemFromID(row.EntryId, row.StoreId));
            try
            {
                object? sender = item.Sender;
                if (sender is not null)
                {
                    scope.Track(sender);
                    smtp = ResolveAddressEntry(sender, scope);
                }
            }
            catch (Exception ex)
            {
                _logger.Warn("Risoluzione AddressEntry del mittente non riuscita", ex);
            }

            if (string.IsNullOrEmpty(smtp))
            {
                try
                {
                    dynamic pa = scope.Track(item.PropertyAccessor);
                    smtp = TryGetProperty(pa, PR_SENDER_SMTP_ADDRESS) ?? TryGetProperty(pa, PR_SENT_REPRESENTING_SMTP_ADDRESS);
                }
                catch
                {
                    // ignorato
                }
            }
        }

        smtp ??= string.Empty;
        if (!cacheKey.StartsWith("id:", StringComparison.Ordinal)) _senderCache[cacheKey] = smtp;
        return smtp;
    }

    /// <summary>Risolve un AddressEntry (utente Exchange, lista di distribuzione, contatto, SMTP) nell'indirizzo SMTP primario.</summary>
    internal static string? ResolveAddressEntry(dynamic addressEntry, ComScope scope)
    {
        int type;
        try { type = (int)addressEntry.AddressEntryUserType; }
        catch { type = -1; }

        string? smtp = null;
        switch (type)
        {
            case olExchangeUserAddressEntry:
            case olExchangeRemoteUserAddressEntry:
                {
                    object? eu = addressEntry.GetExchangeUser();
                    if (eu is not null)
                    {
                        scope.Track(eu);
                        smtp = ((dynamic)eu).PrimarySmtpAddress as string;
                    }
                    break;
                }
            case olExchangeDistributionListAddressEntry:
                {
                    object? dl = addressEntry.GetExchangeDistributionList();
                    if (dl is not null)
                    {
                        scope.Track(dl);
                        smtp = ((dynamic)dl).PrimarySmtpAddress as string;
                    }
                    break;
                }
            case olSmtpAddressEntry:
            case olOutlookContactAddressEntry:
                smtp = addressEntry.Address as string;
                break;
        }

        if (string.IsNullOrEmpty(smtp))
        {
            try
            {
                dynamic pa = scope.Track(addressEntry.PropertyAccessor);
                smtp = TryGetProperty(pa, PR_SMTP_ADDRESS);
            }
            catch
            {
                // ignorato
            }
        }

        if (string.IsNullOrEmpty(smtp))
        {
            var address = addressEntry.Address as string;
            if (address is not null && address.Contains('@') && !address.StartsWith("/o=", StringComparison.OrdinalIgnoreCase))
                smtp = address;
        }
        return smtp;
    }
}
