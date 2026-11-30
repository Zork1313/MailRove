using System.Globalization;
using System.Runtime.InteropServices;
using MailRove.Configuration;
using MailRove.Filtering;
using MailRove.Infrastructure;
using MailRove.Outlook;
using MailRove.Outlook.Infrastructure;
using MailRove.Services;

namespace MailRove.Tests;

public sealed class ConfigurationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "eme-cfg-" + Guid.NewGuid().ToString("N"));

    public ConfigurationTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static SearchPreset Sample(string name) => new()
    {
        Name = name,
        Criteria = new SearchCriteria
        {
            Sender = new SenderFilter { Include = { "example.com" }, IncludeSubdomains = true },
            Subject = new TextFilterGroup { Operator = LogicalOperator.Or, Conditions = { new TextCondition(TextMatchMode.Regex, @"RAS\d+") } },
            Date = new DateFilter { Kind = DateRangeKind.Custom, From = new DateTime(2026, 1, 1), To = new DateTime(2026, 6, 30) }
        }
    };

    [Fact]
    public void Presets_round_trip()
    {
        var svc = new PresetService(Path.Combine(_dir, "presets.json"), NullLogger.Instance);
        svc.Save(new[] { Sample("Uno"), Sample("Due") });
        var loaded = svc.Load();
        Assert.Equal(new[] { "Uno", "Due" }, loaded.Select(p => p.Name));
        var c = loaded[0].Criteria;
        Assert.True(c.Sender.IncludeSubdomains);
        Assert.Equal(LogicalOperator.Or, c.Subject.Operator);
        Assert.Equal(TextMatchMode.Regex, c.Subject.Conditions[0].Mode);
        Assert.Equal(new DateTime(2026, 6, 30), c.Date.To);
        Assert.Equal(FolderSelection.DefaultExclusions.Count, c.Folders.ExcludedSpecialFolders.Count); // nessuna duplicazione
    }

    [Fact]
    public void Presets_export_and_import_regenerate_ids()
    {
        var svc = new PresetService(Path.Combine(_dir, "presets.json"), NullLogger.Instance);
        var original = Sample("Esportato");
        var file = Path.Combine(_dir, "export.json");
        svc.Export(file, new[] { original });
        var imported = svc.Import(file);
        Assert.Equal("Esportato", Assert.Single(imported).Name);
        Assert.NotEqual(original.Id, imported[0].Id);
    }

    [Fact]
    public void Import_rejects_invalid_json_and_invalid_filters()
    {
        var svc = new PresetService(Path.Combine(_dir, "presets.json"), NullLogger.Instance);
        var bad = Path.Combine(_dir, "bad.json");
        File.WriteAllText(bad, "{ non json");
        Assert.Throws<InvalidDataException>(() => svc.Import(bad));

        var badRegex = Sample("Regex rotta");
        badRegex.Criteria.Subject.Conditions[0].Value = "([";
        var file = Path.Combine(_dir, "regex.json");
        svc.Export(file, new[] { badRegex });
        var ex = Assert.Throws<InvalidDataException>(() => svc.Import(file));
        Assert.Contains("Regex rotta", ex.Message);
    }

    [Fact]
    public void Corrupt_settings_fall_back_to_defaults_and_are_backed_up()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ \"theme\": 42, ");
        var svc = new SettingsService(path, NullLogger.Instance);
        Assert.Equal(AppTheme.Dark, svc.Current.Theme);
        Assert.True(File.Exists(path + ".bak"));
        svc.Current.Theme = AppTheme.Light;
        svc.Save();
        Assert.Equal(AppTheme.Light, new SettingsService(path, NullLogger.Instance).Current.Theme);
    }

    [Fact]
    public void Settings_are_stored_only_under_localappdata()
    {
        Assert.StartsWith(AppPaths.Root, AppPaths.Settings);
        Assert.StartsWith(AppPaths.Root, AppPaths.Presets);
        Assert.StartsWith(AppPaths.Root, AppPaths.Logs);
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MailRove"), AppPaths.Root);
    }
}

public class TextUtilsTests
{
    [Fact]
    public void Preview_collapses_whitespace_and_truncates()
    {
        Assert.Equal("Buongiorno, si richiede", TextUtils.MakePreview("Buongiorno,\r\n\r\n   si richiede"));
        var p = TextUtils.MakePreview(new string('x', 500), 50);
        Assert.Equal(51, p.Length);
        Assert.EndsWith("…", p);
    }

