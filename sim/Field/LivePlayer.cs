namespace AirportSim;

public enum LiveStyle
{
    /// <summary>Never answers anybody.</summary>
    Silent,
    /// <summary>Tells everybody to go, at once.</summary>
    Everybody,
    /// <summary>Whoever could have gone first goes first.</summary>
    InOrder,
    /// <summary>In order, but students always come last. The simplest rule of thumb.</summary>
    StudentsLast,
    /// <summary>Weighs who would lose most by waiting, and cuts gaps finer than pilots do by themselves.</summary>
    Thoughtful,
}

/// <summary>Directs planes by itself, with the reactions of a person, to find out whether choosing well makes a difference.</summary>
/// <param name="react">Seconds of play at 1× before it answers and between two orders. 6 is two real seconds at 3×.</param>
public sealed class LivePlayer(Aerodrome a, LiveStyle style, float react = 6)
{
    double next; readonly Dictionary<int, double> seen = [];
    /// <summary>Times somebody asked, and the moments at which an answer was given.</summary>
    public readonly List<double> Answers = [];

    public void Think()
    {
        if (a.Ticks % 5 != 0) return;
        foreach (var t in a.Asking.ToList()) if (a.Now > t.Asked + 4 && a.Approve(t) is not null) a.Decline(t);
        foreach (var home in a.FreeHomes.ToList()) if (home.Kind == ThingKind.Hangar && a.Waiting.FirstOrDefault(p => a.CantLease(p, home) is null) is { } p) a.Lease(p, home);
        if (style == LiveStyle.Silent) return; var ask = a.Askers.ToList();
        foreach (int id in seen.Keys.Where(id => !ask.Exists(c => c.Id == id)).ToList()) seen.Remove(id); foreach (var c in ask) seen.TryAdd(c.Id, a.Time);
        if (a.Time < next) return;
        if (style == LiveStyle.Everybody) { if (a.Crafts.Find(c => c.Told == Told.Nothing && a.CanOrder(c)) is { } any) Say(any, true); return; }
        if (ask.Where(c => a.Time >= seen[c.Id] + react).MinBy(c => c.Due) is { } first)
        {
            var near = ask.Where(o => o == first || Clash(o, first)).ToList(); var pick = near.Select(a.ExitBlockedBy).FirstOrDefault(o => o is not null) ?? (style == LiveStyle.InOrder ? near.MinBy(c => c.Due)! : style == LiveStyle.StudentsLast ? near.OrderBy(c => a.Trips.Find(t => t.Id == c.Trip)?.Student == true).ThenBy(c => c.Due).First() : near.MinBy(c => Loss(c, near))!);
            if (pick.State is CraftState.Parked or CraftState.Pumping) { bool go = style == LiveStyle.Thoughtful && a.Crafts.Count(c => c.State == CraftState.Circuit && a.Wants(c)?.from < 45) == 0; if (!go) return; }
            // Somebody is down there or coming in already: wait for a gap behind them.
            if (a.Crafts.Exists(o => o != pick && (o.Told == Told.Go || o.State is CraftState.Landing or CraftState.Touching or CraftState.TakingOff) && a.Wants(o) is { } w && a.Wants(pick) is { } p && w.from < p.to + 1 && p.from < w.to + 1)) return;
            if (a.CanOrder(pick)) Say(pick, true); return;
        }
        if (style != LiveStyle.Thoughtful) return;
        // Somebody waits at the runway although there is just enough room for a takeoff.
        if (a.Crafts.Find(c => c.State == CraftState.Holding && c.Told == Told.Nothing && a.Crafts.TrueForAll(o => o == c || a.Wants(o) is not { } w || w.from > 24)) is { } squeeze) Say(squeeze, true);
    }
    bool Clash(Craft x, Craft y) => a.Wants(x) is { } p && a.Wants(y) is { } q && p.from < q.to + LiveTuning.Margin && q.from < p.to + LiveTuning.Margin;
    /// <summary>What a second of waiting is worth. Used to weigh results as well.</summary>
    public static float Weight(Trip? t) => t is null ? 1 : t.Student ? LiveTuning.StudentMinds : t.LowFuel ? 4 : t.Visitor ? 1.3f : 1;
    /// <summary>What the others lose if this one goes first. In the air a second lost is two seconds to fly, out and back. Counting a whole lap for longer waits was tried and did no better.</summary>
    float Loss(Craft c, List<Craft> all)
    {
        if (a.Wants(c) is not { } mine) return 0; float sum = 0;
        foreach (var o in all) if (o != c && a.Wants(o) is { } w) sum += MathF.Max(0, mine.to - w.from) * (o.State == CraftState.Circuit ? 2 : 1) * Weight(a.Trips.Find(t => t.Id == o.Trip)); return sum;
    }
    void Say(Craft c, bool go) { a.Order(c, go); next = a.Time + react; Answers.Add(a.Now); }
}
