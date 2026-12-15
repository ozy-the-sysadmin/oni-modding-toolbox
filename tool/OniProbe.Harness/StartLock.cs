namespace OniProbe.Harness;

/// <summary>
/// Machine-wide: two starts at once would pick the same port, count each other's memory wrong and build into the
/// same folders. Held from the checks until the game process exists (its command line then identifies it).
/// </summary>
internal sealed class StartLock : IDisposable
{
    private Mutex? mutex;

    public StartLock(TextWriter output)
    {
        Mutex m = new(false, @"Global\OniProbeStart");
        bool got;
        try
        {
            got = m.WaitOne(0);
            if (!got)
            {
                output.WriteLine("another oniprobe start is building or launching; waiting for it (up to 15 min)...");
                got = m.WaitOne(TimeSpan.FromMinutes(15));
            }
        }
        catch (AbandonedMutexException)
        {
            got = true;
        }
        if (!got)
        {
            m.Dispose();
            throw new HarnessException("gave up waiting for the other oniprobe start");
        }
        mutex = m;
    }

    public void Dispose()
    {
        if (mutex != null)
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
            mutex = null;
        }
    }
}
