namespace AirportSim;

/// <summary>
/// Work on other processor cores that outlives a frame. Closing the game waits for it, because the engine and .NET shutting down
/// under a running thread is a known way for a game to hang or crash on the way out.
/// </summary>
public static class Background
{
    static int busy; static volatile bool leaving;
    /// <summary>The game is closing. Long work should look at this and stop early. Its result is not used any more.</summary>
    public static bool Leaving => leaving;

    public static Task<T> Run<T>(Func<T> work)
    {
        Interlocked.Increment(ref busy);
        return Task.Run(() => { try { return work(); } finally { Interlocked.Decrement(ref busy); } });
    }

    /// <summary>Waits until everything has stopped, but never longer than this. Says whether it has.</summary>
    public static bool Finish(int milliseconds) { leaving = true; return SpinWait.SpinUntil(() => Volatile.Read(ref busy) == 0, milliseconds); }
}
