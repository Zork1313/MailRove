using System.ComponentModel;
using MailRove.Export;
using MailRove.Filtering;
using MailRove.Localization;

namespace MailRove.App.ViewModels;

/// <summary>Drop-down list item: value + translation key. The label updates when the language changes.</summary>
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

    /// <summary>UI languages: "auto" follows the Windows language.</summary>
    public static IReadOnlyList<LanguageOption> Languages { get; } =
        new[] { new LanguageOption(Localizer.AutomaticLanguage, null) }
            .Concat(Localizer.Languages.Select(l => new LanguageOption(l.Code, l.NativeName)))
            .ToArray();
}

/// <summary>Language selector item: each language is shown by its native name.</summary>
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
