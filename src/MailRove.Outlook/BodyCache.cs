namespace MailRove.Outlook;

/// <summary>
/// Cache LRU in memoria (mai su disco) dei corpi già letti, per evitare letture ripetute
/// tra anteprima ed esportazione. Limitata per numero di elementi e caratteri totali.
/// </summary>
internal sealed class BodyCache
{
    private readonly int _maxItems;
    private readonly long _maxChars;
    private readonly Dictionary<string, LinkedListNode<(string Key, string Body)>> _map = new();
    private readonly LinkedList<(string Key, string Body)> _lru = new();
    private readonly object _sync = new();
    private long _chars;

    public BodyCache(int maxItems = 300, long maxChars = 30_000_000)
    {
        _maxItems = maxItems;
        _maxChars = maxChars;
    }

    public bool TryGet(string key, out string body)
    {
        lock (_sync)
        {
            if (_map.TryGetValue(key, out var node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                body = node.Value.Body;
                return true;
            }
        }
        body = string.Empty;
        return false;
    }

    public void Set(string key, string body)
    {
        if (body.Length > _maxChars / 4) return;
        lock (_sync)
        {
            if (_map.TryGetValue(key, out var existing))
            {
                _chars -= existing.Value.Body.Length;
                _lru.Remove(existing);
            }
            var node = _lru.AddFirst((key, body));
            _map[key] = node;
            _chars += body.Length;
            while ((_map.Count > _maxItems || _chars > _maxChars) && _lru.Last is { } last)
            {
                _lru.RemoveLast();
                _map.Remove(last.Value.Key);
                _chars -= last.Value.Body.Length;
            }
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _map.Clear();
            _lru.Clear();
            _chars = 0;
        }
    }
}
