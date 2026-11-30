using System.Windows;
using Wpf.Ui.Controls;

namespace MailRove.App.Views;

public partial class InputDialog : FluentWindow
{
    public InputDialog(string title, string message, string? initialValue, string? placeholder)
    {
        InitializeComponent();
        Title = title;
        DialogTitleBar.Title = title;
        HeadingText.Text = title;
        MessageText.Text = message;
        ValueBox.Text = initialValue ?? string.Empty;
        ValueBox.PlaceholderText = placeholder ?? string.Empty;
        Loaded += (_, _) =>
        {
            ValueBox.Focus();
            ValueBox.SelectAll();
        };
    }

    public string Value => ValueBox.Text.Trim();

    private void OnOk(object sender, RoutedEventArgs e) => DialogResult = true;
}
