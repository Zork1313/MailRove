namespace MailRove.Filtering;

public enum SenderTokenKind { Domain, Address }

public readonly record struct SenderToken(SenderTokenKind Kind, string Value);

/// <summary>Parses user input containing domains/addresses separated by commas, semicolons or line breaks.</summary>
public static class SenderTokenParser
{
    private static readonly char[] Separators = { ',', ';', '\r', '\n', '\t', ' ' };

    public static IReadOnlyList<string> Split(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? Array.Empty<string>()
            : text.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Normalizes a single token. A token containing a non-leading "@" is treated as an address.</summary>
    public static SenderToken? Parse(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var t = token.Trim();
        var at = t.IndexOf('@');
        if (at > 0)
        {
            var address = SmtpAddress.Normalize(t);
            return address.Length == 0 ? null : new SenderToken(SenderTokenKind.Address, address);
        }
        var domain = SmtpAddress.NormalizeDomain(t);
        // A domain entered by the user must contain at least one dot (rejects tokens such as "Mario").
        return domain.Length == 0 || !domain.Contains('.') ? null : new SenderToken(SenderTokenKind.Domain, domain);
    }

    /// <summary>Parses text with several values; returns the valid tokens (without duplicates) and the invalid ones.</summary>
    public static (IReadOnlyList<string> Valid, IReadOnlyList<string> Invalid) ParseMany(string? text)
    {
        var valid = new List<string>();
        var invalid = new List<string>();
        foreach (var raw in Split(text))
        {
            var parsed = Parse(raw);
            if (parsed is null) invalid.Add(raw);
            else if (!valid.Contains(parsed.Value.Value, StringComparer.OrdinalIgnoreCase)) valid.Add(parsed.Value.Value);
        }
        return (valid, invalid);
    }
}
