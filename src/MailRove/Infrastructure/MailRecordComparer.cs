using System.Collections;
using System.ComponentModel;
using MailRove.Models;

namespace MailRove.App.Infrastructure;

/// <summary>Ordinamento tipizzato (senza reflection) per la griglia virtualizzata.</summary>
public sealed class MailRecordComparer : IComparer, IComparer<MailRecord>
{
    private readonly Comparison<MailRecord> _comparison;

    public MailRecordComparer(string member, ListSortDirection direction)
    {
        Member = member;
        Direction = direction;
        Comparison<MailRecord> baseComparison = member switch
        {
            nameof(MailRecord.ReceivedTime) => (a, b) => a.ReceivedTime.CompareTo(b.ReceivedTime),
            nameof(MailRecord.SenderDomain) => (a, b) => Text(a.SenderDomain, b.SenderDomain),
            nameof(MailRecord.SenderAddress) => (a, b) => Text(a.SenderAddress, b.SenderAddress),
            nameof(MailRecord.SenderName) => (a, b) => Text(a.SenderName, b.SenderName),
            nameof(MailRecord.Subject) => (a, b) => Text(a.Subject, b.Subject),
            nameof(MailRecord.BodyPreview) => (a, b) => Text(a.BodyPreview, b.BodyPreview),
            nameof(MailRecord.FolderPath) => (a, b) => Text(a.FolderPath, b.FolderPath),
            _ => (a, b) => a.ReceivedTime.CompareTo(b.ReceivedTime)
        };
        // A parità, ordine stabile per data decrescente.
        _comparison = direction == ListSortDirection.Ascending
            ? (a, b) => Tie(baseComparison(a, b), a, b)
            : (a, b) => Tie(-baseComparison(a, b), a, b);
    }

    public string Member { get; }
    public ListSortDirection Direction { get; }

    private static int Text(string a, string b) => string.Compare(a, b, StringComparison.CurrentCultureIgnoreCase);

    private static int Tie(int result, MailRecord a, MailRecord b) =>
        result != 0 ? result : b.ReceivedTime.CompareTo(a.ReceivedTime);

    public int Compare(MailRecord? x, MailRecord? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        return _comparison(x, y);
    }

    public int Compare(object? x, object? y) => Compare(x as MailRecord, y as MailRecord);
}
