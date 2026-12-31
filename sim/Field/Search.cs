namespace AirportSim;

/// <summary>
/// The bookkeeping of a cheapest-way search over numbered places: what each one costs so far, and where it was reached from. It is kept
/// from one search to the next, because making it fresh took longer than the search. Of equally cheap places the lowest number goes first.
/// </summary>
sealed class Search
{
    [ThreadStatic] static Search? kept;
    readonly PriorityQueue<int, (float, int)> todo = new(); float[] cost = []; int[] back = []; bool[] done = [];
    /// <summary>What it costs to enter each place, for callers that want to remember it. NaN until it is set.</summary>
    public float[] Price = [];

    public static Search Begin(int places)
    {
        var s = kept ??= new(); if (s.cost.Length < places) { s.cost = new float[places]; s.back = new int[places]; s.done = new bool[places]; s.Price = new float[places]; }
        s.todo.Clear(); Array.Fill(s.cost, float.PositiveInfinity); Array.Clear(s.done); Array.Fill(s.Price, float.NaN);
        return s;
    }
    public float Cost(int n) => cost[n];
    /// <summary>Notes a way to a place, if it is cheaper than the one known.</summary>
    public void Reach(int n, float at, int from) { if (cost[n] <= at) return; cost[n] = at; back[n] = from; todo.Enqueue(n, (at, n)); }
    /// <summary>The cheapest place not looked at yet.</summary>
    public bool Next(out int n) { while (todo.TryDequeue(out n, out _)) if (!done[n]) return done[n] = true; return false; }
    public List<int> WayTo(int n) { var list = new List<int>(); for (int k = n; k >= 0; k = back[k]) list.Add(k); list.Reverse(); return list; }
}
