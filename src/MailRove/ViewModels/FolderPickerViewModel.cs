using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MailRove.Filtering;
using MailRove.Localization;
using MailRove.Models;

namespace MailRove.App.ViewModels;

public partial class FolderNodeViewModel : ObservableObject
{
    private readonly Action _onCheckedChanged;

    public FolderNodeViewModel(FolderNode node, Action onCheckedChanged, int depth)
    {
        Node = node;
        _onCheckedChanged = onCheckedChanged;
        _isExpanded = depth < 1;
        foreach (var c in node.Children) Children.Add(new FolderNodeViewModel(c, onCheckedChanged, depth + 1));
    }

    public FolderNode Node { get; }
    public string Name => Node.Name;
    public ObservableCollection<FolderNodeViewModel> Children { get; } = new();

    public string? KindLabel => Node.Kind switch
    {
        SpecialFolderKind.SentMail or SpecialFolderKind.Drafts or SpecialFolderKind.DeletedItems or SpecialFolderKind.Junk or SpecialFolderKind.Outbox
            => Localizer.T("Folder.Tag." + Node.Kind),
        SpecialFolderKind.SyncIssues or SpecialFolderKind.Conflicts or SpecialFolderKind.LocalFailures or SpecialFolderKind.ServerFailures
            => Localizer.T("Folder.Tag.SyncIssues"),
        _ => null
    };

    public void RefreshLanguage()
    {
        OnPropertyChanged(nameof(KindLabel));
        foreach (var c in Children) c.RefreshLanguage();
    }

    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => _onCheckedChanged();

    public IEnumerable<FolderNodeViewModel> Flatten()
    {
        yield return this;
        foreach (var c in Children)
            foreach (var d in c.Flatten())
                yield return d;
    }
}

public partial class ExclusionOption : ObservableObject
{
    public ExclusionOption(SpecialFolderKind kind, bool excluded)
    {
        Kind = kind;
        _isExcluded = excluded;
        Localizer.LanguageChanged += (_, _) => OnPropertyChanged(nameof(Label));
    }

    public SpecialFolderKind Kind { get; }
    public string Label => Localizer.T("Folder.Special." + Kind);
    [ObservableProperty] private bool _isExcluded;
}

/// <summary>Selezione delle cartelle della casella corrente.</summary>
public partial class FolderPickerViewModel : ObservableObject
{
    private bool _suspendSummary;

    public FolderPickerViewModel()
    {
        var defaults = FolderSelection.DefaultExclusions.ToHashSet();
        Localizer.LanguageChanged += (_, _) =>
        {
            foreach (var r in Roots) r.RefreshLanguage();
            OnPropertyChanged(nameof(Summary));
        };
        foreach (var kind in new[]
                 {
                     SpecialFolderKind.SentMail, SpecialFolderKind.Drafts, SpecialFolderKind.DeletedItems,
                     SpecialFolderKind.Junk, SpecialFolderKind.Outbox, SpecialFolderKind.SyncIssues
                 })
        {
            var option = new ExclusionOption(kind, defaults.Contains(kind));
            option.PropertyChanged += (_, _) => OnPropertyChanged(nameof(Summary));
            Exclusions.Add(option);
        }
    }

