using System.Globalization;

namespace MailRove.Filtering;

/// <summary>Normalization and validation of SMTP addresses and domains.</summary>
public static class SmtpAddress
{
    private static readonly IdnMapping Idn = new();

    /// <summary>
    /// Normalizes an SMTP address: removes spaces, "SMTP:"/"mailto:" prefixes and angle brackets, and
    /// converts it to lowercase. Returns an empty string if the value is not a valid SMTP address
    /// (for example an internal Exchange address "/o=...").
    /// </summary>
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var s = raw.Trim();

        int lt = s.LastIndexOf('<');
        int gt = s.LastIndexOf('>');
        if (lt >= 0 && gt > lt) s = s.Substring(lt + 1, gt - lt - 1).Trim();

        s = s.Trim('"', '\'', ' ', '\t');
        if (s.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)) s = s[7..];
        else if (s.StartsWith("smtp:", StringComparison.OrdinalIgnoreCase)) s = s[5..];
        s = s.Trim();

        if (IsExchangeLegacyDn(s)) return string.Empty;

        int at = s.LastIndexOf('@');
        if (at <= 0 || at == s.Length - 1) return string.Empty;
        if (s.Any(char.IsWhiteSpace)) return string.Empty;

        var local = s[..at];
        var domain = NormalizeDomain(s[(at + 1)..]);
        if (domain.Length == 0) return string.Empty;
        return local.ToLowerInvariant() + "@" + domain;
    }

    public static bool IsSmtp(string? raw) => Normalize(raw).Length > 0;

    /// <summary>Returns the (lowercase) domain of an address, or an empty string.</summary>
    public static string GetDomain(string? address)
    {
        var n = Normalize(address);
        if (n.Length == 0) return string.Empty;
        return n[(n.LastIndexOf('@') + 1)..];
    }

    /// <summary>True if the value is an internal Exchange address (legacy DN / X.500).</summary>
    public static bool IsExchangeLegacyDn(string? value) =>
        !string.IsNullOrEmpty(value) && value.TrimStart().StartsWith("/o=", StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns the first candidate that is a valid SMTP address, already normalized.</summary>
    public static string SelectBest(params string?[] candidates)
    {
        foreach (var c in candidates)
        {
            var n = Normalize(c);
            if (n.Length > 0) return n;
        }
        return string.Empty;
    }

    /// <summary>
    /// Normalizes a domain: removes a leading "@" and a trailing ".", converts to lowercase and to ASCII form (IDN).
    /// Returns an empty string if it is not valid.
    /// </summary>
    public static string NormalizeDomain(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var d = raw.Trim().TrimStart('@').TrimEnd('.').Trim();
        if (d.Length == 0 || d.Length > 253) return string.Empty;
        if (d.Any(c => char.IsWhiteSpace(c) || c is '@' or '/' or '\\' or ',' or ';' or '<' or '>' or '"')) return string.Empty;
        if (d.StartsWith('.') || d.Contains("..")) return string.Empty;
        try
        {
            d = Idn.GetAscii(d);
        }
        catch (ArgumentException)
        {
            return string.Empty;
        }
        return d.ToLowerInvariant();
    }

    /// <summary>
    /// Checks whether <paramref name="senderDomain"/> matches the filter domain: exact case-insensitive
    /// match or, if requested, a subdomain (e.g. "mail.example.com" for "example.com").
    /// </summary>
    public static bool DomainMatches(string senderDomain, string filterDomain, bool includeSubdomains)
    {
        if (senderDomain.Length == 0 || filterDomain.Length == 0) return false;
        if (string.Equals(senderDomain, filterDomain, StringComparison.OrdinalIgnoreCase)) return true;
        return includeSubdomains
               && senderDomain.Length > filterDomain.Length + 1
               && senderDomain.EndsWith(filterDomain, StringComparison.OrdinalIgnoreCase)
               && senderDomain[senderDomain.Length - filterDomain.Length - 1] == '.';
    }
}
