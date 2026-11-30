using System.ComponentModel;
using System.Windows;
using MailRove.App.ViewModels;
using MailRove.Configuration;
using Wpf.Ui.Controls;

namespace MailRove.App.Views;

public partial class MainWindow : FluentWindow
{
    private readonly MainViewModel _vm;
    private readonly ISettingsService _settings;

    public MainWindow(MainViewModel vm, ISettingsService settings)
    {
        _vm = vm;
        _settings = settings;
        DataContext = vm;
        InitializeComponent();
        UpdateTitle();
        MailRove.Localization.Localizer.LanguageChanged += (_, _) => UpdateTitle();

        RestorePlacement();
        ApplySidebar();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.SidebarCollapsed)) ApplySidebar();
        };
        // Nessuna connessione automatica: Outlook viene contattato solo quando l'utente preme "Connetti".
        if (App.DemoMode) Loaded += async (_, _) => await vm.Search.ConnectAsync();
    }

    private void UpdateTitle() =>
        Title = App.DemoMode ? "MailRove — " + MailRove.Localization.Localizer.T("App.DemoSuffix") : "MailRove";

    private void ApplySidebar()
    {
        bool collapsed = _vm.SidebarCollapsed;
        Sidebar.Width = collapsed ? 64 : 232;
        var visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
        NavLabel1.Visibility = NavLabel2.Visibility = NavLabel3.Visibility = NavLabel4.Visibility = BrandText.Visibility = visibility;
    }

    private void RestorePlacement()
    {
        var p = _settings.Current.Window;
        if (p.Width >= MinWidth && p.Height >= MinHeight)
        {
            Width = p.Width;
            Height = p.Height;
        }
        if (!double.IsNaN(p.Left) && !double.IsNaN(p.Top))
        {
            // Ripristina solo se la posizione è visibile sullo schermo virtuale.
            var visible = p.Left >= SystemParameters.VirtualScreenLeft - 50
                          && p.Top >= SystemParameters.VirtualScreenTop - 50
                          && p.Left + 200 <= SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth
                          && p.Top + 100 <= SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
            if (visible)
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = p.Left;
                Top = p.Top;
            }
        }
        if (p.Maximized) WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        var p = _settings.Current.Window;
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (!bounds.IsEmpty)
        {
            p.Left = bounds.Left;
            p.Top = bounds.Top;
            p.Width = bounds.Width;
            p.Height = bounds.Height;
        }
        p.Maximized = WindowState == WindowState.Maximized;
        SearchPage.SaveLayout(_settings.Current);
        _vm.Search.PersistState();
        base.OnClosing(e);
    }
}
