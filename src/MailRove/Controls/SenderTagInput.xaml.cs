using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MailRove.Filtering;

namespace MailRove.App.Controls;

/// <summary>
/// Inserimento di domini/indirizzi come tag rimovibili. Accetta valori separati da virgola, punto e virgola,
/// spazi o ritorni a capo (anche incollati) e li normalizza (minuscolo, senza "@" iniziale).
/// </summary>
public partial class SenderTagInput : UserControl
{
    public static readonly DependencyProperty TagsProperty = DependencyProperty.Register(
        nameof(Tags), typeof(ObservableCollection<string>), typeof(SenderTagInput));

    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(
        nameof(Placeholder), typeof(string), typeof(SenderTagInput), new PropertyMetadata("Dominio o indirizzo, poi Invio"));

    public SenderTagInput()
    {
        InitializeComponent();
        DataObject.AddPastingHandler(Input, OnPaste);
    }

    public ObservableCollection<string>? Tags
    {
        get => (ObservableCollection<string>?)GetValue(TagsProperty);
        set => SetValue(TagsProperty, value);
    }

    public string Placeholder
    {
        get => (string)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }

    private void Commit(string? text)
    {
        if (Tags is null) return;
        var (valid, invalid) = SenderTokenParser.ParseMany(text);
        foreach (var v in valid)
            if (!Tags.Contains(v, StringComparer.OrdinalIgnoreCase)) Tags.Add(v);

        if (invalid.Count > 0)
        {
            Input.Text = string.Join(" ", invalid);
            Input.CaretIndex = Input.Text.Length;
            ErrorText.Text = MailRove.Localization.Localizer.T("Tags.Invalid", string.Join(", ", invalid));
            ErrorPanel.Visibility = Visibility.Visible;
        }
        else
        {
            Input.Text = string.Empty;
            ErrorPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Enter or Key.Tab && !string.IsNullOrWhiteSpace(Input.Text))
        {
            Commit(Input.Text);
            e.Handled = e.Key == Key.Enter;
        }
        else if (e.Key == Key.Back && Input.Text.Length == 0 && Tags is { Count: > 0 })
        {
            Tags.RemoveAt(Tags.Count - 1);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            Input.Text = string.Empty;
            ErrorPanel.Visibility = Visibility.Collapsed;
        }
    }

    private void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (e.Text is "," or ";" or " ")
        {
            if (!string.IsNullOrWhiteSpace(Input.Text)) Commit(Input.Text);
            e.Handled = true;
        }
    }

    private void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetData(DataFormats.UnicodeText) is not string pasted) return;
        if (SenderTokenParser.Split(pasted).Count <= 1 && !pasted.Contains('\n')) return; // incolla normale
        e.CancelCommand();
        Commit(Input.Text + " " + pasted);
    }

    private void OnLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!string.IsNullOrWhiteSpace(Input.Text)) Commit(Input.Text);
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string value }) Tags?.Remove(value);
    }
}
