using System.Globalization;
using System.Windows.Data;
using Wpf.Ui.Controls;

namespace MailRove.App.Controls;

/// <summary>Tag icon: a person for a full address, a globe for a domain.</summary>
public sealed class TagIconConverter : IValueConverter
{
    public static readonly TagIconConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string s && s.Contains('@') ? SymbolRegular.Person16 : SymbolRegular.Globe16;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
