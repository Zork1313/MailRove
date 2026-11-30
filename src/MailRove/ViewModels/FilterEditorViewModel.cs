using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MailRove.Filtering;
using MailRove.Localization;

namespace MailRove.App.ViewModels;

public partial class ConditionViewModel : ObservableObject
{
    [ObservableProperty] private TextMatchMode _mode = TextMatchMode.Contains;
    [ObservableProperty] private string _value = string.Empty;

    public IReadOnlyList<Option<TextMatchMode>> Modes => Options.MatchModes;
}

/// <summary>Gruppo di condizioni su oggetto o corpo.</summary>
public partial class ConditionGroupViewModel : ObservableObject
{
    public ConditionGroupViewModel(string titleKey, string placeholderKey)
    {
        _titleKey = titleKey;
        _placeholderKey = placeholderKey;
        Localizer.LanguageChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Placeholder));
        };
        Conditions.CollectionChanged += (_, e) =>
        {
            foreach (ConditionViewModel c in e.NewItems ?? Array.Empty<ConditionViewModel>())
                c.PropertyChanged += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
            Changed?.Invoke(this, EventArgs.Empty);
        };
        Conditions.Add(new ConditionViewModel());
    }

    /// <summary>Notifica qualsiasi modifica alle condizioni (per il riepilogo dei filtri).</summary>
    public event EventHandler? Changed;

    partial void OnOperatorChanged(LogicalOperator value) => Changed?.Invoke(this, EventArgs.Empty);

    private readonly string _titleKey;
    private readonly string _placeholderKey;
    public string Title => Localizer.T(_titleKey);
    public string Placeholder => Localizer.T(_placeholderKey);
    public ObservableCollection<ConditionViewModel> Conditions { get; } = new();
    public IReadOnlyList<Option<LogicalOperator>> Operators => Options.Operators;

    [ObservableProperty] private LogicalOperator _operator = LogicalOperator.And;

    public int ActiveCount => Conditions.Count(c => !string.IsNullOrEmpty(c.Value));

    [RelayCommand]
    private void Add() => Conditions.Add(new ConditionViewModel());

    [RelayCommand]
    private void Remove(ConditionViewModel? condition)
    {
        if (condition is null) return;
        Conditions.Remove(condition);
        if (Conditions.Count == 0) Conditions.Add(new ConditionViewModel());
    }

    public void Clear()
    {
        Conditions.Clear();
        Conditions.Add(new ConditionViewModel());
        Operator = LogicalOperator.And;
    }

    public TextFilterGroup ToModel() => new()
    {
        Operator = Operator,
        Conditions = Conditions.Where(c => !string.IsNullOrEmpty(c.Value))
            .Select(c => new TextCondition(c.Mode, c.Value)).ToList()
    };

    public void Apply(TextFilterGroup? group)
    {
        Conditions.Clear();
        Operator = group?.Operator ?? LogicalOperator.And;
        foreach (var c in group?.Conditions ?? new List<TextCondition>())
            Conditions.Add(new ConditionViewModel { Mode = c.Mode, Value = c.Value ?? string.Empty });
        if (Conditions.Count == 0) Conditions.Add(new ConditionViewModel());
    }
}

