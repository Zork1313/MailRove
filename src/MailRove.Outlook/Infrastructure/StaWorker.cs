using System.Collections.Concurrent;

namespace MailRove.Outlook.Infrastructure;

/// <summary>
/// Thread STA dedicato che possiede tutti gli oggetti COM di Outlook.
/// Le operazioni vengono accodate ed eseguite in ordine; gli oggetti COM non lasciano mai questo thread.
/// </summary>
public sealed class StaWorker : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private volatile bool _disposed;

    public StaWorker(string name = "Outlook COM (STA)")
    {
        _thread = new Thread(Run) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
    }

    public bool IsWorkerThread => Thread.CurrentThread == _thread;

    public ApartmentState ApartmentState => _thread.GetApartmentState();

    private void Run()
    {
        foreach (var action in _queue.GetConsumingEnumerable())
            action();
    }

    public Task<T> InvokeAsync<T>(Func<T> func, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsWorkerThread)
        {
            try { return Task.FromResult(func()); }
            catch (Exception ex) { return Task.FromException<T>(ex); }
        }

        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                tcs.TrySetCanceled(cancellationToken);
                return;
            }
            try { tcs.TrySetResult(func()); }
            catch (OperationCanceledException oce) { tcs.TrySetCanceled(oce.CancellationToken); }
            catch (Exception ex) { tcs.TrySetException(ex); }
        });
        return tcs.Task;
    }

    public Task InvokeAsync(Action action, CancellationToken cancellationToken = default) =>
        InvokeAsync(() => { action(); return true; }, cancellationToken);

    /// <summary>
    /// Esegue le operazioni brevi in coda (es. caricamento anteprima) durante un'operazione lunga.
    /// Va chiamato solo dal thread STA.
    /// </summary>
    public void ProcessPending(int max = 8)
    {
        if (!IsWorkerThread) throw new InvalidOperationException("ProcessPending deve essere chiamato dal thread STA.");
        for (int i = 0; i < max && _queue.TryTake(out var action); i++)
            action();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _queue.CompleteAdding();
        if (!IsWorkerThread) _thread.Join(TimeSpan.FromSeconds(10));
        _queue.Dispose();
    }
}
