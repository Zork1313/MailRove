using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MailRove.App.Infrastructure;
using MailRove.App.Services;
using MailRove.Configuration;
using MailRove.Export;
using MailRove.Filtering;
using MailRove.Infrastructure;
using MailRove.Localization;
using MailRove.Models;
using MailRove.Outlook;
using MailRove.Services;

namespace MailRove.App.ViewModels;

public enum ConnectionState { Disconnected, Connecting, Connected, Error }

public sealed record DomainCountItem(string Domain, int Count);

/// <summary>Pagina principale: casella, cartelle, filtri, risultati, anteprima ed esportazione.</summary>
public partial class SearchViewModel : ObservableObject
{
    private readonly IOutlookService _outlook;
    private readonly IBodyProvider _bodies;
    private readonly IExportService _export;
    private readonly ISettingsService _settings;
    private readonly IDialogService _dialogs;
    private readonly IClipboardService _clipboard;
    private readonly IAppLogger _logger;
    private readonly DispatcherTimer _progressTimer;
    private readonly DispatcherTimer _quickFilterTimer;
    private readonly Dictionary<string, int> _domainCounts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Stopwatch _stopwatch = new();
    private CancellationTokenSource? _operationCts;
    private CancellationTokenSource? _previewCts;
    private SearchProgress? _progress;
    private OutlookConnectionInfo? _connection;
    private FolderSelection? _pendingFolderRestore;
    private string[] _quickTerms = Array.Empty<string>();

    public SearchViewModel(IOutlookService outlook, IBodyProvider bodies, IExportService export, ISettingsService settings,
        IDialogService dialogs, IClipboardService clipboard, IAppLogger logger)
    {
        _outlook = outlook;
        _bodies = bodies;
        _export = export;
        _settings = settings;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _logger = logger;
        Localizer.LanguageChanged += (_, _) => OnLanguageChanged();

        ResultsView = (ListCollectionView)CollectionViewSource.GetDefaultView(Results);
        ResultsView.CustomSort = new MailRecordComparer(nameof(MailRecord.ReceivedTime), System.ComponentModel.ListSortDirection.Descending);

        _progressTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _progressTimer.Tick += (_, _) => PumpProgress();
        _quickFilterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _quickFilterTimer.Tick += (_, _) => { _quickFilterTimer.Stop(); ApplyQuickFilter(); };

        if (settings.Current.LastCriteria is { } last)
        {
            Filters.Apply(last);
            _pendingFolderRestore = last.Folders;
        }
    }

    public ISettingsService Settings => _settings;
    public FilterEditorViewModel Filters { get; } = new();
    public FolderPickerViewModel Folders { get; } = new();

    // ------------------------------------------------------------------ Stato connessione

