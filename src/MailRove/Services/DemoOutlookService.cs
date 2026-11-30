using MailRove.Export;
using MailRove.Filtering;
using MailRove.Localization;
using MailRove.Models;
using MailRove.Services;

namespace MailRove.App.Services;

/// <summary>
/// Sorgente con dati interamente sintetici (avvio con --demo). Serve a verificare interfaccia, filtri ed esportazioni
/// senza Outlook e senza accedere a posta reale. Usa lo stesso <see cref="SearchEngine"/> della modalità normale.
/// </summary>
public sealed class DemoOutlookService : IOutlookService, IBodyProvider, IMailStoreReader
{
    private const string StoreId = "DEMO-STORE";
    private readonly List<RawMailRow> _rows;
    private readonly Dictionary<string, string> _bodies = new();
    private readonly FolderNode _root;

    public DemoOutlookService()
    {
        _root = new FolderNode { EntryId = "root", StoreId = StoreId, Name = "Demo mailbox", Path = @"\\Demo mailbox", Kind = SpecialFolderKind.Root };
        var inbox = Node("inbox", "Inbox", SpecialFolderKind.Inbox);
        var archive = Node("archive", "Archive", SpecialFolderKind.Archive);
        var suppliers = Node("suppliers", "Suppliers", SpecialFolderKind.None, inbox.Path);
        inbox.Children.Add(suppliers);
        _root.Children.Add(inbox);
        _root.Children.Add(archive);
        _root.Children.Add(Node("sent", "Sent Items", SpecialFolderKind.SentMail));
        _root.Children.Add(Node("deleted", "Deleted Items", SpecialFolderKind.DeletedItems));

        var domains = new[] { "example.com", "mail.example.com", "alpha.example", "beta.test", "gamma.test" };
        var subjects = new[] { "Remote access request", "Permission review", "Production incident", "Ticket update", "=SUM(A1:A2) test", "Weekly report" };
        var folders = new[] { inbox, suppliers, archive };
        var rnd = new Random(42);
        _rows = new List<RawMailRow>();
        for (int i = 0; i < 2500; i++)
        {
            var domain = domains[rnd.Next(domains.Length)];
            var folder = folders[rnd.Next(folders.Length)];
            var id = "demo-" + i;
            var body = $"Hello,\r\nthis is synthetic message number {i}, generated to try out the user interface.\r\nIt contains no real data.\r\n\r\nKind regards";
            _bodies[id] = body;
            _rows.Add(new RawMailRow
            {
                EntryId = id,
                StoreId = StoreId,
                ReceivedTime = DateTime.Now.AddMinutes(-rnd.Next(0, 60 * 24 * 500)),
                Subject = subjects[rnd.Next(subjects.Length)] + $" #{i}",
                SenderName = $"Demo User {i % 40}",
                SenderEmailAddress = $"user{i % 40}@{domain}",
                SenderAddressType = "SMTP",
                MessageClass = "IPM.Note",
                InternetMessageId = $"<{id}@{domain}>",
                BodyPreview = body,
                FolderPath = folder.Path
            });
        }
    }

    private FolderNode Node(string id, string name, SpecialFolderKind kind, string? parent = null) =>
        new() { EntryId = id, StoreId = StoreId, Name = name, Path = (parent ?? _root.Path) + "\\" + name, Kind = kind };

    public bool IsConnected { get; private set; }

    public Task<OutlookConnectionInfo> ConnectAsync(CancellationToken cancellationToken = default)
    {
        IsConnected = true;
        return Task.FromResult(new OutlookConnectionInfo { IsConnected = true, OutlookVersion = "demo", ProfileName = "Demo", ExchangeConnectionMode = 700 });
    }

    public Task<IReadOnlyList<MailboxInfo>> GetMailboxesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MailboxInfo>>(new[] { new MailboxInfo { Id = StoreId, DisplayName = Localizer.T("Demo.MailboxName"), Kind = MailboxKind.Primary, IsCachedExchange = true } });

    public Task<MailboxInfo> OpenSharedMailboxAsync(string smtpAddress, CancellationToken cancellationToken = default) =>
        Task.FromException<MailboxInfo>(new OutlookUnavailableException(Localizer.T("Demo.SharedUnavailable")));

    public Task<IReadOnlyList<FolderNode>> GetFolderTreeAsync(MailboxInfo mailbox, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<FolderNode>>(new[] { _root });

    public Task<SearchSummary> SearchAsync(IReadOnlyList<FolderScanTarget> targets, MailFilter filter, bool deduplicateByMessageId,
        SearchProgress progress, CancellationToken cancellationToken) =>
        Task.Run(() => new SearchEngine().Run(this, targets, filter, deduplicateByMessageId, progress, null, cancellationToken), cancellationToken);

    public Task<string> GetBodyAsync(MailRecord record, CancellationToken cancellationToken = default) =>
        Task.FromResult(_bodies.TryGetValue(record.EntryId, out var b) ? b : string.Empty);

    public Task OpenInOutlookAsync(MailRecord record) =>
        Task.FromException(new OutlookUnavailableException(Localizer.T("Demo.OpenUnavailable")));

    public IEnumerable<RawMailRow> ReadRows(FolderScanTarget folder, DateTime? start, DateTime? endExclusive, Action<Exception> onRowError, CancellationToken cancellationToken)
    {
        foreach (var r in _rows.Where(r => r.FolderPath == folder.Path))
        {
            Thread.SpinWait(2000); // simula la latenza di lettura
            yield return r;
        }
    }

    public string? ReadBody(RawMailRow row) => _bodies[row.EntryId];
    public string? ResolveSenderSmtp(RawMailRow row) => row.SenderEmailAddress;

    public void Dispose() { }
}
