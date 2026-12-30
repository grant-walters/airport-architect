namespace AirportSim;

/// <summary>
/// Building work the player has ordered but nobody has done yet. While the clock is stopped, orders wait here as a plan.
/// Once it runs they are carried out in order. For now each takes no time. Build times and crews belong in <see cref="Step"/>.
/// </summary>
public sealed class Construction
{
    /// <param name="Plan">The player's plan this came from, to find it again when they undo it.</param>
    /// <param name="Target">The airport once this job is done.</param>
    /// <param name="Batch">Jobs planned during one pause belong together and finish together, so a half-done plan never traps anyone.</param>
    public sealed record Job(Layout Plan, Layout Target, int Batch);

    public readonly List<Job> Jobs = [];
    public bool Any => Jobs.Count > 0;
    /// <summary>The work is held up until no plane is moving, because it changes the runway.</summary>
    public bool WaitingForRunway { get; private set; }

    public void Order(Layout target, int batch) => Jobs.Add(new(target, target, batch));

    /// <summary>Withdraws the last order if it led to this layout and hasn't been carried out.</summary>
    public bool Withdraw(Layout target)
    {
        if (Jobs.Count == 0 || !ReferenceEquals(Jobs[^1].Plan, target)) return false;
        Jobs.RemoveAt(Jobs.Count - 1); return true;
    }

    /// <summary>Hiring, opening hours and vehicles take effect at once, on everything planned as well.</summary>
    public void PassOrders(Layout from)
    {
        for (int i = 0; i < Jobs.Count; i++) { var t = Jobs[i].Target.Copy(); t.TakeOrdersFrom(from); Jobs[i] = Jobs[i] with { Target = t }; }
    }

    /// <summary>Carries out what can be done now. True if the airport changed.</summary>
    public bool Step(Simulation sim)
    {
        bool changed = false; WaitingForRunway = false;
        while (Jobs.Count > 0)
        {
            int n = Jobs.FindLastIndex(j => j.Batch == Jobs[0].Batch); var next = Jobs[n].Target;
            if (next.LongRunway != sim.Layout.LongRunway && !sim.AirfieldClear) { WaitingForRunway = true; break; }
            sim.ApplyLayout(next); Jobs.RemoveRange(0, n + 1); changed = true;
        }
        return changed;
    }
}
