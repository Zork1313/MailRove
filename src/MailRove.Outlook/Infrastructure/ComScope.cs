using System.Runtime.InteropServices;

namespace MailRove.Outlook.Infrastructure;

/// <summary>
/// Tracks the COM objects obtained in a block and releases them in reverse order when disposed
/// (deterministic release, without waiting for the garbage collector).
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
