namespace MailRove.Export;

/// <summary>
/// Protezione dalla "formula injection" (CSV/Excel injection): i valori provenienti dalle email che iniziano con
/// caratteri interpretati come formula vengono neutralizzati.
/// </summary>
public static class FormulaGuard
{
    private static readonly char[] DangerousLeadingChars = { '=', '+', '-', '@', '\t', '\r', '\n', '＝', '＋', '－', '＠' };

    public static bool IsDangerous(string? value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        // Excel ignora gli spazi iniziali prima di valutare una formula.
        var trimmed = value.TrimStart(' ');
        return trimmed.Length > 0 && Array.IndexOf(DangerousLeadingChars, trimmed[0]) >= 0;
    }

    /// <summary>Per i CSV: antepone un apice singolo, che forza l'interpretazione come testo.</summary>
    public static string NeutralizeForCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return value ?? string.Empty;
        return IsDangerous(value) ? "'" + value : value;
    }
}