    [Fact]
    public void Chunk_does_not_split_surrogate_pairs()
    {
        var text = "ab😀cd😀";
        var chunks = TextUtils.Chunk(text, 3).ToList();
        Assert.Equal(text, string.Concat(chunks));
        Assert.All(chunks, c => Assert.False(char.IsHighSurrogate(c[^1])));
    }
}

public class OutlookLayerTests
{
    [Fact]
    public async Task StaWorker_runs_on_a_single_sta_thread_and_propagates_exceptions()
    {
        using var worker = new StaWorker();
        var apartment = await worker.InvokeAsync(() => Thread.CurrentThread.GetApartmentState());
        Assert.Equal(ApartmentState.STA, apartment);
        var id1 = await worker.InvokeAsync(() => Environment.CurrentManagedThreadId);
        var id2 = await worker.InvokeAsync(() => Environment.CurrentManagedThreadId);
        Assert.Equal(id1, id2);
        await Assert.ThrowsAsync<InvalidOperationException>(() => worker.InvokeAsync<int>(() => throw new InvalidOperationException("boom")));
    }

    [Fact]
    public async Task StaWorker_processes_pending_work_during_long_operations()
    {
        using var worker = new StaWorker();
        var started = new ManualResetEventSlim();
        Task<int>? inner = null;
        var outer = worker.InvokeAsync(() =>
        {
            started.Set();
            SpinWait.SpinUntil(() => inner is not null, 2000);
            for (int i = 0; i < 50 && !inner!.IsCompleted; i++) { worker.ProcessPending(); Thread.Sleep(10); }
            return inner!.IsCompleted;
        });
        Assert.True(started.Wait(TimeSpan.FromSeconds(5)));
        inner = worker.InvokeAsync(() => 42);
        Assert.True(await outer);
        Assert.Equal(42, await inner);
    }

    [Fact]
    public async Task StaWorker_honours_cancellation_before_execution()
    {
        using var worker = new StaWorker();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var task = worker.InvokeAsync(() => 1, cts.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.True(task.IsCanceled);
    }

    [Fact]
    public void Date_prefilter_widens_range_and_uses_regional_format()
    {
        var it = CultureInfo.GetCultureInfo("it-IT");
        var f = OutlookStoreReader.BuildDateFilter(new DateTime(2026, 3, 10, 8, 0, 0), new DateTime(2026, 4, 1), it);
        Assert.Equal("[ReceivedTime] >= '09/03/2026 08:00' AND [ReceivedTime] < '02/04/2026 00:00'", f);
        Assert.Null(OutlookStoreReader.BuildDateFilter(null, null, it));
    }

    [Fact]
    public void Store_classification()
    {
        Assert.Equal(Models.MailboxKind.Primary, OutlookService.ClassifyStore(0, "mario@example.com"));
        Assert.Equal(Models.MailboxKind.Delegate, OutlookService.ClassifyStore(1, "ufficio@example.com"));
        Assert.Equal(Models.MailboxKind.OnlineArchive, OutlookService.ClassifyStore(4, "Archivio online - mario@example.com"));
        Assert.Equal(Models.MailboxKind.DataFile, OutlookService.ClassifyStore(3, "Archivio.pst"));
    }

    [Theory]
    [InlineData(unchecked((int)0x80040154), "non risulta installato")]
    [InlineData(unchecked((int)0x80080005), "privilegi")]
    [InlineData(unchecked((int)0x80070005), "negato")]
    [InlineData(unchecked((int)0x800706BA), "interrotta")]
    public void Com_errors_are_translated(int hresult, string expectedFragment) =>
        Assert.Contains(expectedFragment, OutlookErrors.Describe(new COMException("x", hresult)));

    [Fact]
    public void Unavailable_exception_message_is_preserved() =>
        Assert.Equal("Messaggio", OutlookErrors.Describe(new OutlookUnavailableException("Messaggio")));

    [Fact]
    public void Body_cache_evicts_least_recently_used()
    {
        var cache = new BodyCache(maxItems: 2, maxChars: 1000);
        cache.Set("a", "1");
        cache.Set("b", "2");
        Assert.True(cache.TryGet("a", out _));
        cache.Set("c", "3");
        Assert.False(cache.TryGet("b", out _));
        Assert.True(cache.TryGet("a", out var a));
        Assert.Equal("1", a);
    }
}
