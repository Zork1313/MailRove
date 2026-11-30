using MailRove.Filtering;
using MailRove.Infrastructure;
using MailRove.Models;
using MailRove.Services;

namespace MailRove.Tests;

/// <summary>In-memory synthetic source that simulates Outlook (no access to real mail).</summary>
internal sealed class FakeReader : IMailStoreReader
{
    public Dictionary<string, List<object>> Folders { get; } = new(); // RawMailRow or Exception
    public Dictionary<string, string> Bodies { get; } = new();
    public HashSet<string> FailingFolders { get; } = new();
    public HashSet<string> FailingBodies { get; } = new();
    public Dictionary<string, string> ResolvedSenders { get; } = new();
    public int BodyReads { get; private set; }
    public int ResolveCalls { get; private set; }

    public IEnumerable<RawMailRow> ReadRows(FolderScanTarget folder, DateTime? start, DateTime? endExclusive, Action<Exception> onRowError, CancellationToken ct)
    {
        if (FailingFolders.Contains(folder.EntryId)) throw new InvalidOperationException("cartella non accessibile");
        foreach (var item in Folders.GetValueOrDefault(folder.EntryId) ?? new List<object>())
        {
            ct.ThrowIfCancellationRequested();
            if (item is Exception ex) { onRowError(ex); continue; }
            yield return (RawMailRow)item;
        }
    }

    public string? ReadBody(RawMailRow row)
    {
        BodyReads++;
        if (FailingBodies.Contains(row.EntryId)) throw new InvalidOperationException("corpo non leggibile");
        return Bodies.GetValueOrDefault(row.EntryId);
    }

    public string? ResolveSenderSmtp(RawMailRow row)
    {
        ResolveCalls++;
        return ResolvedSenders.GetValueOrDefault(row.EntryId);
    }

    public static RawMailRow Row(string id, string sender, string subject = "Oggetto", DateTime? received = null, string? messageId = null,
        string type = "SMTP", string? smtpProp = null, string messageClass = "IPM.Note", string store = "S") => new()
    {
        EntryId = id,
        StoreId = store,
        ReceivedTime = received ?? new DateTime(2026, 11, 1),
        Subject = subject,
        SenderName = "Mittente " + id,
        SenderEmailAddress = sender,
        SenderAddressType = type,
        SenderSmtpAddress = smtpProp,
        MessageClass = messageClass,
        InternetMessageId = messageId
    };
}

public class SearchEngineTests
{
    private static readonly DateTime Now = new(2026, 11, 30);
    private static readonly FolderScanTarget Inbox = new("inbox", "S", @"\\Box\Inbox");
    private static readonly FolderScanTarget Archive = new("archive", "S", @"\\Box\Archivio");

    private static (SearchSummary Summary, List<MailRecord> Results) Run(FakeReader reader, SearchCriteria criteria,
        IReadOnlyList<FolderScanTarget>? targets = null, CancellationToken ct = default)
    {
        var progress = new SearchProgress();
        var summary = new SearchEngine().Run(reader, targets ?? new[] { Inbox, Archive }, MailFilter.Compile(criteria, Now),
            criteria.DeduplicateByMessageId, progress, null, ct);
        return (summary, progress.DrainMatches());
    }

