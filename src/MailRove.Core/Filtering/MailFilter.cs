namespace MailRove.Filtering;

/// <summary>
/// Filter compiled from <see cref="SearchCriteria"/>. The groups (sender, subject, body, date)
/// are combined with AND. Compile it before searching to validate regexes and domains.
/// </summary>
public sealed class MailFilter
{
    private MailFilter(SenderMatcher sender, TextGroupMatcher subject, TextGroupMatcher body, DateRange range)
    {
        Sender = sender;
        Subject = subject;
        Body = body;
        Range = range;
    }

    public SenderMatcher Sender { get; }
    public TextGroupMatcher Subject { get; }
    public TextGroupMatcher Body { get; }
    public DateRange Range { get; }

    /// <summary>True if the email body must be read to evaluate the filter.</summary>
    public bool RequiresBody => !Body.IsEmpty;

    public int RegexTimeouts => Subject.RegexTimeouts + Body.RegexTimeouts;

    public static MailFilter Compile(SearchCriteria criteria, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        return new MailFilter(
            SenderMatcher.Compile(criteria.Sender),
            TextGroupMatcher.Compile(criteria.Subject, Localization.Localizer.T("Filter.Field.Subject")),
            TextGroupMatcher.Compile(criteria.Body, Localization.Localizer.T("Filter.Field.Body")),
            DateRangeResolver.Resolve(criteria.Date ?? new DateFilter(), now));
    }

    public bool MatchesDate(DateTime received) => Range.Contains(received);
    public bool MatchesSender(string address, string domain) => Sender.Matches(address, domain);
    public bool MatchesSubject(string? subject) => Subject.Matches(subject);
    public bool MatchesBody(string? body) => Body.Matches(body);

    /// <summary>Full evaluation (used by tests and when all data is already available).</summary>
    public bool Matches(DateTime received, string address, string domain, string? subject, string? body) =>
        MatchesDate(received) && MatchesSender(address, domain) && MatchesSubject(subject) && (!RequiresBody || MatchesBody(body));
}
