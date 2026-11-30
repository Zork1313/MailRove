namespace MailRove.Filtering;

public enum SenderTokenKind { Domain, Address }

public readonly record struct SenderToken(SenderTokenKind Kind, string Value);

/// <summary>Analizza l'input dell'utente per domini/indirizzi separati da virgole, punti e virgola o ritorni a capo.</summary>
public static class SenderTokenParser
{
    private static readonly char[] Separators = { ',', ';', '\r', '\n', '\t', ' ' };

    public static IReadOnlyList<string> Split(string? text) =>
        string.IsNullOrWhiteSpace(text)
            ? Array.Empty<string>()
            : text.Split(Separators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Normalizza un singolo token. Un token che contiene un "@" non iniziale è trattato come indirizzo.</summary>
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
        // Un dominio inserito dall'utente deve contenere almeno un punto (evita token come "Mario").
        return domain.Length == 0 || !domain.Contains('.') ? null : new SenderToken(SenderTokenKind.Domain, domain);
    }

    /// <summary>Analizza un testo con più valori; restituisce i token validi (senza duplicati) e quelli non validi.</summary>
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
