using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MailRove.Configuration;
using MailRove.Export;
using MailRove.Localization;

namespace MailRove.App.ViewModels;

public partial class ExportColumnOption : ObservableObject
{
    public ExportColumnOption(ExportColumn column, bool selected)
    {
        Column = column;
        Label = column == ExportColumn.Body ? Localizer.T("ExportDialog.BodyColumn") : ExportColumns.Header(column);
        _isSelected = selected;
    }

    public ExportColumn Column { get; }
    public string Label { get; }
    [ObservableProperty] private bool _isSelected;
}

public partial class ExportDialogViewModel : ObservableObject
{
    public ExportDialogViewModel(ExportSettings settings, int visibleCount, int selectedCount)
    {
        VisibleCount = visibleCount;
        SelectedCount = selectedCount;
        _format = settings.Format;
        _scope = selectedCount > 0 && settings.Scope == ExportScope.Selected ? ExportScope.Selected : ExportScope.All;
        _csvSeparator = settings.CsvSeparator;
        _csvIncludeBom = settings.CsvIncludeBom;
        _protectFormulas = settings.ProtectAgainstFormulaInjection;
        var selected = settings.Columns.Count > 0 ? settings.Columns.ToHashSet() : ExportColumns.All.ToHashSet();
        foreach (var c in ExportColumns.All)
        {
            var option = new ExportColumnOption(c, selected.Contains(c));
            option.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CanConfirm));
            Columns.Add(option);
        }
    }

    public int VisibleCount { get; }
    public int SelectedCount { get; }
    public bool HasSelection => SelectedCount > 0;
    public string AllLabel => Localizer.T("ExportDialog.ScopeAll", VisibleCount);
    public string SelectedLabel => Localizer.T("ExportDialog.ScopeSelected", SelectedCount);

    public IReadOnlyList<Option<ExportFormat>> Formats => Options.ExportFormats;
    public IReadOnlyList<Option<char>> Separators => Options.CsvSeparators;
    public ObservableCollection<ExportColumnOption> Columns { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCsv), nameof(SupportsFormulaProtection))]
    private ExportFormat _format;

    [ObservableProperty] private ExportScope _scope;
    [ObservableProperty] private char _csvSeparator;
    [ObservableProperty] private bool _csvIncludeBom;
    [ObservableProperty] private bool _protectFormulas;

    public bool IsCsv => Format == ExportFormat.Csv;
    public bool SupportsFormulaProtection => Format is ExportFormat.Csv or ExportFormat.Xlsx;
    public bool CanConfirm => Columns.Any(c => c.IsSelected);

    public ExportOptions ToOptions() => new()
    {
        Format = Format,
        Columns = Columns.Where(c => c.IsSelected).Select(c => c.Column).ToList(),
        Csv = new CsvOptions { Separator = CsvSeparator, IncludeBom = CsvIncludeBom },
        ProtectAgainstFormulaInjection = ProtectFormulas
    };

    public void SaveTo(ExportSettings settings)
    {
        settings.Format = Format;
        settings.Scope = Scope;
        settings.Columns = Columns.Where(c => c.IsSelected).Select(c => c.Column).ToList();
        settings.CsvSeparator = CsvSeparator;
        settings.CsvIncludeBom = CsvIncludeBom;
        settings.ProtectAgainstFormulaInjection = ProtectFormulas;
    }
}
