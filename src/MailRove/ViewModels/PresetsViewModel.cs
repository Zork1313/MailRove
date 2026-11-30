using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MailRove.App.Services;
using MailRove.Configuration;
using MailRove.Filtering;
using MailRove.Infrastructure;
using MailRove.Localization;

namespace MailRove.App.ViewModels;

public sealed class PresetItem : ObservableObject
{
    public PresetItem(SearchPreset preset) => Preset = preset;

    public void RefreshLanguage() => OnPropertyChanged(nameof(Summary));
    public SearchPreset Preset { get; }
    public string Name => Preset.Name;
    public string Modified => Preset.ModifiedAt.ToString("g");

    public string Summary
    {
        get
        {
            var c = Preset.Criteria;
            var parts = new List<string>();
            if (c.Sender.Include.Count > 0) parts.Add(Localizer.T("Presets.Summary.Senders", string.Join(", ", c.Sender.Include.Take(4)) + (c.Sender.Include.Count > 4 ? "…" : "")));
            if (c.Sender.Exclude.Count > 0) parts.Add(Localizer.T("Filter.Summary.Excluded", c.Sender.Exclude.Count));
            if (c.Subject.Conditions.Count > 0) parts.Add(Localizer.T("Filter.Summary.SubjectConditions", c.Subject.Conditions.Count));
            if (c.Body.Conditions.Count > 0) parts.Add(Localizer.T("Filter.Summary.BodyConditions", c.Body.Conditions.Count));
            parts.Add(Options.DateRanges.First(d => d.Value == c.Date.Kind).Label);
            parts.Add(c.Folders.AllFolders ? Localizer.T("Folder.Summary.All") : Localizer.T("Folder.Summary.Count", c.Folders.SelectedFolders.Count));
            return string.Join(" · ", parts);
        }
    }
}

/// <summary>Management of saved filters (presets).</summary>
public partial class PresetsViewModel : ObservableObject
{
    private readonly IPresetService _presets;
    private readonly SearchViewModel _search;
    private readonly IDialogService _dialogs;
    private readonly IAppLogger _logger;

