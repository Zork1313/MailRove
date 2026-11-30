using System.Windows;
using System.Windows.Threading;
using MailRove.App.Services;
using MailRove.App.ViewModels;
using MailRove.App.Views;
using MailRove.Configuration;
using MailRove.Export;
using MailRove.Infrastructure;
using MailRove.Localization;
using MailRove.Outlook;
using MailRove.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MailRove.App;

public partial class App : Application
{
    private ServiceProvider? _services;
    private IAppLogger _logger = NullLogger.Instance;

    /// <summary>Started with "--demo": uses synthetic data instead of Outlook (for UI checks, no mailbox access).</summary>
    public static bool DemoMode { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Format dates and numbers in bindings according to the user's regional settings.
        var language = System.Windows.Markup.XmlLanguage.GetLanguage(System.Globalization.CultureInfo.CurrentCulture.IetfLanguageTag);
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(language));
        FrameworkContentElement.LanguageProperty.OverrideMetadata(typeof(System.Windows.Documents.TextElement), new FrameworkPropertyMetadata(language));
        DemoMode = e.Args.Any(a => string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase));

        _logger = new FileLogger(AppPaths.Logs);
        _logger.Info($"Avvio applicazione{(DemoMode ? " (modalità dati sintetici)" : string.Empty)}");
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _logger.Error("Eccezione di un task non osservata", args.Exception);
            args.SetObserved();
        };

        var services = new ServiceCollection();
        services.AddSingleton(_logger);
        // Synthetic-data mode uses separate settings and presets so the real ones are left untouched.
        var dataRoot = DemoMode ? Path.Combine(AppPaths.Root, "demo") : AppPaths.Root;
        services.AddSingleton<ISettingsService>(sp => new SettingsService(Path.Combine(dataRoot, "settings.json"), sp.GetRequiredService<IAppLogger>()));
        services.AddSingleton<IPresetService>(sp => new PresetService(Path.Combine(dataRoot, "presets.json"), sp.GetRequiredService<IAppLogger>()));
        if (DemoMode) services.AddSingleton<DemoOutlookService>();
        else services.AddSingleton<OutlookService>();
        services.AddSingleton<IOutlookService>(sp => DemoMode ? sp.GetRequiredService<DemoOutlookService>() : sp.GetRequiredService<OutlookService>());
        services.AddSingleton<IBodyProvider>(sp => (IBodyProvider)sp.GetRequiredService<IOutlookService>());
        services.AddSingleton<IExportService, ExportService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IClipboardService, ClipboardService>();
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<SearchViewModel>();
        services.AddSingleton<PresetsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
        _services = services.BuildServiceProvider();

        Localizer.SetLanguage(_services.GetRequiredService<ISettingsService>().Current.Language);
        var window = _services.GetRequiredService<MainWindow>();
        MainWindow = window;
        _services.GetRequiredService<IThemeService>().Apply(_services.GetRequiredService<ISettingsService>().Current.Theme);
        window.Show();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger.Error("Eccezione non gestita nell'interfaccia", e.Exception);
        System.Windows.MessageBox.Show(
            Localizer.T("App.UnexpectedError", e.Exception.Message),
            "MailRove", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _logger.Info("Chiusura applicazione");
        // Release the COM references (Outlook is not closed).
        _services?.Dispose();
        base.OnExit(e);
    }
}
