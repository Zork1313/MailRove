namespace MailRove.Filtering;

/// <summary>Intervallo temporale risolto: inizio incluso, fine esclusa. Null = non limitato.</summary>
public readonly record struct DateRange(DateTime? Start, DateTime? EndExclusive)
{
    public bool Contains(DateTime value) =>
        (Start is null || value >= Start.Value) && (EndExclusive is null || value < EndExclusive.Value);

    public bool IsUnbounded => Start is null && EndExclusive is null;
}

public static class DateRangeResolver
{
    /// <summary>
    /// Converte il filtro data in un intervallo concreto (ora locale).
    /// "Ultimi N giorni" è un intervallo mobile: da (ora - N giorni) a oggi.
    /// "Intervallo personalizzato" include interamente i giorni Da e A.
    /// </summary>
    public static DateRange Resolve(DateFilter filter, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return filter.Kind switch
        {
            DateRangeKind.All => new DateRange(null, null),
            DateRangeKind.Last7Days => new DateRange(now.AddDays(-7), null),
            DateRangeKind.Last30Days => new DateRange(now.AddDays(-30), null),
            DateRangeKind.Last90Days => new DateRange(now.AddDays(-90), null),
            DateRangeKind.Last365Days => new DateRange(now.AddDays(-365), null),
            DateRangeKind.CurrentYear => new DateRange(new DateTime(now.Year, 1, 1, 0, 0, 0, now.Kind), null),
            DateRangeKind.Custom => ResolveCustom(filter),
            _ => throw new ArgumentOutOfRangeException(nameof(filter), filter.Kind, "Intervallo non supportato")
        };
    }

    private static DateRange ResolveCustom(DateFilter filter)
    {
        var start = filter.From?.Date;
        var end = filter.To?.Date.AddDays(1);
        if (start is not null && end is not null && start >= end)
            throw new FilterValidationException(Localization.Localizer.T("Filter.Error.DateRangeInverted"));
        return new DateRange(start, end);
    }
}
