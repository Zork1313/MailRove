using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace MailRove.Localization;

public sealed record LanguageInfo(string Code, string NativeName);

/// <summary>
/// Localized strings for every layer of the application (core, Outlook integration and UI).
/// Strings are stored as embedded JSON files (<c>Localization/Strings/{code}.json</c>), one flat
/// key/value object per language. Missing keys fall back to English, then to the key itself.
/// Only the UI language changes: number and date formats always follow the Windows regional settings.
/// </summary>
public static class Localizer
{
    public const string FallbackLanguage = "en";
    public const string AutomaticLanguage = "auto";

    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static volatile string _current = FallbackLanguage;

    public static IReadOnlyList<LanguageInfo> Languages { get; } = new[]
    {
        new LanguageInfo("en", "English"),
        new LanguageInfo("it", "Italiano"),
        new LanguageInfo("fr", "Français"),
        new LanguageInfo("de", "Deutsch"),
        new LanguageInfo("es", "Español"),
    };

    public static string CurrentLanguage => _current;

    /// <summary>Raised after the UI language has changed.</summary>
    public static event EventHandler? LanguageChanged;

    public static bool IsSupported(string? code) =>
        code is not null && Languages.Any(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>Resolves a language setting ("auto" or a language code) to a supported language code.</summary>
    public static string Resolve(string? setting, CultureInfo? uiCulture = null)
    {
        if (IsSupported(setting)) return setting!.ToLowerInvariant();
        var system = (uiCulture ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName;
        return IsSupported(system) ? system.ToLowerInvariant() : FallbackLanguage;
    }

    public static void SetLanguage(string? setting)
    {
        var code = Resolve(setting);
        if (string.Equals(code, _current, StringComparison.OrdinalIgnoreCase)) return;
        _current = code;
        LanguageChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Returns the string for <paramref name="key"/> in the current language.</summary>
    public static string T(string key) => Get(_current, key);

    /// <summary>Returns the formatted string (composite format, current regional culture).</summary>
    public static string T(string key, params object?[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(_current, key), args);

    public static string Get(string language, string key)
    {
        if (Load(language).TryGetValue(key, out var value)) return value;
        if (Load(FallbackLanguage).TryGetValue(key, out var fallback)) return fallback;
        return key;
    }

    /// <summary>All strings of a language (used by tests to check that translations are complete).</summary>
    public static IReadOnlyDictionary<string, string> GetAll(string language) => Load(language);

    private static IReadOnlyDictionary<string, string> Load(string language) =>
        Cache.GetOrAdd(language, static code =>
        {
            var assembly = typeof(Localizer).Assembly;
            using var stream = assembly.GetManifestResourceStream($"MailRove.Strings.{code.ToLowerInvariant()}.json");
            if (stream is null) return new Dictionary<string, string>();
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream) ?? new Dictionary<string, string>();
        });
}
