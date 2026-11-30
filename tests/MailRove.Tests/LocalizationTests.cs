using System.Globalization;
using System.Text.RegularExpressions;
using MailRove.Localization;

namespace MailRove.Tests;

public class LocalizationTests
{
    public static TheoryData<string> Languages()
    {
        var data = new TheoryData<string>();
        foreach (var l in Localizer.Languages) data.Add(l.Code);
        return data;
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Every_language_has_exactly_the_english_keys(string language)
    {
        var english = Localizer.GetAll("en").Keys.ToHashSet();
        var other = Localizer.GetAll(language).Keys.ToHashSet();
        Assert.NotEmpty(english);
        Assert.Empty(english.Except(other));   // traduzioni mancanti
        Assert.Empty(other.Except(english));   // chiavi orfane
    }

    [Theory]
    [MemberData(nameof(Languages))]
    public void Translations_are_not_empty_and_keep_the_same_placeholders(string language)
    {
        var english = Localizer.GetAll("en");
        foreach (var (key, value) in Localizer.GetAll(language))
        {
            Assert.False(string.IsNullOrWhiteSpace(value), $"{language}: {key} is empty");
            Assert.Equal(Placeholders(english[key]), Placeholders(value));
            // Il formato deve essere valido per string.Format.
            var args = Enumerable.Repeat<object?>(1, 8).ToArray();
            _ = string.Format(CultureInfo.InvariantCulture, value, args);
        }
    }

    private static string Placeholders(string s) =>
        string.Join(",", Regex.Matches(s, @"\{(\d+)").Select(m => m.Groups[1].Value).Distinct().OrderBy(x => x));

    [Fact]
    public void Missing_keys_fall_back_to_english_then_to_the_key() =>
        Assert.Equal("Does.Not.Exist", Localizer.Get("de", "Does.Not.Exist"));

    [Theory]
    [InlineData("auto", "it-IT", "it")]
    [InlineData("auto", "pt-BR", "en")]
    [InlineData("auto", "de-CH", "de")]
    [InlineData("FR", "en-US", "fr")]
    [InlineData("xx", "es-ES", "es")]
    [InlineData(null, "en-GB", "en")]
    public void Language_setting_is_resolved(string? setting, string culture, string expected) =>
        Assert.Equal(expected, Localizer.Resolve(setting, CultureInfo.GetCultureInfo(culture)));

    [Fact]
    public void Five_languages_are_available() =>
        Assert.Equal(new[] { "en", "it", "fr", "de", "es" }, Localizer.Languages.Select(l => l.Code));

    [Fact]
    public void Strings_are_actually_translated()
    {
        Assert.Equal("Search emails", Localizer.Get("en", "Search.Run"));
        Assert.Equal("Cerca email", Localizer.Get("it", "Search.Run"));
        Assert.Equal("Rechercher", Localizer.Get("fr", "Search.Run"));
        Assert.Equal("E-Mails suchen", Localizer.Get("de", "Search.Run"));
        Assert.Equal("Buscar correos", Localizer.Get("es", "Search.Run"));
    }
}