    public ObservableCollection<FolderNodeViewModel> Roots { get; } = new();
    public ObservableCollection<ExclusionOption> Exclusions { get; } = new();
    public IReadOnlyList<FolderNode> RawRoots { get; private set; } = Array.Empty<FolderNode>();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Summary))]
    private bool _allFolders = true;

    [ObservableProperty] private bool _includeSubfolders = true;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _loadError;
    [ObservableProperty] private bool _isOpen;

    public bool HasTree => RawRoots.Count > 0;

    public string Summary
    {
        get
        {
            if (IsLoading) return Localizer.T("Folder.Summary.Loading");
            if (!HasTree) return Localizer.T("Folder.Summary.None");
            if (AllFolders) return Localizer.T("Folder.Summary.All");
            var selected = Roots.SelectMany(r => r.Flatten()).Where(n => n.IsChecked).ToList();
            return selected.Count switch
            {
                0 => Localizer.T("Folder.Summary.NoneSelected"),
                1 => selected[0].Name,
                _ => Localizer.T("Folder.Summary.Count", selected.Count)
            };
        }
    }

    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(Summary));

    public void Load(IReadOnlyList<FolderNode> roots, FolderSelection? restore)
    {
        _suspendSummary = true;
        Roots.Clear();
        RawRoots = roots;
        foreach (var r in roots) Roots.Add(new FolderNodeViewModel(r, OnNodeChecked, 0));
        _suspendSummary = false;
        if (restore is not null) ApplySelection(restore);
        OnPropertyChanged(nameof(HasTree));
        OnPropertyChanged(nameof(Summary));
    }

    public void Reset()
    {
        Roots.Clear();
        RawRoots = Array.Empty<FolderNode>();
        OnPropertyChanged(nameof(HasTree));
        OnPropertyChanged(nameof(Summary));
    }

    private void OnNodeChecked()
    {
        if (_suspendSummary) return;
        if (AllFolders && Roots.SelectMany(r => r.Flatten()).Any(n => n.IsChecked)) AllFolders = false;
        OnPropertyChanged(nameof(Summary));
    }

    public FolderSelection ToSelection(string? mailboxId) => new()
    {
        MailboxId = mailboxId,
        AllFolders = AllFolders,
        IncludeSubfolders = IncludeSubfolders,
        SelectedFolders = Roots.SelectMany(r => r.Flatten()).Where(n => n.IsChecked)
            .Select(n => new FolderRef { EntryId = n.Node.EntryId, StoreId = n.Node.StoreId, Path = n.Node.Path }).ToList(),
        ExcludedSpecialFolders = Exclusions.Where(e => e.IsExcluded).Select(e => e.Kind)
            .Concat(Exclusions.Any(e => e.Kind == SpecialFolderKind.SyncIssues && e.IsExcluded)
                ? new[] { SpecialFolderKind.Conflicts, SpecialFolderKind.LocalFailures, SpecialFolderKind.ServerFailures }
                : Array.Empty<SpecialFolderKind>())
            .Distinct().ToList()
    };

    public void ApplySelection(FolderSelection selection)
    {
        _suspendSummary = true;
        IncludeSubfolders = selection.IncludeSubfolders;
        var excluded = (selection.ExcludedSpecialFolders ?? new List<SpecialFolderKind>()).ToHashSet();
        foreach (var e in Exclusions) e.IsExcluded = excluded.Contains(e.Kind);

        var keys = (selection.SelectedFolders ?? new List<FolderRef>()).Select(f => f.StoreId + "|" + f.EntryId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var paths = (selection.SelectedFolders ?? new List<FolderRef>()).Select(f => f.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var n in Roots.SelectMany(r => r.Flatten()))
            n.IsChecked = keys.Contains(n.Node.Key) || paths.Contains(n.Node.Path);

        AllFolders = selection.AllFolders || !Roots.SelectMany(r => r.Flatten()).Any(n => n.IsChecked);
        _suspendSummary = false;
        OnPropertyChanged(nameof(Summary));
    }

    private void SelectOnly(Func<FolderNodeViewModel, bool> predicate)
    {
        _suspendSummary = true;
        foreach (var n in Roots.SelectMany(r => r.Flatten())) n.IsChecked = predicate(n);
        _suspendSummary = false;
        AllFolders = !Roots.SelectMany(r => r.Flatten()).Any(n => n.IsChecked);
        OnPropertyChanged(nameof(Summary));
    }

    [RelayCommand]
    private void SelectInbox() => SelectOnly(n => n.Node.Kind == SpecialFolderKind.Inbox);

    [RelayCommand]
    private void SelectArchive() => SelectOnly(n => n.Node.Kind == SpecialFolderKind.Archive);

    [RelayCommand]
    private void SelectAll()
    {
        SelectOnly(_ => false);
        AllFolders = true;
    }

    partial void OnAllFoldersChanged(bool value)
    {
        if (value && !_suspendSummary)
        {
            _suspendSummary = true;
            foreach (var n in Roots.SelectMany(r => r.Flatten())) n.IsChecked = false;
            _suspendSummary = false;
        }
    }
}
