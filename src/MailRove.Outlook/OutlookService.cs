using System.Runtime.InteropServices;
using MailRove.Export;
using MailRove.Filtering;
using MailRove.Infrastructure;
using MailRove.Models;
using MailRove.Outlook.Infrastructure;
using MailRove.Services;
using static MailRove.Outlook.OutlookConstants;

namespace MailRove.Outlook;

/// <summary>
/// Accesso in sola lettura a Outlook classico tramite COM (late binding) e profilo MAPI già configurato.
/// Tutti gli oggetti COM sono creati, usati e rilasciati sul thread STA dedicato.
/// L'istanza di Outlook non viene mai chiusa: alla chiusura vengono solo rilasciati i riferimenti.
/// </summary>
public sealed class OutlookService : IOutlookService, IBodyProvider
{
    private readonly StaWorker _sta = new();
    private readonly IAppLogger _logger;
    private readonly BodyCache _bodyCache = new();
    private readonly Dictionary<string, string> _senderCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string EntryId, string StoreId)> _sharedRoots = new(StringComparer.OrdinalIgnoreCase);
    private object? _app;
    private object? _ns;
    private bool _startedByUs;

    public OutlookService(IAppLogger logger) => _logger = logger;

    public bool IsConnected => Volatile.Read(ref _ns) is not null;

    // ------------------------------------------------------------------ Connessione

    [DllImport("oleaut32.dll", PreserveSig = true)]
    private static extern int GetActiveObject(ref Guid rclsid, IntPtr pvReserved,
        [MarshalAs(UnmanagedType.IUnknown)] out object? ppunk);

    public Task<OutlookConnectionInfo> ConnectAsync(CancellationToken cancellationToken = default) =>
        _sta.InvokeAsync(() =>
        {
            if (_ns is not null)
            {
                try { return BuildInfo(); }
                catch (Exception ex) when (OutlookErrors.IsDisconnected(ex)) { ResetConnection(); }
            }

            var type = Type.GetTypeFromProgID("Outlook.Application", throwOnError: false)
                       ?? throw new OutlookUnavailableException(
                           Localization.Localizer.T("Outlook.Error.ClassicRequired"));
            try
            {
                var clsid = type.GUID;
                object? app = null;
                if (GetActiveObject(ref clsid, IntPtr.Zero, out var active) == 0) app = active;
                if (app is null)
                {
                    _logger.Info("Outlook non in esecuzione: avvio tramite COM");
                    app = Activator.CreateInstance(type);
                    _startedByUs = true;
                }
                _app = app ?? throw new OutlookUnavailableException(Localization.Localizer.T("Outlook.Error.NoInstance"));
                _ns = ((dynamic)_app).GetNamespace("MAPI");
                var info = BuildInfo();
                _logger.Info($"Connesso a Outlook {info.OutlookVersion}, modalità {info.ExchangeConnectionMode}");
                return info;
            }
            catch (OutlookUnavailableException)
            {
                ResetConnection();
                throw;
            }
            catch (Exception ex)
            {
                _logger.Error("Connessione a Outlook non riuscita", ex);
                ResetConnection();
                throw new OutlookUnavailableException(OutlookErrors.Describe(ex), ex);
            }
        }, cancellationToken);

    private OutlookConnectionInfo BuildInfo()
    {
        dynamic app = _app!;
        dynamic ns = _ns!;
        string? version = null, profile = null;
        int mode = 0;
        try { version = app.Version as string; } catch { /* facoltativo */ }
        try { profile = ns.CurrentProfileName as string; } catch { /* facoltativo */ }
        try { mode = (int)ns.ExchangeConnectionMode; } catch { /* facoltativo */ }
        // Verifica che la sessione MAPI sia utilizzabile (genera il logon implicito del profilo predefinito).
        dynamic stores = ns.Stores;
        try { _ = (int)stores.Count; } finally { ComScope.Release(stores); }
        return new OutlookConnectionInfo
        {
            IsConnected = true,
            OutlookVersion = version,
            ProfileName = profile,
            ExchangeConnectionMode = mode,
            StartedByApplication = _startedByUs
        };
    }

    private void ResetConnection()
    {
        ComScope.Release(_ns);
        ComScope.Release(_app);
        _ns = null;
        _app = null;
        _senderCache.Clear();
        _bodyCache.Clear();
    }

    private dynamic Ns => _ns ?? throw new OutlookUnavailableException(Localization.Localizer.T("Outlook.Error.NotConnected"));

    private Task<T> Invoke<T>(Func<T> func, CancellationToken ct = default) =>
        _sta.InvokeAsync(() =>
        {
            try
            {
                return func();
            }
            catch (Exception ex) when (OutlookErrors.IsDisconnected(ex))
            {
                _logger.Error("Connessione con Outlook interrotta", ex);
                ResetConnection();
                throw new OutlookUnavailableException(OutlookErrors.Describe(ex), ex);
            }
        }, ct);

    // ------------------------------------------------------------------ Caselle e cartelle

    public Task<IReadOnlyList<MailboxInfo>> GetMailboxesAsync(CancellationToken cancellationToken = default) =>
        Invoke<IReadOnlyList<MailboxInfo>>(() =>
        {
            var list = new List<MailboxInfo>();
            using var scope = new ComScope();
            dynamic stores = scope.Track(Ns.Stores);
            int count = (int)stores.Count;
            for (int i = 1; i <= count; i++)
            {
                using var itemScope = new ComScope();
                try
                {
                    dynamic store = itemScope.Track(stores.Item(i));
                    string name = (store.DisplayName as string) ?? Localization.Localizer.T("Common.Unnamed");
                    string storeId = (string)store.StoreID;
                    int storeType = olNotExchange;
                    bool cached = false;
                    try { storeType = (int)store.ExchangeStoreType; } catch { /* facoltativo */ }
                    try { cached = (bool)store.IsCachedExchange; } catch { /* facoltativo */ }
                    list.Add(new MailboxInfo
                    {
                        Id = storeId,
                        DisplayName = name,
                        Kind = ClassifyStore(storeType, name),
                        IsCachedExchange = cached
                    });
                }
                catch (Exception ex)
                {
                    _logger.Warn("Impossibile leggere una casella del profilo", ex);
                }
            }
            return list.OrderBy(m => m.Kind).ThenBy(m => m.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
        }, cancellationToken);

    internal static MailboxKind ClassifyStore(int exchangeStoreType, string displayName)
    {
        if (displayName.StartsWith("Archivio online", StringComparison.OrdinalIgnoreCase) ||
            displayName.StartsWith("Online Archive", StringComparison.OrdinalIgnoreCase) ||
            displayName.StartsWith("In-Place Archive", StringComparison.OrdinalIgnoreCase) ||
            displayName.StartsWith("Archivio sul posto", StringComparison.OrdinalIgnoreCase))
            return MailboxKind.OnlineArchive;

        return exchangeStoreType switch
        {
            olPrimaryExchangeMailbox => MailboxKind.Primary,
            olExchangeMailbox or olAdditionalExchangeMailbox => MailboxKind.Delegate,
            olExchangePublicFolder => MailboxKind.PublicFolders,
            olNotExchange => MailboxKind.DataFile,
            _ => MailboxKind.Other
        };
    }

    public Task<MailboxInfo> OpenSharedMailboxAsync(string smtpAddress, CancellationToken cancellationToken = default)
    {
        var address = SmtpAddress.Normalize(smtpAddress);
        if (address.Length == 0) throw new ArgumentException(Localization.Localizer.T("Shared.Error.InvalidAddress"), nameof(smtpAddress));

        return Invoke(() =>
        {
            using var scope = new ComScope();
            dynamic recipient = scope.Track(Ns.CreateRecipient(address));
            bool resolved;
            try { resolved = (bool)recipient.Resolve(); }
            catch (Exception ex) { throw new OutlookUnavailableException(Localization.Localizer.T("Shared.Error.ResolveFailed", address, OutlookErrors.Describe(ex)), ex); }
            if (!resolved) throw new OutlookUnavailableException(Localization.Localizer.T("Shared.Error.NotFound", address));

            dynamic inbox;
            try
            {
                inbox = scope.Track(Ns.GetSharedDefaultFolder(recipient, olFolderInbox));
            }
            catch (Exception ex)
            {
                throw new OutlookUnavailableException(
                    Localization.Localizer.T("Shared.Error.OpenFailed", address, OutlookErrors.Describe(ex)), ex);
            }

            var id = "shared:" + address;
            _sharedRoots[id] = ((string)inbox.EntryID, (string)inbox.StoreID);
            string name = (recipient.Name as string) ?? address;
            return new MailboxInfo
            {
                Id = id,
                DisplayName = Localization.Localizer.T("Shared.DisplayName", name),
                Kind = MailboxKind.SharedByAddress,
                SharedAddress = address
            };
        }, cancellationToken);
    }

    public Task<IReadOnlyList<FolderNode>> GetFolderTreeAsync(MailboxInfo mailbox, CancellationToken cancellationToken = default) =>
        Invoke<IReadOnlyList<FolderNode>>(() =>
        {
            using var scope = new ComScope();
            dynamic root;
            var specials = new Dictionary<string, SpecialFolderKind>(StringComparer.OrdinalIgnoreCase);

            if (mailbox.Kind == MailboxKind.SharedByAddress)
            {
                if (!_sharedRoots.TryGetValue(mailbox.Id, out var ids))
                    throw new OutlookUnavailableException(Localization.Localizer.T("Shared.Error.NotOpen"));
                root = scope.Track(Ns.GetFolderFromID(ids.EntryId, ids.StoreId));
                specials[(string)root.EntryID] = SpecialFolderKind.Inbox;
            }
            else
            {
                dynamic store = scope.Track(Ns.GetStoreFromID(mailbox.Id));
                root = scope.Track(store.GetRootFolder());
                foreach (var (olId, kind) in SpecialFolderMap)
                {
                    try
                    {
                        object f = store.GetDefaultFolder(olId);
                        try { specials[(string)((dynamic)f).EntryID] = kind; }
                        finally { ComScope.Release(f); }
                    }
                    catch
                    {
                        // cartella speciale non presente in questo archivio
                    }
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            FolderNode? node = BuildNode((object)root, specials, 0, mailbox.Kind != MailboxKind.SharedByAddress, cancellationToken);
            return node is null ? Array.Empty<FolderNode>() : new[] { node };
        }, cancellationToken);

    private static readonly (int OlId, SpecialFolderKind Kind)[] SpecialFolderMap =
    {
        (olFolderInbox, SpecialFolderKind.Inbox),
        (olFolderSentMail, SpecialFolderKind.SentMail),
        (olFolderDrafts, SpecialFolderKind.Drafts),
        (olFolderDeletedItems, SpecialFolderKind.DeletedItems),
        (olFolderJunk, SpecialFolderKind.Junk),
        (olFolderOutbox, SpecialFolderKind.Outbox),
        (olFolderSyncIssues, SpecialFolderKind.SyncIssues),
        (olFolderConflicts, SpecialFolderKind.Conflicts),
        (olFolderLocalFailures, SpecialFolderKind.LocalFailures),
        (olFolderServerFailures, SpecialFolderKind.ServerFailures),
    };

    private FolderNode? BuildNode(object folderObject, Dictionary<string, SpecialFolderKind> specials, int depth, bool isRoot, CancellationToken ct)
    {
        dynamic folder = folderObject;
        string entryId = (string)folder.EntryID;
        string storeId = (string)folder.StoreID;
        string name = (folder.Name as string) ?? Localization.Localizer.T("Common.Unnamed");
        string path;
        try { path = (folder.FolderPath as string) ?? name; } catch { path = name; }

        var kind = isRoot ? SpecialFolderKind.Root
            : specials.TryGetValue(entryId, out var k) ? k
            : depth == 1 && (name.Equals("Archivio", StringComparison.OrdinalIgnoreCase) || name.Equals("Archive", StringComparison.OrdinalIgnoreCase))
                ? SpecialFolderKind.Archive
                : SpecialFolderKind.None;

        var node = new FolderNode { EntryId = entryId, StoreId = storeId, Name = name, Path = path, Kind = kind };
        if (depth >= 48) return node;

        using var scope = new ComScope();
        dynamic children = scope.Track(folder.Folders);
        int count = (int)children.Count;
        for (int i = 1; i <= count; i++)
        {
            ct.ThrowIfCancellationRequested();
            object? child = null;
            try
            {
                child = children.Item(i);
                dynamic c = child!;
                int itemType = (int)c.DefaultItemType;
                if (itemType != olMailItem) continue; // calendario, contatti, attività...
                FolderNode? childNode = BuildNode(child!, specials, depth + 1, false, ct);
                if (childNode is not null) node.Children.Add(childNode);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.Warn("Impossibile leggere una sottocartella", ex);
            }
            finally
            {
                ComScope.Release(child);
            }
        }
        return node;
    }

    // ------------------------------------------------------------------ Ricerca

    public Task<SearchSummary> SearchAsync(IReadOnlyList<FolderScanTarget> targets, MailFilter filter, bool deduplicateByMessageId,
        SearchProgress progress, CancellationToken cancellationToken) =>
        Invoke(() =>
        {
            var reader = new OutlookStoreReader(Ns, _senderCache, _logger);
            var engine = new SearchEngine();
            _logger.Info($"Ricerca avviata su {targets.Count} cartelle");
            var summary = engine.Run(reader, targets, filter, deduplicateByMessageId, progress, new SearchEngineOptions
            {
                Logger = _logger,
                // Consente di servire le richieste di anteprima mentre la ricerca è in corso.
                Heartbeat = () => _sta.ProcessPending()
            }, cancellationToken);
            _logger.Info($"Ricerca terminata: analizzate={summary.Scanned} corrispondenti={summary.Matched} errori={summary.Errors} annullata={summary.Cancelled}");
            return summary;
        });

    // ------------------------------------------------------------------ Lettura corpo e apertura

    public Task<string> GetBodyAsync(MailRecord record, CancellationToken cancellationToken = default)
    {
        if (_bodyCache.TryGet(record.Key, out var cached)) return Task.FromResult(cached);
        return Invoke<string>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            string body = OutlookStoreReader.ReadBody(Ns, record.EntryId, record.StoreId);
            _bodyCache.Set(record.Key, body);
            return body;
        }, cancellationToken);
    }

    public Task OpenInOutlookAsync(MailRecord record) =>
        Invoke(() =>
        {
            using var scope = new ComScope();
            dynamic item = scope.Track(Ns.GetItemFromID(record.EntryId, record.StoreId));
            item.Display(false);
            return true;
        });

    public void Dispose()
    {
        try
        {
            // Rilascia i riferimenti COM sul thread proprietario. Outlook non viene chiuso.
            _sta.InvokeAsync(ResetConnection).Wait(TimeSpan.FromSeconds(5));
        }
        catch
        {
            // ignorato in chiusura
        }
        _sta.Dispose();
    }
}
