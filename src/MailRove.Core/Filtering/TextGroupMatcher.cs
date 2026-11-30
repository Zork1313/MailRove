using System.Text.RegularExpressions;

namespace MailRove.Filtering;

/// <summary>
/// Versione compilata di un <see cref="TextFilterGroup"/>. Il confronto è case-insensitive.
/// Le espressioni regolari hanno un timeout per proteggere da pattern patologici su contenuti non attendibili.
/// </summary>
public sealed class TextGroupMatcher
{
    public static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    private readonly Func<string, bool>[] _predicates;
    private readonly LogicalOperator _operator;
    private int _regexTimeouts;

    private TextGroupMatcher(Func<string, bool>[] predicates, LogicalOperator op)
    {
        _predicates = predicates;
        _operator = op;
    }

    /// <summary>True se il gruppo non contiene condizioni effettive (tutto corrisponde).</summary>
    public bool IsEmpty => _predicates.Length == 0;

    /// <summary>Numero di valutazioni regex interrotte per timeout (considerate non corrispondenti).</summary>
    public int RegexTimeouts => Volatile.Read(ref _regexTimeouts);

    public static TextGroupMatcher Compile(TextFilterGroup? group, string fieldName)
    {
        if (group is null) return new TextGroupMatcher(Array.Empty<Func<string, bool>>(), LogicalOperator.And);

        var predicates = new List<Func<string, bool>>();
        TextGroupMatcher? self = null;
        foreach (var condition in group.Conditions)
        {
            if (condition is null || string.IsNullOrEmpty(condition.Value)) continue;
            var value = condition.Value;
            switch (condition.Mode)
            {
                case TextMatchMode.Contains:
                    predicates.Add(t => t.Contains(value, StringComparison.OrdinalIgnoreCase));
                    break;
                case TextMatchMode.NotContains:
                    predicates.Add(t => !t.Contains(value, StringComparison.OrdinalIgnoreCase));
                    break;
                case TextMatchMode.Equals:
                    var trimmed = value.Trim();
                    predicates.Add(t => string.Equals(t.Trim(), trimmed, StringComparison.OrdinalIgnoreCase));
                    break;
                case TextMatchMode.StartsWith:
                    predicates.Add(t => t.TrimStart().StartsWith(value, StringComparison.OrdinalIgnoreCase));
                    break;
                case TextMatchMode.EndsWith:
                    predicates.Add(t => t.TrimEnd().EndsWith(value, StringComparison.OrdinalIgnoreCase));
                    break;
                case TextMatchMode.Regex:
                    Regex regex;
                    try
                    {
                        regex = new Regex(value,
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline,
                            RegexTimeout);
                    }
                    catch (ArgumentException ex)
                    {
                        throw new FilterValidationException(Localization.Localizer.T("Filter.Error.InvalidRegex", fieldName, ex.Message), ex);
                    }
                    predicates.Add(t =>
                    {
                        try
                        {
                            return regex.IsMatch(t);
                        }
                        catch (RegexMatchTimeoutException)
                        {
                            if (self is not null) Interlocked.Increment(ref self._regexTimeouts);
                            return false;
                        }
                    });
                    break;
                default:
                    throw new FilterValidationException(Localization.Localizer.T("Filter.Error.UnsupportedCondition", fieldName));
            }
        }

        self = new TextGroupMatcher(predicates.ToArray(), group.Operator);
        return self;
    }

    public bool Matches(string? text)
    {
        if (_predicates.Length == 0) return true;
        var t = text ?? string.Empty;
        if (_operator == LogicalOperator.And)
        {
            foreach (var p in _predicates)
                if (!p(t)) return false;
            return true;
        }
        foreach (var p in _predicates)
            if (p(t)) return true;
        return false;
    }
}
