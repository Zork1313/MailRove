namespace MailRove.Export;

/// <summary>
/// Protection against formula injection (CSV/Excel injection): values coming from emails that start with
/// characters interpreted as a formula are neutralized.
/// </summary>
public static class FormulaGuard
{
    private static readonly char[] DangerousLeadingChars = { '=', '+', '-', '@', '\t', '\r', '\n', '＝', '＋', '－', '＠' };

    public static bool IsDangerous(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        // Excel ignores leading spaces before evaluating a formula.
        var trimmed = value.TrimStart(' ');
        return trimmed.Length > 0 && Array.IndexOf(DangerousLeadingChars, trimmed[0]) >= 0;
    }

    /// <summary>For CSV: prepends a single quote, which forces the value to be read as text.</summary>
    public static string NeutralizeForCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return value ?? string.Empty;
        return IsDangerous(value) ? "'" + value : value;
    }
}