    public ObservableCollection<MailboxInfo> Mailboxes { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand), nameof(AddSharedMailboxCommand), nameof(RefreshFoldersCommand))]
    private ConnectionState _connectionState = ConnectionState.Disconnected;

    [ObservableProperty] private string? _connectionDetail;
    [ObservableProperty] private string? _mailboxNotice;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand))]
    private MailboxInfo? _selectedMailbox;

    public bool IsConnected => ConnectionState == ConnectionState.Connected;

    partial void OnConnectionStateChanged(ConnectionState value)
    {
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(ConnectionText));
        RaiseEmptyState();
    }

    // ------------------------------------------------------------------ Risultati

    public ObservableCollection<MailRecord> Results { get; } = new();
    public ListCollectionView ResultsView { get; }
    public ObservableCollection<DomainCountItem> DomainCounts { get; } = new();

    [ObservableProperty] private string _quickFilter = string.Empty;
    [ObservableProperty] private MailRecord? _selectedRecord;
    [ObservableProperty] private int _selectedCount;
    [ObservableProperty] private int _visibleCount;
    [ObservableProperty] private bool _hasResults;

    public IReadOnlyList<MailRecord> SelectedRecords { get; private set; } = Array.Empty<MailRecord>();

    // ------------------------------------------------------------------ Anteprima

    [ObservableProperty] private string _previewBody = string.Empty;
    [ObservableProperty] private bool _isPreviewLoading;
    [ObservableProperty] private string? _previewError;

    // ------------------------------------------------------------------ Barra di stato

    [ObservableProperty] private long _scannedCount;
    [ObservableProperty] private long _matchedCount;
    [ObservableProperty] private long _errorCount;
    [ObservableProperty] private string _currentFolder = string.Empty;
    [ObservableProperty] private string _elapsedText = "00:00";
    [ObservableProperty] private string _statusText = Localizer.T("Status.ConnectPrompt");
    [ObservableProperty] private bool _statusIsError;
    [ObservableProperty] private string? _lastExportPath;
    [ObservableProperty] private double _exportProgress;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand), nameof(CancelCommand), nameof(ExportCommand), nameof(RefreshFoldersCommand))]
    private bool _isSearching;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyCanExecuteChangedFor(nameof(SearchCommand), nameof(CancelCommand), nameof(ExportCommand), nameof(RefreshFoldersCommand))]
    private bool _isExporting;

    public bool IsBusy => IsSearching || IsExporting;

    // ------------------------------------------------------------------ Stato vuoto della tabella

    [ObservableProperty] private bool _hasSearched;

    public bool ShowEmptyState => !HasResults;

    public string EmptyTitle =>
        Localizer.T(IsSearching ? "Empty.Searching.Title"
            : !IsConnected ? "Empty.NotConnected.Title"
            : HasSearched ? "Empty.NoMatches.Title"
            : "Empty.Ready.Title");

    public string EmptyMessage =>
        Localizer.T(IsSearching ? "Empty.Searching.Message"
            : !IsConnected ? "Empty.NotConnected.Message"
            : HasSearched ? "Empty.NoMatches.Message"
            : "Empty.Ready.Message");

    /// <summary>Testo dello stato di connessione (derivato dallo stato, quindi sempre nella lingua corrente).</summary>
    public string ConnectionText => Localizer.T("Connection.State." + ConnectionState);

    public string SelectedCountText => Localizer.T("Results.SelectedCount", SelectedCount);

    partial void OnSelectedCountChanged(int value) => OnPropertyChanged(nameof(SelectedCountText));

    private void OnLanguageChanged()
    {
        RaiseEmptyState();
        OnPropertyChanged(nameof(ConnectionText));
        OnPropertyChanged(nameof(SelectedCountText));
        if (SelectedMailbox is { } m) MailboxNotice = BuildNotice(m);
        if (_connection is not null) ConnectionDetail = BuildConnectionDetail(_connection);
    }

    private static string BuildConnectionDetail(OutlookConnectionInfo c) =>
        Localizer.T("Connection.Detail", c.OutlookVersion, c.ProfileName, c.ConnectionModeLabel)
        + (c.StartedByApplication ? Localizer.T("Connection.StartedInBackground") : string.Empty);

    private void RaiseEmptyState()
    {
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(EmptyMessage));
    }

    partial void OnIsSearchingChanged(bool value) => RaiseEmptyState();
    partial void OnHasSearchedChanged(bool value) => RaiseEmptyState();
    partial void OnHasResultsChanged(bool value) => RaiseEmptyState();

    // ------------------------------------------------------------------ Connessione e caselle

    [RelayCommand]
    public async Task ConnectAsync()
    {
        if (ConnectionState == ConnectionState.Connecting) return;
        ConnectionState = ConnectionState.Connecting;
        ConnectionDetail = null;
        try
        {
            _connection = await _outlook.ConnectAsync();
            ConnectionState = ConnectionState.Connected;
            ConnectionDetail = BuildConnectionDetail(_connection);
            await LoadMailboxesAsync();
            SetStatus(Localizer.T("Status.Connected"));
        }
        catch (Exception ex)
        {
            _logger.Error("Connessione non riuscita", ex);
            ConnectionState = ConnectionState.Error;
            ConnectionDetail = OutlookErrors.Describe(ex);
            SetStatus(ConnectionDetail, true);
        }
    }

    private async Task LoadMailboxesAsync()
    {
        var previous = SelectedMailbox?.Id ?? _settings.Current.LastMailboxId;
        var list = (await _outlook.GetMailboxesAsync()).ToList();
        foreach (var address in _settings.Current.SharedMailboxes.ToList())
        {
            try
            {
                list.Add(await _outlook.OpenSharedMailboxAsync(address));
            }
            catch (Exception ex)
            {
                _logger.Warn("Casella condivisa salvata non accessibile", ex);
                SetStatus(Localizer.T("Status.SharedUnavailable", address, OutlookErrors.Describe(ex)), true);
            }
        }

        Mailboxes.Clear();
        foreach (var m in list) Mailboxes.Add(m);
        SelectedMailbox = Mailboxes.FirstOrDefault(m => m.Id == previous)
                          ?? Mailboxes.FirstOrDefault(m => m.Kind == MailboxKind.Primary)
                          ?? Mailboxes.FirstOrDefault();
        if (Mailboxes.Count == 0) SetStatus(Localizer.T("Status.NoMailboxes"), true);
    }

    partial void OnSelectedMailboxChanged(MailboxInfo? value)
    {
        if (value is null)
        {
            Folders.Reset();
            MailboxNotice = null;
            return;
        }
        _settings.Current.LastMailboxId = value.Id;
        MailboxNotice = BuildNotice(value);
        _ = LoadFoldersAsync(value);
    }

    private string? BuildNotice(MailboxInfo mailbox)
    {
        var notes = new List<string>();
        if (_connection?.IsOfflineMode == true)
            notes.Add(Localizer.T("Notice.Offline"));
        if (mailbox.IsCachedExchange)
            notes.Add(Localizer.T("Notice.Cached"));
        if (mailbox.Kind == MailboxKind.OnlineArchive)
            notes.Add(Localizer.T("Notice.OnlineArchive"));
        if (mailbox.Kind == MailboxKind.SharedByAddress)
            notes.Add(Localizer.T("Notice.SharedByAddress"));
        if (mailbox.Kind == MailboxKind.Delegate && mailbox.IsCachedExchange)
            notes.Add(Localizer.T("Notice.SharedNotCached"));
        return notes.Count == 0 ? null : string.Join(" ", notes);
    }

    private async Task LoadFoldersAsync(MailboxInfo mailbox)
    {
        Folders.IsLoading = true;
        Folders.LoadError = null;
        try
        {
            var tree = await _outlook.GetFolderTreeAsync(mailbox);
            if (!ReferenceEquals(SelectedMailbox, mailbox)) return;
            FolderSelection? restore = null;
            if (_pendingFolderRestore is { } pending && pending.MailboxId == mailbox.Id) restore = pending;
            _pendingFolderRestore = null;
            Folders.Load(tree, restore);
        }
        catch (Exception ex)
        {
            _logger.Error("Caricamento cartelle non riuscito", ex);
            Folders.Reset();
            Folders.LoadError = OutlookErrors.Describe(ex);
            SetStatus(Localizer.T("Status.FoldersLoadFailed", Folders.LoadError), true);
        }
        finally
        {
            Folders.IsLoading = false;
            SearchCommand.NotifyCanExecuteChanged();
        }
    }

    private bool CanUseOutlook() => IsConnected && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanUseOutlook))]
    private async Task RefreshFoldersAsync()
    {
        if (SelectedMailbox is { } m) await LoadFoldersAsync(m);
    }

    [RelayCommand(CanExecute = nameof(IsConnected))]
    private async Task AddSharedMailboxAsync()
    {
        var address = _dialogs.Prompt(Localizer.T("Shared.Prompt.Title"), Localizer.T("Shared.Prompt.Message"),
            placeholder: Localizer.T("Shared.Prompt.Placeholder"));
        if (string.IsNullOrWhiteSpace(address)) return;
        var normalized = SmtpAddress.Normalize(address);
        if (normalized.Length == 0)
        {
            await _dialogs.ShowErrorAsync(Localizer.T("Shared.InvalidAddress.Title"), Localizer.T("Shared.InvalidAddress.Message", address));
            return;
        }
        try
        {
            SetStatus(Localizer.T("Status.OpeningMailbox", normalized));
            var mailbox = await _outlook.OpenSharedMailboxAsync(normalized);
            var existing = Mailboxes.FirstOrDefault(m => m.Id == mailbox.Id);
            if (existing is not null) Mailboxes.Remove(existing);
            Mailboxes.Add(mailbox);
            if (!_settings.Current.SharedMailboxes.Contains(normalized, StringComparer.OrdinalIgnoreCase))
            {
                _settings.Current.SharedMailboxes.Add(normalized);
                _settings.Save();
            }
            SelectedMailbox = mailbox;
            SetStatus(Localizer.T("Status.SharedAdded", normalized));
        }
        catch (Exception ex)
        {
            await _dialogs.ShowErrorAsync(Localizer.T("Shared.Error.Title"), OutlookErrors.Describe(ex));
            SetStatus(Localizer.T("Shared.Error.Title"), true);
        }
    }

    [RelayCommand]
    private async Task RemoveSharedMailboxAsync()
    {
        if (SelectedMailbox is not { Kind: MailboxKind.SharedByAddress, SharedAddress: { } address } mailbox) return;
        if (!await _dialogs.ConfirmAsync(Localizer.T("Shared.Remove.Title"), Localizer.T("Shared.Remove.Message", address), Localizer.T("Common.Remove"))) return;
        _settings.Current.SharedMailboxes.RemoveAll(a => string.Equals(a, address, StringComparison.OrdinalIgnoreCase));
        _settings.Save();
        Mailboxes.Remove(mailbox);
        SelectedMailbox = Mailboxes.FirstOrDefault();
    }

    // ------------------------------------------------------------------ Ricerca

    public SearchCriteria CaptureCriteria() => Filters.ToCriteria(Folders.ToSelection(SelectedMailbox?.Id));

    public void ApplyCriteria(SearchCriteria criteria)
    {
        Filters.Apply(criteria);
        var folders = criteria.Folders ?? new FolderSelection();
        if (folders.MailboxId is { } id && SelectedMailbox?.Id != id && Mailboxes.FirstOrDefault(m => m.Id == id) is { } mailbox)
        {
            _pendingFolderRestore = folders;
            SelectedMailbox = mailbox;
        }
        else if (Folders.HasTree)
        {
            Folders.ApplySelection(folders);
        }
        else
        {
            _pendingFolderRestore = folders;
        }
    }

    private bool CanSearch() => IsConnected && !IsBusy && SelectedMailbox is not null && Folders.HasTree;

    [RelayCommand(CanExecute = nameof(CanSearch))]
    private async Task SearchAsync()
    {
        var criteria = CaptureCriteria();
        MailFilter filter;
        try
        {
            filter = MailFilter.Compile(criteria, DateTime.Now);
        }
        catch (FilterValidationException ex)
        {
            await _dialogs.ShowErrorAsync(Localizer.T("Search.InvalidFilters.Title"), ex.Message);
            return;
        }

        var targets = FolderSelectionResolver.Resolve(Folders.RawRoots, criteria.Folders);
        if (targets.Count == 0)
        {
            await _dialogs.ShowInfoAsync(Localizer.T("Search.NoFolders.Title"), Localizer.T("Search.NoFolders.Message"));
            return;
        }

        _settings.Current.LastCriteria = criteria;
        TrySaveSettings();

        ClearResults();
        HasSearched = true;
        _progress = new SearchProgress();
        _operationCts = new CancellationTokenSource();
        IsSearching = true;
        StatusIsError = false;
        StatusText = Localizer.T("Status.Searching", targets.Count);
        _stopwatch.Restart();
        _progressTimer.Start();

        try
        {
            var summary = await _outlook.SearchAsync(targets, filter, criteria.DeduplicateByMessageId, _progress, _operationCts.Token);
            PumpProgress();
            var text = new StringBuilder(Localizer.T(summary.Cancelled ? "Status.SearchCancelled" : "Status.SearchCompleted"));
            text.Append(" · ").Append(Localizer.T("Status.SearchSummary", summary.Matched, summary.Scanned));
            if (summary.Duplicates > 0) text.Append(" · ").Append(Localizer.T("Status.Duplicates", summary.Duplicates));
            if (summary.Errors > 0) text.Append(" · ").Append(Localizer.T("Status.Errors", summary.Errors));
            if (summary.FoldersFailed > 0) text.Append(" · ").Append(Localizer.T("Status.FoldersFailed", summary.FoldersFailed));
            if (summary.RegexTimeouts > 0) text.Append(" · ").Append(Localizer.T("Status.RegexTimeouts", summary.RegexTimeouts));
            SetStatus(text.ToString(), summary.Errors > 0 && summary.Matched == 0);
            foreach (var w in _progress.DrainWarnings()) _logger.Warn(w);
        }
        catch (Exception ex)
        {
            PumpProgress();
            _logger.Error("Ricerca interrotta", ex);
            var message = OutlookErrors.Describe(ex);
            SetStatus(Localizer.T("Status.SearchInterrupted", message), true);
            if (!_outlook.IsConnected)
            {
                ConnectionState = ConnectionState.Error;
                ConnectionDetail = message;
            }
            await _dialogs.ShowErrorAsync(Localizer.T("Search.Interrupted.Title"), message);
        }
        finally
        {
            _stopwatch.Stop();
            _progressTimer.Stop();
            ElapsedText = FormatElapsed(_stopwatch.Elapsed);
            CurrentFolder = string.Empty;
            IsSearching = false;
            _operationCts?.Dispose();
            _operationCts = null;
        }
    }

    private void PumpProgress()
    {
        if (_progress is null) return;
        var batch = _progress.DrainMatches(5000);
        if (batch.Count > 0)
        {
            foreach (var r in batch)
            {
                Results.Add(r);
                var key = string.IsNullOrEmpty(r.SenderDomain) ? Localizer.T("Common.UnresolvedDomain") : r.SenderDomain;
                _domainCounts[key] = _domainCounts.TryGetValue(key, out var n) ? n + 1 : 1;
            }
            RefreshDomainCounts();
            UpdateCounts();
        }
        ScannedCount = _progress.Scanned;
        MatchedCount = _progress.Matched;
        ErrorCount = _progress.Errors;
        CurrentFolder = _progress.FolderCount > 0
            ? $"{_progress.CurrentFolder} ({_progress.FolderIndex}/{_progress.FolderCount})"
            : _progress.CurrentFolder;
        ElapsedText = FormatElapsed(_stopwatch.Elapsed);
    }

    private static string FormatElapsed(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : t.ToString(@"mm\:ss", CultureInfo.InvariantCulture);

    private void RefreshDomainCounts()
    {
        DomainCounts.Clear();
        foreach (var kv in _domainCounts.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
            DomainCounts.Add(new DomainCountItem(kv.Key, kv.Value));
    }

    private void ClearResults()
    {
        _previewCts?.Cancel();
        Results.Clear();
        _domainCounts.Clear();
        DomainCounts.Clear();
        SelectedRecord = null;
        SelectedRecords = Array.Empty<MailRecord>();
        SelectedCount = 0;
        PreviewBody = string.Empty;
        PreviewError = null;
        ScannedCount = MatchedCount = ErrorCount = 0;
        ElapsedText = "00:00";
        UpdateCounts();
    }

    [RelayCommand]
    private void ClearAll()
    {
        if (IsBusy) return;
        ClearResults();
        SetStatus(Localizer.T("Status.ResultsCleared"));
    }

    private bool CanCancel() => IsBusy;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        _operationCts?.Cancel();
        StatusText = Localizer.T(IsSearching ? "Status.CancellingSearch" : "Status.CancellingExport");
    }

    // ------------------------------------------------------------------ Filtro rapido e selezione

    partial void OnQuickFilterChanged(string value)
    {
        _quickFilterTimer.Stop();
        _quickFilterTimer.Start();
    }

    private void ApplyQuickFilter()
    {
        _quickTerms = (QuickFilter ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        ResultsView.Filter = _quickTerms.Length == 0 ? null : MatchesQuickFilter;
        UpdateCounts();
    }

    private bool MatchesQuickFilter(object o)
    {
        if (o is not MailRecord r) return false;
        foreach (var term in _quickTerms)
        {
            if (!(r.Subject.Contains(term, StringComparison.OrdinalIgnoreCase)
                  || r.SenderAddress.Contains(term, StringComparison.OrdinalIgnoreCase)
                  || r.SenderName.Contains(term, StringComparison.OrdinalIgnoreCase)
                  || r.FolderPath.Contains(term, StringComparison.OrdinalIgnoreCase)
                  || r.BodyPreview.Contains(term, StringComparison.OrdinalIgnoreCase)))
                return false;
        }
        return true;
    }

    private void UpdateCounts()
    {
        VisibleCount = ResultsView.Count;
        HasResults = Results.Count > 0;
    }

    /// <summary>Chiamato dalla vista quando cambia la selezione della griglia.</summary>
    public void SetSelection(IReadOnlyList<MailRecord> records)
    {
        SelectedRecords = records;
        SelectedCount = records.Count;
    }

    public void SortBy(string member, System.ComponentModel.ListSortDirection direction)
    {
        ResultsView.CustomSort = new MailRecordComparer(member, direction);
    }

    partial void OnSelectedRecordChanged(MailRecord? value) => _ = LoadPreviewAsync(value);

    private async Task LoadPreviewAsync(MailRecord? record)
    {
        _previewCts?.Cancel();
        _previewCts = new CancellationTokenSource();
        var ct = _previewCts.Token;
        PreviewError = null;
        if (record is null)
        {
            PreviewBody = string.Empty;
            IsPreviewLoading = false;
            return;
        }

        IsPreviewLoading = true;
        try
        {
            await Task.Delay(120, ct);
            var body = await _bodies.GetBodyAsync(record, ct);
            if (ct.IsCancellationRequested) return;
            PreviewBody = body;
            if (string.IsNullOrEmpty(record.BodyPreview)) record.BodyPreview = TextUtils.MakePreview(body);
        }
        catch (OperationCanceledException)
        {
            // selezione cambiata
        }
        catch (Exception ex)
        {
            if (ct.IsCancellationRequested) return;
            _logger.Warn("Anteprima non disponibile", ex);
            PreviewBody = string.Empty;
            PreviewError = Localizer.T("Preview.Error", OutlookErrors.Describe(ex));
        }
        finally
        {
            if (!ct.IsCancellationRequested) IsPreviewLoading = false;
        }
    }

    // ------------------------------------------------------------------ Azioni sui risultati

    private IReadOnlyList<MailRecord> SelectionOrCurrent() =>
        SelectedRecords.Count > 0 ? SelectedRecords : SelectedRecord is { } r ? new[] { r } : Array.Empty<MailRecord>();

    [RelayCommand]
    private async Task OpenInOutlookAsync(MailRecord? record)
    {
        record ??= SelectedRecord;
        if (record is null) return;
        try
        {
            await _outlook.OpenInOutlookAsync(record);
        }
        catch (Exception ex)
        {
            await _dialogs.ShowErrorAsync(Localizer.T("OpenInOutlook.Error.Title"), OutlookErrors.Describe(ex));
        }
    }

    [RelayCommand]
    private void CopyRows()
    {
        var rows = SelectionOrCurrent();
        if (rows.Count == 0) return;
        var sb = new StringBuilder();
        sb.AppendLine(string.Join("\t", new[] { ExportColumn.ReceivedTime, ExportColumn.SenderDomain, ExportColumn.SenderAddress, ExportColumn.SenderName, ExportColumn.Subject, ExportColumn.Folder }.Select(ExportColumns.Header)));
        foreach (var r in OrderAsView(rows))
            sb.Append(r.ReceivedTime.ToString("g")).Append('\t')
              .Append(Clean(r.SenderDomain)).Append('\t')
              .Append(Clean(r.SenderAddress)).Append('\t')
              .Append(Clean(r.SenderName)).Append('\t')
              .Append(Clean(r.Subject)).Append('\t')
              .Append(Clean(r.FolderPath)).AppendLine();
        CopyText(sb.ToString(), Localizer.T("Status.RowsCopied", rows.Count));
    }

    private static string Clean(string s) => s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    [RelayCommand]
    private void CopyAddresses()
    {
        var rows = SelectionOrCurrent();
        if (rows.Count == 0) return;
        var addresses = rows.Select(r => r.SenderAddress).Where(a => a.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);
        CopyText(string.Join(Environment.NewLine, addresses), Localizer.T("Status.AddressesCopied"));
    }

    [RelayCommand]
    private void CopySubject()
    {
        if (SelectedRecord is { } r) CopyText(r.Subject, Localizer.T("Status.SubjectCopied"));
    }

    [RelayCommand]
    private void CopyPreview()
    {
        if (!string.IsNullOrEmpty(PreviewBody)) CopyText(PreviewBody, Localizer.T("Status.PreviewCopied"));
    }

    private void CopyText(string text, string status)
    {
        if (_clipboard.SetText(text)) SetStatus(status);
        else SetStatus(Localizer.T("Status.ClipboardUnavailable"), true);
    }

    [RelayCommand]
    private void AddDomainToFilter()
    {
        foreach (var d in SelectionOrCurrent().Select(r => r.SenderDomain).Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            if (!Filters.IncludeSenders.Contains(d, StringComparer.OrdinalIgnoreCase)) Filters.IncludeSenders.Add(d);
    }

    [RelayCommand]
    private void ExcludeDomain()
    {
        foreach (var d in SelectionOrCurrent().Select(r => r.SenderDomain).Where(d => d.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            if (!Filters.ExcludeSenders.Contains(d, StringComparer.OrdinalIgnoreCase)) Filters.ExcludeSenders.Add(d);
    }

    private IEnumerable<MailRecord> OrderAsView(IReadOnlyList<MailRecord> rows)
    {
        if (ResultsView.CustomSort is MailRecordComparer comparer)
            return rows.OrderBy(r => r, comparer);
        return rows;
    }

    // ------------------------------------------------------------------ Esportazione

    private bool CanExport() => !IsBusy && Results.Count > 0;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        var settings = _settings.Current.Export;
        var dialogVm = new ExportDialogViewModel(settings, ResultsView.Count, SelectedRecords.Count);
        if (!_dialogs.ShowExportDialog(dialogVm)) return;

        var options = dialogVm.ToOptions();
        dialogVm.SaveTo(settings);
        TrySaveSettings();

        var (ext, filter) = options.Format switch
        {
            ExportFormat.Xlsx => (".xlsx", Localizer.T("Export.FileFilter.Xlsx")),
            ExportFormat.Csv => (".csv", Localizer.T("Export.FileFilter.Csv")),
            ExportFormat.Json => (".json", Localizer.T("Export.FileFilter.Json")),
            _ => (".txt", Localizer.T("Export.FileFilter.Txt"))
        };
        var path = _dialogs.SaveFile(Localizer.T("Export.Title"), filter, $"mailrove_{DateTime.Now:yyyyMMdd_HHmm}{ext}", settings.LastDirectory);
        if (path is null) return;
        settings.LastDirectory = Path.GetDirectoryName(path);
        TrySaveSettings();

        IReadOnlyList<MailRecord> items = dialogVm.Scope == ExportScope.Selected
            ? OrderAsView(SelectedRecords).ToList()
            : ResultsView.Cast<MailRecord>().ToList();

        _operationCts = new CancellationTokenSource();
        IsExporting = true;
        ExportProgress = 0;
        StatusIsError = false;
        StatusText = Localizer.T("Status.Exporting", items.Count);
        var progress = new Progress<int>(n =>
        {
            ExportProgress = items.Count == 0 ? 100 : n * 100.0 / items.Count;
            StatusText = Localizer.T("Status.ExportProgress", n, items.Count);
        });

        try
        {
            var ct = _operationCts.Token;
            var result = await Task.Run(() => _export.ExportAsync(items, path, options, _bodies, progress, ct), ct);
            LastExportPath = result.Path;
            var text = new StringBuilder(Localizer.T("Status.Exported", result.Exported, Path.GetFileName(result.Path)));
            if (result.BodyErrors > 0) text.Append(" · ").Append(Localizer.T("Status.ExportBodyErrors", result.BodyErrors));
            if (result.CellsSplit > 0) text.Append(" · ").Append(Localizer.T("Status.ExportLongCells", result.CellsSplit, Localizer.T("Export.Excel.OverflowSheet")));
            SetStatus(text.ToString(), result.BodyErrors > 0);
            _logger.Info($"Esportazione completata: {result.Exported} elementi, formato {options.Format}");
        }
        catch (OperationCanceledException)
        {
            SetStatus(Localizer.T("Status.ExportCancelled"));
        }
        catch (Exception ex)
        {
            _logger.Error("Esportazione non riuscita", ex);
            SetStatus(Localizer.T("Export.Failed.Title"), true);
            await _dialogs.ShowErrorAsync(Localizer.T("Export.Failed.Title"), ex is IOException or UnauthorizedAccessException
                ? Localizer.T("Export.Failed.FileLocked", ex.Message)
                : OutlookErrors.Describe(ex));
        }
        finally
        {
            IsExporting = false;
            _operationCts?.Dispose();
            _operationCts = null;
        }
    }

    [RelayCommand]
    private void OpenExportFolder()
    {
        if (LastExportPath is null || !File.Exists(LastExportPath)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{LastExportPath}\"") { UseShellExecute = true });
    }

    // ------------------------------------------------------------------ Utilità

    private void SetStatus(string text, bool isError = false)
    {
        StatusText = text;
        StatusIsError = isError;
    }

    private void TrySaveSettings()
    {
        try { _settings.Save(); }
        catch (Exception ex) { _logger.Warn("Salvataggio impostazioni non riuscito", ex); }
    }

    public void PersistState()
    {
        var criteria = CaptureCriteria();
        if (!Folders.HasTree && _pendingFolderRestore is not null) criteria.Folders = _pendingFolderRestore;
        else if (!Folders.HasTree && _settings.Current.LastCriteria?.Folders is { } previous) criteria.Folders = previous;
        _settings.Current.LastCriteria = criteria;
        TrySaveSettings();
    }
}
