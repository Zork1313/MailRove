namespace MailRove.Filtering;

/// <summary>Errore di configurazione dei filtri, mostrato all'utente prima di avviare la ricerca.</summary>
public sealed class FilterValidationException : Exception
{
    public FilterValidationException(string message) : base(message) { }
    public FilterValidationException(string message, Exception inner) : base(message, inner) { }
}
