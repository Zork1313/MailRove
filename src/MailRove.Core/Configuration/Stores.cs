using System.Text.Json;
using MailRove.Filtering;
using MailRove.Infrastructure;

namespace MailRove.Configuration;

public interface ISettingsService
{
    AppSettings Current { get; }
    void Save();
}

public sealed class SettingsService : ISettingsService
{
    private readonly JsonFileStore<AppSettings> _store;

    public SettingsService(string path, IAppLogger logger)
    {
        _store = new JsonFileStore<AppSettings>(path, logger);
        Current = _store.Load();
    }

    public AppSettings Current { get; }

    public void Save() => _store.Save(Current);
}

public interface IPresetService
{
    IReadOnlyList<SearchPreset> Load();
    void Save(IEnumerable<SearchPreset> presets);
    IReadOnlyList<SearchPreset> Import(string path);
    void Export(string path, IEnumerable<SearchPreset> presets);
}

public sealed class PresetService : IPresetService
{
    private readonly JsonFileStore<PresetFile> _store;

    public PresetService(string path, IAppLogger logger) => _store = new JsonFileStore<PresetFile>(path, logger);

    public IReadOnlyList<SearchPreset> Load() => _store.Load().Presets.Select(Sanitize).ToList();

    public void Save(IEnumerable<SearchPreset> presets) => _store.Save(new PresetFile { Presets = presets.ToList() });

    /// <summary>Importa preset da file JSON. Gli ID vengono rigenerati per evitare collisioni.</summary>
    public IReadOnlyList<SearchPreset> Import(string path)
    {
        PresetFile? file;
        try
        {
            var json = File.ReadAllText(path);
            using (var doc = JsonDocument.Parse(json, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip }))
            {
                if (doc.RootElement.ValueKind == JsonValueKind.Array)
                {
                    var list = JsonSerializer.Deserialize<List<SearchPreset>>(json, JsonDefaults.Options) ?? new();
                    file = new PresetFile { Presets = list };
                }
                else
                {
                    file = JsonSerializer.Deserialize<PresetFile>(json, JsonDefaults.Options);
                }
            }
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(Localization.Localizer.T("Presets.Error.InvalidJson"), ex);
        }

        if (file?.Presets is null || file.Presets.Count == 0)
            throw new InvalidDataException(Localization.Localizer.T("Presets.Error.Empty"));

        var result = new List<SearchPreset>();
        foreach (var p in file.Presets)
        {
            if (p is null) continue;
            var preset = Sanitize(p);
            preset.Id = Guid.NewGuid();
            // Valida i filtri: un preset con regex o domini non validi viene rifiutato.
            try
            {
                MailFilter.Compile(preset.Criteria, DateTime.Now);
            }
            catch (FilterValidationException ex)
            {
                throw new InvalidDataException(Localization.Localizer.T("Presets.Error.InvalidFilters", preset.Name, ex.Message), ex);
            }
            result.Add(preset);
        }
        return result;
    }

    public void Export(string path, IEnumerable<SearchPreset> presets)
    {
        var json = JsonSerializer.Serialize(new PresetFile { Presets = presets.ToList() }, JsonDefaults.Options);
        File.WriteAllText(path, json);
    }

    private static SearchPreset Sanitize(SearchPreset p)
    {
        p.Name = string.IsNullOrWhiteSpace(p.Name) ? Localization.Localizer.T("Presets.Unnamed") : p.Name.Trim();
        p.Criteria ??= new SearchCriteria();
        p.Criteria.Sender ??= new SenderFilter();
        p.Criteria.Sender.Include ??= new();
        p.Criteria.Sender.Exclude ??= new();
        p.Criteria.Subject ??= new TextFilterGroup();
        p.Criteria.Subject.Conditions ??= new();
        p.Criteria.Body ??= new TextFilterGroup();
        p.Criteria.Body.Conditions ??= new();
        p.Criteria.Date ??= new DateFilter();
        p.Criteria.Folders ??= new FolderSelection();
        p.Criteria.Folders.SelectedFolders ??= new();
        p.Criteria.Folders.ExcludedSpecialFolders ??= new();
        return p;
    }
}
