using System.Windows.Controls;
using System.Windows.Input;
using MailRove.App.ViewModels;

namespace MailRove.App.Views;

public partial class PresetsView : UserControl
{
    public PresetsView() => InitializeComponent();

    private void OnDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is PresetsViewModel vm && vm.ApplyCommand.CanExecute(null)) vm.ApplyCommand.Execute(null);
    }
}
