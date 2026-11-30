using System.Runtime.InteropServices;

namespace MailRove.Outlook.Infrastructure;

/// <summary>
/// Traccia gli oggetti COM ottenuti in un blocco e li rilascia in ordine inverso alla chiusura
/// (rilascio deterministico, senza attendere il garbage collector).
/// </summary>
internal sealed class ComScope : IDisposable
{
    private readonly List<object> _objects = new();

    public dynamic Track(object? comObject)
    {
        if (comObject is not null && Marshal.IsComObject(comObject))
            _objects.Add(comObject);
        return comObject!;
    }

    public static void Release(object? comObject)
    {
        if (comObject is null || !Marshal.IsComObject(comObject)) return;
        try { Marshal.ReleaseComObject(comObject); } catch { /* ignorato */ }
    }

    public void Dispose()
    {
        for (int i = _objects.Count - 1; i >= 0; i--)
            Release(_objects[i]);
        _objects.Clear();
    }
}
