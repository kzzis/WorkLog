namespace WorkLog.Infrastructure;

public sealed class SingleInstanceGuard : IDisposable
{
    private readonly Mutex _mutex;
    private SingleInstanceGuard(Mutex m) => _mutex = m;

    /// <summary>Returns null when another instance already holds the name.</summary>
    public static SingleInstanceGuard? TryAcquire(string name)
    {
        var m = new Mutex(initiallyOwned: false, name, out var createdNew);
        if (createdNew) return new(m);
        m.Dispose();
        return null;
    }

    public void Dispose() => _mutex.Dispose();
}
