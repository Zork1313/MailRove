using System.Runtime.InteropServices;
using System.Windows;
using MailRove.App.ViewModels;
using MailRove.App.Views;
using MailRove.Configuration;
using MailRove.Localization;
using Microsoft.Win32;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace MailRove.App.Services;

public interface IDialogService
{
    Task ShowInfoAsync(string title, string message);
    Task ShowErrorAsync(string title, string message);
    Task<bool> ConfirmAsync(string title, string message, string? confirmText = null);
    string? Prompt(string title, string message, string? initialValue = null, string? placeholder = null);
    string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null);
    string? OpenFile(string title, string filter);
    bool ShowExportDialog(ExportDialogViewModel viewModel);
}

public sealed class DialogService : IDialogService
{
    private static Window? Owner => Application.Current?.MainWindow;

    private static MessageBox Create(string title, string message) => new()
    {
        Title = title,
        Content = new System.Windows.Controls.TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 520
        },
        Owner = Owner,
        WindowStartupLocation = WindowStartupLocation.CenterOwner
    };

    public async Task ShowInfoAsync(string title, string message)
    {
        var box = Create(title, message);
        box.CloseButtonText = Localizer.T("Common.Ok");
        await box.ShowDialogAsync();
    }

    public async Task ShowErrorAsync(string title, string message)
    {
        var box = Create(title, message);
        box.CloseButtonText = Localizer.T("Common.Close");
        await box.ShowDialogAsync();
    }

    public async Task<bool> ConfirmAsync(string title, string message, string? confirmText = null)
    {
        var box = Create(title, message);
        box.PrimaryButtonText = confirmText ?? Localizer.T("Common.Confirm");
        box.CloseButtonText = Localizer.T("Common.Cancel");
        box.PrimaryButtonAppearance = ControlAppearance.Primary;
        return await box.ShowDialogAsync() == MessageBoxResult.Primary;
    }

    public string? Prompt(string title, string message, string? initialValue = null, string? placeholder = null)
    {
        var dialog = new InputDialog(title, message, initialValue, placeholder) { Owner = Owner };
        return dialog.ShowDialog() == true ? dialog.Value : null;
    }

    public string? SaveFile(string title, string filter, string defaultFileName, string? initialDirectory = null)
    {
        var dlg = new SaveFileDialog
        {
            Title = title,
            Filter = filter,
            FileName = defaultFileName,
            AddExtension = true,
            OverwritePrompt = true
        };
        if (!string.IsNullOrEmpty(initialDirectory) && Directory.Exists(initialDirectory)) dlg.InitialDirectory = initialDirectory;
        return dlg.ShowDialog(Owner) == true ? dlg.FileName : null;
    }

    public string? OpenFile(string title, string filter)
    {
        var dlg = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        return dlg.ShowDialog(Owner) == true ? dlg.FileName : null;
    }

    public bool ShowExportDialog(ExportDialogViewModel viewModel)
    {
        var dialog = new ExportDialog { DataContext = viewModel, Owner = Owner };
        return dialog.ShowDialog() == true;
    }
}

public interface IClipboardService
{
    bool SetText(string text);
}

public sealed class ClipboardService : IClipboardService
{
    public bool SetText(string text)
    {
        // Gli appunti possono essere temporaneamente bloccati da altri processi: alcuni tentativi brevi.
        for (int i = 0; i < 5; i++)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(60);
            }
        }
        return false;
    }
}

public interface IThemeService
{
    void Apply(AppTheme theme);
}

public sealed class ThemeService : IThemeService
{
    /// <summary>Colore d'accento dell'applicazione (blu Fluent), indipendente dall'accento di Windows.</summary>
    public static readonly System.Windows.Media.Color Accent = System.Windows.Media.Color.FromRgb(0x0F, 0x6C, 0xBD);

    private bool _watching;
    private bool _subscribed;

    public void Apply(AppTheme theme)
    {
        if (!_subscribed)
        {
            // Dopo ogni cambio di tema (anche automatico, con "Tema di sistema") si riapplica l'accento dell'app.
            ApplicationThemeManager.Changed += (current, _) => ApplyAccent(current);
            _subscribed = true;
        }

        var window = Application.Current?.MainWindow;
        ApplicationTheme target = theme switch
        {
            AppTheme.Light => ApplicationTheme.Light,
            AppTheme.Dark => ApplicationTheme.Dark,
            _ => ApplicationThemeManager.GetSystemTheme() == SystemTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light
        };
        // L'accento va impostato prima di caricare il nuovo tema: alcuni pennelli del tema vengono calcolati al caricamento.
        ApplyAccent(target);

        if (theme == AppTheme.System)
        {
            ApplicationThemeManager.ApplySystemTheme(false);
            if (window is not null && !_watching)
            {
                SystemThemeWatcher.Watch(window, WindowBackdropType.Mica, false);
                _watching = true;
            }
        }
        else
        {
            if (window is not null && _watching)
            {
                SystemThemeWatcher.UnWatch(window);
                _watching = false;
            }
            ApplicationThemeManager.Apply(target, WindowBackdropType.Mica, false);
        }
        ApplyAccent(target);
        // WPF UI completa la sostituzione dei dizionari del tema in modo asincrono: si riapplica l'accento
        // anche al termine, altrimenti alcuni controlli (es. pulsanti primari) mantengono il colore del tema precedente.
        Application.Current?.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,
            () => ApplyAccent(target));
    }

    private static void ApplyAccent(ApplicationTheme theme) =>
        ApplicationAccentColorManager.Apply(Accent, theme == ApplicationTheme.Light ? ApplicationTheme.Light : ApplicationTheme.Dark);
}
