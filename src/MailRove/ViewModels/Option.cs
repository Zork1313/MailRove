using System.ComponentModel;
using MailRove.Export;
using MailRove.Filtering;
using MailRove.Localization;

namespace MailRove.App.ViewModels;

/// <summary>Voce di un elenco a discesa: valore + chiave di traduzione. L'etichetta si aggiorna al cambio di lingua.</summary>
public sealed class Option<T> : INotifyPropertyChanged
{
    public Option(T value, string labelKey)
    {
        Value = value;
        LabelKey = labelKey;
        Localizer.LanguageChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
    }

    public T Value { get; }
    public string LabelKey { get; }
    public string Label => Localizer.T(LabelKey);

    public event PropertyChangedEventHandler? PropertyChanged;

    public override string ToString() => Label;
}

public static class Options
{
    public static IReadOnlyList<Option<TextMatchMode>> MatchModes { get; } =
        Enum.GetValues<TextMatchMode>().Select(m => new Option<TextMatchMode>(m, "Filter.Mode." + m)).ToArray();

    public static IReadOnlyList<Option<LogicalOperator>> Operators { get; } = new[]
    {
        new Option<LogicalOperator>(LogicalOperator.And, "Filter.Operator.And"),
        new Option<LogicalOperator>(LogicalOperator.Or, "Filter.Operator.Or"),
    };

    public static IReadOnlyList<Option<DateRangeKind>> DateRanges { get; } =
        Enum.GetValues<DateRangeKind>().Select(k => new Option<DateRangeKind>(k, "Filter.Date." + k)).ToArray();

    public static IReadOnlyList<Option<ExportFormat>> ExportFormats { get; } =
        Enum.GetValues<ExportFormat>().Select(f => new Option<ExportFormat>(f, "Export.Format." + f)).ToArray();

    public static IReadOnlyList<Option<char>> CsvSeparators { get; } = new[]
    {
        new Option<char>(';', "Export.Separator.Semicolon"),
        new Option<char>(',', "Export.Separator.Comma"),
        new Option<char>('\t', "Export.Separator.Tab"),
        new Option<char>('|', "Export.Separator.Pipe"),
    };

    /// <summary>Lingue dell'interfaccia: "auto" segue la lingua di Windows.</summary>
    public static IReadOnlyList<LanguageOption> Languages { get; } =
        new[] { new LanguageOption(Localizer.AutomaticLanguage, null) }
            .Concat(Localizer.Languages.Select(l => new LanguageOption(l.Code, l.NativeName)))
            .ToArray();
}

/// <summary>Voce del selettore lingua: le lingue sono mostrate nel proprio nome nativo.</summary>
public sealed class LanguageOption : INotifyPropertyChanged
{
    private readonly string? _nativeName;

    public LanguageOption(string code, string? nativeName)
    {
        Code = code;
        _nativeName = nativeName;
        Localizer.LanguageChanged += (_, _) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Label)));
    }

    public string Code { get; }
    public string Label => _nativeName ?? Localizer.T("Settings.Language.Automatic");

    public event PropertyChangedEventHandler? PropertyChanged;

    public override string ToString() => Label;
}
