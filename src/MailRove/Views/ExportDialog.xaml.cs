using System.Windows;
using Wpf.Ui.Controls;

namespace MailRove.App.Views;

public partial class ExportDialog : FluentWindow
{
    public ExportDialog() => InitializeComponent();

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
