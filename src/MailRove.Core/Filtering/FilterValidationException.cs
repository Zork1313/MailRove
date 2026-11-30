namespace MailRove.Filtering;

/// <summary>Filter configuration error, shown to the user before the search starts.</summary>
public sealed class FilterValidationException : Exception
{
    public FilterValidationException(string message) : base(message) { }
    public FilterValidationException(string message, Exception inner) : base(message, inner) { }
}
