namespace MailRove.Filtering;

/// <summary>Versione compilata di <see cref="SenderFilter"/>.</summary>
public sealed class SenderMatcher
{
    private readonly string[] _includeDomains;
    private readonly HashSet<string> _includeAddresses;
    private readonly string[] _excludeDomains;
    private readonly HashSet<string> _excludeAddresses;
    private readonly bool _subdomains;

    private SenderMatcher(IEnumerable<SenderToken> include, IEnumerable<SenderToken> exclude, bool subdomains)
    {
        var inc = include.ToList();
        var exc = exclude.ToList();
        _includeDomains = inc.Where(t => t.Kind == SenderTokenKind.Domain).Select(t => t.Value).Distinct().ToArray();
        _includeAddresses = new HashSet<string>(inc.Where(t => t.Kind == SenderTokenKind.Address).Select(t => t.Value), StringComparer.OrdinalIgnoreCase);
        _excludeDomains = exc.Where(t => t.Kind == SenderTokenKind.Domain).Select(t => t.Value).Distinct().ToArray();
        _excludeAddresses = new HashSet<string>(exc.Where(t => t.Kind == SenderTokenKind.Address).Select(t => t.Value), StringComparer.OrdinalIgnoreCase);
        _subdomains = subdomains;
    }

    public bool HasInclusions => _includeDomains.Length > 0 || _includeAddresses.Count > 0;
    public bool IsEmpty => !HasInclusions && _excludeDomains.Length == 0 && _excludeAddresses.Count == 0;

    public static SenderMatcher Compile(SenderFilter? filter)
    {
        filter ??= new SenderFilter();
        return new SenderMatcher(
            ParseAll(filter.Include, "Filter.Error.InvalidIncludedSender"),
            ParseAll(filter.Exclude, "Filter.Error.InvalidExcludedSender"),
            filter.IncludeSubdomains);
    }

    private static IEnumerable<SenderToken> ParseAll(IEnumerable<string>? values, string errorKey)
    {
        if (values is null) yield break;
        foreach (var v in values)
        {
            if (string.IsNullOrWhiteSpace(v)) continue;
            var token = SenderTokenParser.Parse(v)
                        ?? throw new FilterValidationException(Localization.Localizer.T(errorKey, v));
            yield return token;
        }
    }

    /// <param name="address">Indirizzo SMTP normalizzato (può essere vuoto se non risolvibile).</param>
    /// <param name="domain">Dominio SMTP normalizzato (può essere vuoto).</param>
    public bool Matches(string address, string domain)
    {
        if (_excludeAddresses.Count > 0 && address.Length > 0 && _excludeAddresses.Contains(address)) return false;
        foreach (var d in _excludeDomains)
            if (SmtpAddress.DomainMatches(domain, d, _subdomains)) return false;

        if (!HasInclusions) return true;

        if (address.Length > 0 && _includeAddresses.Contains(address)) return true;
        foreach (var d in _includeDomains)
            if (SmtpAddress.DomainMatches(domain, d, _subdomains)) return true;
        return false;
    }
}
