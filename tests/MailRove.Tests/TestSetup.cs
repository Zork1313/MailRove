using System.Runtime.CompilerServices;
using MailRove.Localization;

namespace MailRove.Tests;

internal static class TestSetup
{
    /// <summary>
    /// The assertions on exported headers and messages use the Italian strings: the UI language is fixed to Italian
    /// for the whole test run (tests that check other languages use <see cref="Localizer.Get"/> without changing it).
    /// </summary>
    [ModuleInitializer]
    internal static void Initialize() => Localizer.SetLanguage("it");
}