/// <summary>Pannello filtri: mittenti, oggetto, corpo, periodo e opzioni avanzate.</summary>
public partial class FilterEditorViewModel : ObservableObject
{
    public FilterEditorViewModel()
    {
        void Refresh() => OnPropertyChanged(nameof(Summary));
        IncludeSenders.CollectionChanged += (_, _) => Refresh();
        ExcludeSenders.CollectionChanged += (_, _) => Refresh();
        Subject.Changed += (_, _) => Refresh();
        Body.Changed += (_, _) => Refresh();
        Localizer.LanguageChanged += (_, _) => Refresh();
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(DateKind) or nameof(IncludeSubdomains) or nameof(CustomFrom) or nameof(CustomTo)) Refresh();
        };
    }

    /// <summary>Riepilogo dei filtri attivi, mostrato nell'intestazione del pannello filtri.</summary>
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (IncludeSenders.Count > 0)
                parts.Add(IncludeSenders.Count == 1 ? IncludeSenders[0] : Localizer.T("Filter.Summary.Senders", IncludeSenders.Count));
            if (ExcludeSenders.Count > 0) parts.Add(Localizer.T("Filter.Summary.Excluded", ExcludeSenders.Count));
            if (Subject.ActiveCount > 0) parts.Add(Localizer.T("Filter.Summary.SubjectConditions", Subject.ActiveCount));
            if (Body.ActiveCount > 0) parts.Add(Localizer.T("Filter.Summary.BodyConditions", Body.ActiveCount));
            parts.Add(DateKind == DateRangeKind.Custom
                ? $"{CustomFrom:dd/MM/yyyy} – {CustomTo:dd/MM/yyyy}"
                : Options.DateRanges.First(d => d.Value == DateKind).Label);
            if (IncludeSenders.Count == 0 && ExcludeSenders.Count == 0) parts.Insert(0, Localizer.T("Filter.Summary.AllSenders"));
            return string.Join("  ·  ", parts);
        }
    }

    public ObservableCollection<string> IncludeSenders { get; } = new();
    public ObservableCollection<string> ExcludeSenders { get; } = new();
    public ConditionGroupViewModel Subject { get; } = new("Filter.Subject", "Filter.Subject.Placeholder");
    public ConditionGroupViewModel Body { get; } = new("Filter.Body", "Filter.Body.Placeholder");
    public IReadOnlyList<Option<DateRangeKind>> DateRanges => Options.DateRanges;

    [ObservableProperty] private bool _includeSubdomains;
    [ObservableProperty] private bool _deduplicateByMessageId = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomDate))]
    private DateRangeKind _dateKind = DateRangeKind.All;

    [ObservableProperty] private DateTime? _customFrom = DateTime.Today.AddMonths(-1);
    [ObservableProperty] private DateTime? _customTo = DateTime.Today;

    public bool IsCustomDate => DateKind == DateRangeKind.Custom;

    [RelayCommand]
    public void Clear()
    {
        IncludeSenders.Clear();
        ExcludeSenders.Clear();
        IncludeSubdomains = false;
        Subject.Clear();
        Body.Clear();
        DateKind = DateRangeKind.All;
        DeduplicateByMessageId = true;
    }

    public SearchCriteria ToCriteria(FolderSelection folders) => new()
    {
        Sender = new SenderFilter
        {
            Include = IncludeSenders.ToList(),
            Exclude = ExcludeSenders.ToList(),
            IncludeSubdomains = IncludeSubdomains
        },
        Subject = Subject.ToModel(),
        Body = Body.ToModel(),
        Date = new DateFilter
        {
            Kind = DateKind,
            From = DateKind == DateRangeKind.Custom ? CustomFrom : null,
            To = DateKind == DateRangeKind.Custom ? CustomTo : null
        },
        Folders = folders,
        DeduplicateByMessageId = DeduplicateByMessageId
    };

    public void Apply(SearchCriteria criteria)
    {
        IncludeSenders.Clear();
        foreach (var s in criteria.Sender?.Include ?? new List<string>()) IncludeSenders.Add(s);
        ExcludeSenders.Clear();
        foreach (var s in criteria.Sender?.Exclude ?? new List<string>()) ExcludeSenders.Add(s);
        IncludeSubdomains = criteria.Sender?.IncludeSubdomains ?? false;
        Subject.Apply(criteria.Subject);
        Body.Apply(criteria.Body);
        DateKind = criteria.Date?.Kind ?? DateRangeKind.All;
        if (criteria.Date?.From is { } from) CustomFrom = from;
        if (criteria.Date?.To is { } to) CustomTo = to;
        DeduplicateByMessageId = criteria.DeduplicateByMessageId;
    }
}