    public PresetsViewModel(IPresetService presets, SearchViewModel search, IDialogService dialogs, IAppLogger logger)
    {
        _presets = presets;
        _search = search;
        _dialogs = dialogs;
        _logger = logger;
        foreach (var p in presets.Load().OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)) Items.Add(new PresetItem(p));
        Localizer.LanguageChanged += (_, _) => { foreach (var i in Items) i.RefreshLanguage(); };
    }

    public event EventHandler? PresetApplied;

    public ObservableCollection<PresetItem> Items { get; } = new();

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(UpdateCommand), nameof(RenameCommand), nameof(DuplicateCommand), nameof(DeleteCommand))]
    private PresetItem? _selected;

    [ObservableProperty] private string? _message;

    private bool HasSelected() => Selected is not null;

    private void Persist()
    {
        try
        {
            _presets.Save(Items.Select(i => i.Preset));
        }
        catch (Exception ex)
        {
            _logger.Error("Salvataggio preset non riuscito", ex);
            Message = Localizer.T("Presets.Error.SaveFailed", ex.Message);
        }
    }

    private void Replace(PresetItem? old, SearchPreset preset)
    {
        var item = new PresetItem(preset);
        if (old is not null)
        {
            var index = Items.IndexOf(old);
            Items[index] = item;
        }
        else
        {
            Items.Add(item);
        }
        Selected = item;
        Persist();
    }

    private static SearchCriteria Clone(SearchCriteria c) =>
        JsonSerializer.Deserialize<SearchCriteria>(JsonSerializer.Serialize(c, JsonDefaults.Options), JsonDefaults.Options)!;

    private string? AskName(string title, string? initial)
    {
        var name = _dialogs.Prompt(title, Localizer.T("Presets.Prompt.Message"), initial, Localizer.T("Presets.Prompt.Placeholder"));
        return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
    }

    [RelayCommand]
    private async Task SaveCurrentAsync()
    {
        var name = AskName(Localizer.T("Presets.SaveCurrent"), null);
        if (name is null) return;
        var criteria = _search.CaptureCriteria();
        try
        {
            MailFilter.Compile(criteria, DateTime.Now);
        }
        catch (FilterValidationException ex)
        {
            await _dialogs.ShowErrorAsync(Localizer.T("Search.InvalidFilters.Title"), ex.Message);
            return;
        }
        Replace(null, new SearchPreset { Name = name, Criteria = criteria });
        Message = Localizer.T("Presets.Message.Saved", name);
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void Apply()
    {
        if (Selected is null) return;
        _search.ApplyCriteria(Clone(Selected.Preset.Criteria));
        Message = Localizer.T("Presets.Message.Applied", Selected.Name);
        PresetApplied?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private async Task UpdateAsync()
    {
        if (Selected is not { } item) return;
        if (!await _dialogs.ConfirmAsync(Localizer.T("Presets.Update.Title"), Localizer.T("Presets.Update.Message", item.Name), Localizer.T("Presets.Update.Confirm")))
            return;
        var p = item.Preset;
        Replace(item, new SearchPreset { Id = p.Id, Name = p.Name, CreatedAt = p.CreatedAt, ModifiedAt = DateTime.Now, Criteria = _search.CaptureCriteria() });
        Message = Localizer.T("Presets.Message.Updated", p.Name);
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void Rename()
    {
        if (Selected is not { } item) return;
        var name = AskName(Localizer.T("Presets.Rename.Title"), item.Name);
        if (name is null) return;
        var p = item.Preset;
        Replace(item, new SearchPreset { Id = p.Id, Name = name, CreatedAt = p.CreatedAt, ModifiedAt = DateTime.Now, Criteria = p.Criteria });
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private void Duplicate()
    {
        if (Selected is not { } item) return;
        Replace(null, new SearchPreset { Name = Localizer.T("Presets.CopySuffix", item.Name), Criteria = Clone(item.Preset.Criteria) });
    }

    [RelayCommand(CanExecute = nameof(HasSelected))]
    private async Task DeleteAsync()
    {
        if (Selected is not { } item) return;
        if (!await _dialogs.ConfirmAsync(Localizer.T("Presets.Delete.Title"), Localizer.T("Presets.Delete.Message", item.Name), Localizer.T("Common.Delete"))) return;
        Items.Remove(item);
        Selected = null;
        Persist();
        Message = Localizer.T("Presets.Message.Deleted", item.Name);
    }

    [RelayCommand]
    private async Task ImportAsync()
    {
        var path = _dialogs.OpenFile(Localizer.T("Presets.Import.Title"), Localizer.T("Presets.FileFilterOpen"));
        if (path is null) return;
        try
        {
            var imported = _presets.Import(path);
            foreach (var p in imported)
            {
                if (Items.Any(i => string.Equals(i.Name, p.Name, StringComparison.CurrentCultureIgnoreCase)))
                    p.Name = Localizer.T("Presets.ImportedSuffix", p.Name);
                Items.Add(new PresetItem(p));
            }
            Persist();
            Message = Localizer.T("Presets.Message.Imported", imported.Count);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Localizer.T("Presets.Import.Failed"), ex.Message);
        }
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (Items.Count == 0)
        {
            await _dialogs.ShowInfoAsync(Localizer.T("Presets.Export.Title"), Localizer.T("Presets.Export.Empty"));
            return;
        }
        var path = _dialogs.SaveFile(Localizer.T("Presets.Export.Title"), Localizer.T("Presets.FileFilterSave"), "mailrove-presets.json");
        if (path is null) return;
        try
        {
            _presets.Export(path, Items.Select(i => i.Preset));
            Message = Localizer.T("Presets.Message.Exported", Items.Count);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _dialogs.ShowErrorAsync(Localizer.T("Export.Failed.Title"), ex.Message);
        }
    }
}
