using System.Diagnostics;
using System.Reflection;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MailRove.App.Services;
using MailRove.Configuration;
using MailRove.Infrastructure;

namespace MailRove.App.ViewModels;

public enum AppPage { Search, Presets, Settings, About }

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly IThemeService _theme;
    private readonly IAppLogger _logger;

    public SettingsViewModel(ISettingsService settings, IThemeService theme, IAppLogger logger)
    {
        _settings = settings;
        _theme = theme;
        _logger = logger;
        _selectedTheme = settings.Current.Theme;
        _selectedLanguage = Localization.Localizer.IsSupported(settings.Current.Language)
            ? settings.Current.Language.ToLowerInvariant()
            : Localization.Localizer.AutomaticLanguage;
        _csvSeparator = settings.Current.Export.CsvSeparator;
        _csvIncludeBom = settings.Current.Export.CsvIncludeBom;
        _protectFormulas = settings.Current.Export.ProtectAgainstFormulaInjection;
    }

    public IReadOnlyList<Option<char>> Separators => Options.CsvSeparators;
    public string DataFolder => AppPaths.Root;

    [ObservableProperty] private AppTheme _selectedTheme;
    [ObservableProperty] private string _selectedLanguage;

    public IReadOnlyList<LanguageOption> Languages => Options.Languages;

    partial void OnSelectedLanguageChanged(string value)
    {
        _settings.Current.Language = value;
        Localization.Localizer.SetLanguage(value);
        Save();
    }
    [ObservableProperty] private char _csvSeparator;
    [ObservableProperty] private bool _csvIncludeBom;
    [ObservableProperty] private bool _protectFormulas;

    partial void OnSelectedThemeChanged(AppTheme value)
    {
        _theme.Apply(value);
        _settings.Current.Theme = value;
        Save();
    }

    partial void OnCsvSeparatorChanged(char value) { _settings.Current.Export.CsvSeparator = value; Save(); }
    partial void OnCsvIncludeBomChanged(bool value) { _settings.Current.Export.CsvIncludeBom = value; Save(); }
    partial void OnProtectFormulasChanged(bool value) { _settings.Current.Export.ProtectAgainstFormulaInjection = value; Save(); }

    private void Save()
    {
        try { _settings.Save(); }
        catch (Exception ex) { _logger.Warn("Salvataggio impostazioni non riuscito", ex); }
    }

    [RelayCommand]
    private void OpenDataFolder()
    {
        Directory.CreateDirectory(AppPaths.Root);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.Root}\"") { UseShellExecute = true });
    }
}

public partial class MainViewModel : ObservableObject
{
    public MainViewModel(SearchViewModel search, PresetsViewModel presets, SettingsViewModel settings, ISettingsService settingsService)
    {
        Search = search;
        Presets = presets;
        Settings = settings;
        _sidebarCollapsed = settingsService.Current.SidebarCollapsed;
        presets.PresetApplied += (_, _) => CurrentPage = AppPage.Search;
        SettingsService = settingsService;
    }

    public SearchViewModel Search { get; }
    public PresetsViewModel Presets { get; }
    public SettingsViewModel Settings { get; }
    public ISettingsService SettingsService { get; }

    public string Version => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
    public string RuntimeInfo => $".NET {Environment.Version} · {(Environment.Is64BitProcess ? "x64" : "x86")}";

    [ObservableProperty] private AppPage _currentPage = AppPage.Search;
    [ObservableProperty] private bool _sidebarCollapsed;

    partial void OnSidebarCollapsedChanged(bool value) => SettingsService.Current.SidebarCollapsed = value;

    [RelayCommand]
    private void ToggleSidebar() => SidebarCollapsed = !SidebarCollapsed;
}
