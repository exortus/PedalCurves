namespace PedalCurves.App;

/// <summary>
/// One Pedal Curves process per Windows session: two copies would fight over the same pedals and the
/// same vJoy device. The first instance owns a named mutex; a later launch signals the activation event
/// (the running window comes forward) and exits before creating anything.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    public const string MutexName = "Local\\PedalCurves-SingleInstance";
    public const string ActivateEventName = "Local\\PedalCurves-SingleInstance-Activate";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activateEvent;
    private readonly ManualResetEventSlim _disposed = new(false);
    private bool _isDisposed;

    private SingleInstanceGuard(Mutex mutex, EventWaitHandle activateEvent)
    {
        _mutex = mutex;
        _activateEvent = activateEvent;
    }

    /// <summary>True when this process became the single instance.</summary>
    public static bool TryAcquire(out SingleInstanceGuard? guard) =>
        TryAcquire(MutexName, ActivateEventName, out guard);

    public static bool TryAcquire(string mutexName, string eventName, out SingleInstanceGuard? guard)
    {
        guard = null;
        var mutex = new Mutex(false, mutexName, out _);
        bool acquired;
        try
        {
            acquired = mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // Previous owner died without releasing: the mutex is ours now.
            acquired = true;
        }

        if (!acquired)
        {
            mutex.Dispose();
            return false;
        }

        var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, eventName, out _);
        guard = new SingleInstanceGuard(mutex, activateEvent);
        return true;
    }

    /// <summary>Asks the running instance (if any) to activate its window.</summary>
    public static void SignalExisting() => SignalExisting(ActivateEventName);

    public static void SignalExisting(string eventName)
    {
        try
        {
            using var existing = EventWaitHandle.OpenExisting(eventName);
            existing.Set();
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            // No listener instance; nothing to activate.
        }
    }

    /// <summary>Raises <paramref name="onSignal"/> on a background thread per activation.</summary>
    public void Listen(Action onSignal)
    {
        var thread = new Thread(() =>
        {
            while (!_disposed.IsSet)
            {
                bool signaled;
                try
                {
                    signaled = _activateEvent.WaitOne(250);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }

                if (signaled && !_disposed.IsSet)
                {
                    try { onSignal(); } catch (Exception) { /* activation is best-effort */ }
                }
            }
        })
        {
            IsBackground = true,
            Name = "SingleInstanceListener",
        };
        thread.Start();
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _disposed.Set();
        // ReleaseMutex must run on the owning thread (the UI thread in production); from any other thread it
        // refuses — the OS releases the mutex on process exit regardless.
        try { _mutex.ReleaseMutex(); } catch (ApplicationException) { }
        _mutex.Dispose();
        _activateEvent.Dispose();
        _disposed.Dispose();
    }
}