    [Fact]
    public void Filters_by_domain_and_normalizes_sender()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = new List<object>
        {
            FakeReader.Row("1", "Mario@EXAMPLE.com"),
            FakeReader.Row("2", "x@other.example"),
            FakeReader.Row("3", "y@mail.example.com"),
        };
        var (summary, results) = Run(reader, new SearchCriteria { Sender = { Include = { "example.com" } } });
        Assert.Equal(3, summary.Scanned);
        var r = Assert.Single(results);
        Assert.Equal("mario@example.com", r.SenderAddress);
        Assert.Equal("example.com", r.SenderDomain);
        Assert.Equal(@"\\Box\Inbox", r.FolderPath);
    }

    [Fact]
    public void Exchange_senders_are_resolved_to_smtp()
    {
        var reader = new FakeReader();
        const string dn = "/o=ExchangeLabs/ou=Exchange Administrative Group/cn=Recipients/cn=mario";
        reader.Folders["inbox"] = new List<object>
        {
            FakeReader.Row("1", dn, type: "EX", smtpProp: "Mario@Example.com"),  // SMTP property available
            FakeReader.Row("2", dn, type: "EX"),                                 // needs resolution
            FakeReader.Row("3", "/o=Org/cn=Recipients/cn=team", type: "EX"),     // distribution list
        };
        reader.ResolvedSenders["2"] = "mario@example.com";
        reader.ResolvedSenders["3"] = "Team@Example.com";
        var (_, results) = Run(reader, new SearchCriteria { Sender = { Include = { "example.com" } } });
        Assert.Equal(3, results.Count);
        Assert.All(results, r => Assert.Equal("example.com", r.SenderDomain));
        Assert.Equal(2, reader.ResolveCalls);
        Assert.Contains(results, r => r.SenderAddress == "team@example.com");
    }

    [Fact]
    public void Body_is_read_only_when_needed_and_after_cheaper_filters()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = new List<object>
        {
            FakeReader.Row("1", "a@example.com", "RAS 1"),
            FakeReader.Row("2", "a@example.com", "Altro"),
            FakeReader.Row("3", "a@other.example", "RAS 3"),
        };
        reader.Bodies["1"] = "Richiesta di verifica";

        Run(reader, new SearchCriteria { Sender = { Include = { "example.com" } } });
        Assert.Equal(0, reader.BodyReads);

        var criteria = new SearchCriteria
        {
            Sender = { Include = { "example.com" } },
            Subject = { Conditions = { new TextCondition(TextMatchMode.Contains, "RAS") } },
            Body = { Conditions = { new TextCondition(TextMatchMode.Contains, "verifica") } }
        };
        var (_, results) = Run(reader, criteria);
        Assert.Equal(1, reader.BodyReads); // only item 1 passes the subject and sender filters
        Assert.Equal("Richiesta di verifica", Assert.Single(results).BodyPreview);
    }

    [Fact]
    public void Duplicate_entries_and_folders_are_ignored()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = new List<object> { FakeReader.Row("1", "a@example.com"), FakeReader.Row("1", "a@example.com") };
        var (summary, results) = Run(reader, new SearchCriteria(), new[] { Inbox, Inbox });
        Assert.Single(results);
        Assert.Equal(1, summary.Duplicates);
        Assert.Equal(1, summary.FoldersScanned);
    }

    [Fact]
    public void Copies_with_same_message_id_are_deduplicated_when_enabled()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = new List<object> { FakeReader.Row("1", "a@example.com", messageId: "<abc@example.com>") };
        reader.Folders["archive"] = new List<object> { FakeReader.Row("2", "a@example.com", messageId: "<ABC@example.com>") };

        Assert.Single(Run(reader, new SearchCriteria { DeduplicateByMessageId = true }).Results);
        Assert.Equal(2, Run(reader, new SearchCriteria { DeduplicateByMessageId = false }).Results.Count);
    }

    [Fact]
    public void Same_entry_id_in_different_stores_is_not_a_duplicate()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = new List<object> { FakeReader.Row("1", "a@example.com", store: "S"), FakeReader.Row("1", "a@example.com", store: "T") };
        Assert.Equal(2, Run(reader, new SearchCriteria { DeduplicateByMessageId = false }).Results.Count);
    }

    [Fact]
    public void Errors_on_single_items_do_not_stop_the_search()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = new List<object>
        {
            FakeReader.Row("1", "a@example.com"),
            new InvalidOperationException("elemento danneggiato"),
            FakeReader.Row("2", "b@example.com"),
            FakeReader.Row("3", "c@example.com"),
        };
        reader.FailingBodies.Add("2");
        var criteria = new SearchCriteria { Body = { Conditions = { new TextCondition(TextMatchMode.NotContains, "zzz") } } };
        var (summary, results) = Run(reader, criteria);
        Assert.Equal(new[] { "1", "3" }, results.Select(r => r.EntryId));
        Assert.Equal(2, summary.Errors);
        Assert.False(summary.Cancelled);
    }

    [Fact]
    public void Inaccessible_folder_is_reported_and_search_continues()
    {
        var reader = new FakeReader();
        reader.FailingFolders.Add("inbox");
        reader.Folders["archive"] = new List<object> { FakeReader.Row("9", "a@example.com") };
        var (summary, results) = Run(reader, new SearchCriteria());
        Assert.Single(results);
        Assert.Equal(1, summary.FoldersFailed);
        Assert.Equal(1, summary.FoldersScanned);
    }

    [Fact]
    public void Folder_errors_never_write_folder_names_or_error_text_to_the_log()
    {
        var reader = new FakeReader();
        reader.FailingFolders.Add("inbox");
        var logger = new CapturingLogger();
        new SearchEngine().Run(reader, new[] { Inbox }, MailFilter.Compile(new SearchCriteria(), Now), false, new SearchProgress(),
            new SearchEngineOptions { Logger = logger }, CancellationToken.None);
        Assert.NotEmpty(logger.Messages);
        Assert.All(logger.Messages, m =>
        {
            Assert.DoesNotContain("Inbox", m);
            Assert.DoesNotContain("cartella non accessibile", m);
        });
    }

    private sealed class CapturingLogger : IAppLogger
    {
        public List<string> Messages { get; } = new();
        public void Info(string message) => Messages.Add(message);
        public void Warn(string message, Exception? exception = null) => Messages.Add(message);
        public void Error(string message, Exception? exception = null) => Messages.Add(message);
    }

    [Fact]
    public void Non_mail_items_are_skipped_but_signed_mail_is_kept()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = new List<object>
        {
            FakeReader.Row("1", "a@example.com", messageClass: "IPM.Schedule.Meeting.Request"),
            FakeReader.Row("2", "a@example.com", messageClass: "IPM.Note.SMIME.MultipartSigned"),
            FakeReader.Row("3", "a@example.com", messageClass: "REPORT.IPM.Note.NDR"),
        };
        Assert.Equal("2", Assert.Single(Run(reader, new SearchCriteria()).Results).EntryId);
    }

    [Fact]
    public void Date_filter_is_reapplied_exactly()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = new List<object>
        {
            FakeReader.Row("old", "a@example.com", received: Now.AddDays(-8)),
            FakeReader.Row("new", "a@example.com", received: Now.AddDays(-6)),
        };
        var results = Run(reader, new SearchCriteria { Date = { Kind = DateRangeKind.Last7Days } }).Results;
        Assert.Equal("new", Assert.Single(results).EntryId);
    }

    [Fact]
    public void Cancellation_stops_the_search_and_is_reported()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = Enumerable.Range(0, 100).Select(i => (object)FakeReader.Row(i.ToString(), "a@example.com")).ToList();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var (summary, results) = Run(reader, new SearchCriteria(), ct: cts.Token);
        Assert.True(summary.Cancelled);
        Assert.Empty(results);
    }

    [Fact]
    public void Heartbeat_is_invoked_periodically()
    {
        var reader = new FakeReader();
        reader.Folders["inbox"] = Enumerable.Range(0, 120).Select(i => (object)FakeReader.Row(i.ToString(), "a@example.com")).ToList();
        int beats = 0;
        new SearchEngine().Run(reader, new[] { Inbox }, MailFilter.Compile(new SearchCriteria(), Now), false, new SearchProgress(),
            new SearchEngineOptions { Heartbeat = () => beats++, HeartbeatInterval = 50 }, CancellationToken.None);
        Assert.Equal(2, beats);
    }
}
