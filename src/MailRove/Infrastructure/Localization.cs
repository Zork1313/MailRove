using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Markup;
using MailRove.Localization;

namespace MailRove.App.Infrastructure;

/// <summary>Binding source for translated strings; it updates when the language changes.</summary>
public sealed class LocalizationSource : INotifyPropertyChanged
{
    public static LocalizationSource Instance { get; } = new();

    private LocalizationSource() =>
        Localizer.LanguageChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));

    public string this[string key] => Localizer.T(key);

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>
/// Translated text in XAML: <c>Text="{l:Tr Search.Title}"</c>. The value updates when the language changes.
/// </summary>
[MarkupExtensionReturnType(typeof(object))]
public sealed class TrExtension : MarkupExtension
{
    public TrExtension() { }

    public TrExtension(string key) => Key = key;

    [ConstructorArgument("key")]
    public string Key { get; set; } = string.Empty;

    public override object ProvideValue(IServiceProvider serviceProvider) =>
        new Binding($"[{Key}]") { Source = LocalizationSource.Instance, Mode = BindingMode.OneWay }.ProvideValue(serviceProvider);
}

/// <summary>Base class for view models with computed texts: raises change notifications for all properties when the language changes.</summary>
public static class LanguageNotifier
{
    public static void Subscribe(Action refresh) => Localizer.LanguageChanged += (_, _) => refresh();
}
