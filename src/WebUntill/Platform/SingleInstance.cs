namespace WebUntill;

/// <summary>Autostart plus a manual launch must not open two shells on one web profile.</summary>
public sealed class SingleInstance
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _show;

    private SingleInstance(Mutex mutex, EventWaitHandle show) => (_mutex, _show) = (mutex, show);

    /// <summary>Returns null, after waking the running copy, if one already exists.</summary>
    public static SingleInstance? Claim()
    {
        var show = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\web-untill.show");
        var mutex = new Mutex(true, @"Local\web-untill", out var first);
        if (first) return new SingleInstance(mutex, show);
        show.Set();
        return null;
    }

    public void OnSecondLaunch(Action action) =>
        ThreadPool.RegisterWaitForSingleObject(_show, (_, _) => action(), null, Timeout.Infinite, false);
}
