using System.Collections.Concurrent;
using MailRove.Models;

namespace MailRove.Services;

/// <summary>
/// Stato condiviso (thread-safe) di una ricerca in corso. Il thread COM produce risultati e contatori,
/// l'interfaccia li legge periodicamente (aggiornamento progressivo senza bloccare la UI).
/// </summary>
public sealed class SearchProgress
{
    private readonly ConcurrentQueue<MailRecord> _pending = new();
    private long _scanned;
    private long _matched;
    private long _errors;
    private long _duplicates;
    private int _folderIndex;
    private int _folderCount;
    private string _currentFolder = string.Empty;
    private readonly ConcurrentQueue<string> _warnings = new();

    public long Scanned => Interlocked.Read(ref _scanned);
    public long Matched => Interlocked.Read(ref _matched);
    public long Errors => Interlocked.Read(ref _errors);
    public long Duplicates => Interlocked.Read(ref _duplicates);
    public int FolderIndex => Volatile.Read(ref _folderIndex);
    public int FolderCount => Volatile.Read(ref _folderCount);
    public string CurrentFolder => Volatile.Read(ref _currentFolder);

    internal void SetFolderCount(int count) => Volatile.Write(ref _folderCount, count);

    internal void StartFolder(int index, string path)
    {
        Volatile.Write(ref _folderIndex, index);
        Volatile.Write(ref _currentFolder, path);
    }

    internal void AddScanned(long n = 1) => Interlocked.Add(ref _scanned, n);
    internal void AddError() => Interlocked.Increment(ref _errors);
    internal void AddDuplicate() => Interlocked.Increment(ref _duplicates);

    internal void AddMatch(MailRecord record)
    {
        _pending.Enqueue(record);
        Interlocked.Increment(ref _matched);
    }

    public void AddWarning(string message) => _warnings.Enqueue(message);

    /// <summary>Preleva i risultati prodotti dall'ultima chiamata (al massimo <paramref name="max"/>).</summary>
    public List<MailRecord> DrainMatches(int max = int.MaxValue)
    {
        var list = new List<MailRecord>();
        while (list.Count < max && _pending.TryDequeue(out var r)) list.Add(r);
        return list;
    }

    public List<string> DrainWarnings()
    {
        var list = new List<string>();
        while (_warnings.TryDequeue(out var w)) list.Add(w);
        return list;
    }
}
