namespace AirportSim;

/// <summary>Who may count on a parking place, and putting right what older versions left behind.</summary>
public sealed partial class Aerodrome
{
    /// <summary>Builders are about to take it away, so nobody new may count on it.</summary>
    bool Going(Thing s) => Jobs.Exists(j => j.Kind == JobKind.Remove && j.Thing!.Id == s.Id);

    // Parking spots that aren't finished yet can be promised too. If one isn't ready in time, the visitor circles, and flies elsewhere in the end.

    /// <summary>A parking spot by its number, also one that builders are still working on.</summary>
    public Thing? Spot(int id) => Ground.Find(id) ?? Jobs.Find(j => j.Kind == JobKind.Build && j.Thing!.Id == id)?.Thing;
    /// <summary>The first order for a parking spot that would suit this visit and isn't promised to anyone else then.</summary>
    Work? Unfinished(Trip t, double from, double to) => Jobs.Find(j => j.Kind == JobKind.Build && Suits(j.Thing!, t.Type) && WillReach(j.Thing!) && !Trips.Exists(o => o != t && o.Spot == j.Thing!.Id && Needs(o, from, to, false)));
    /// <summary>When a job could be finished at the earliest, with today's builders and what is ahead of it in line.</summary>
    public double ReadyAt(Work j) => Round(DoneAt(Jobs.TakeWhile(o => o != j).Where(o => o.Why.Length == 0).Sum(o => o.HoursLeft) + j.HoursLeft, j.Crew, Closure.Open, Now));
    /// <summary>Whether the player can still pick another parking spot for this flight.</summary>
    public static bool CanSwitch(Trip t) => t.Visitor && t.State == TripState.Booked && t.Moves.Count > 1 && t.Moves[0] is { Done: false, Started: false };
    /// <summary>Why this visitor can't park here, or null. Close to another visit is fine, but not at the same time.</summary>
    public string? CantPark(Trip t, Thing s)
    {
        string first = t.Name.Split(' ')[0]; if (!t.Visitor || t.State != TripState.Booked || t.Moves.Count < 2) return "Only booked visitors can switch.";
        if (!CanSwitch(t)) return t.Moves[0].Done ? $"{first} is already parked." : $"{first} is already landing.";
        if (s.Kind is ThingKind.Hangar or ThingKind.JetHangar) return "Hangars are only for leases."; if (!Suits(s, t.Type)) return $"Doesn't fit a {t.Type.Type.Model}.";
        if (Pilots.Find(p => p.Id == s.Pilot) is { } owner) return $"Leased to {owner.Name}."; if (Going(s)) return "It's being removed.";
        bool built = Ground.Things.Contains(s); if (built && Ground.Lacks(s) is { } lacks) return lacks; if (!built && !WillReach(s)) return "It won't have taxiway access.";
        double from = t.Moves[0].At, to = Math.Max(from + 1, GoneBy(t) - Unsure(t));
        if (Trips.Find(o => o != t && o.Spot == s.Id && Needs(o, from, to, true)) is { } other) return $"{other.Name} is there {Planner.Clock(other.Moves[0].At % 1440)} to {Planner.Clock(other.Moves[^1].At % 1440)}.";
        return from < Now + 60 && Stranded(s) ? "Someone is still parked there." : null;
    }
    /// <summary>Switches a booked visitor to another parking spot.</summary>
    public string? Park(Trip t, Thing s) { if (t.Spot == s.Id) return null; if (CantPark(t, s) is { } no) return no; t.Spot = s.Id; Measure(t); return null; }
    /// <summary>What can go wrong on the spot this visitor would have, or null.</summary>
    public string? TightAt(Trip t, Thing s)
    {
        int had = t.Spot; t.Spot = s.Id; var said = Tight(t); t.Spot = had; return said;
    }

    /// <summary>Gives everyone who was promised this spot another one, if there is one.</summary>
    void Rehome(int spot)
    {
        foreach (var t in Trips.Where(t => t.State == TripState.Booked && t.Visitor && t.Spot == spot && !t.Moves[0].Done).OrderBy(t => t.Moves[0].At).ToList())
            if (AnySpot(t, t.Moves[0].At, GoneBy(t)) is { } other) { t.Spot = other.Id; Measure(t); } else Tell($"{t.Name} has nowhere to park {When(t.Moves[0].At)}.", -1);
    }

    /// <summary>
    /// Before a visitor stays longer: gives everyone booked on the same spot until then another one. Returns the first who can't get one, or null.
    /// Nothing changes unless it is for real. If "tight" is allowed, someone due just after may keep the spot, and waits in the air if it isn't free yet.
    /// </summary>
    Trip? MakeRoom(Trip t, double until, bool really, List<Trip>? all = null, bool tight = true)
    {
        if (!t.Visitor) return null; Trip? stuck = null; var was = new List<(Trip o, int spot)>();
        foreach (var o in Trips.Where(o => o != t && o.State == TripState.Booked && o.Spot == t.Spot && !o.Moves[0].Done && o.Moves[0].At - FieldTuning.HeldBefore < until).OrderBy(o => o.Moves[0].At).ToList())
            if (FreeSpot(o, o.Moves[0].At, GoneBy(o), t.Spot) is { } other) { was.Add((o, o.Spot)); o.Spot = other.Id; if (really) Measure(o); } else if (!tight || o.Moves[0].At < until) { stuck ??= o; all?.Add(o); }
        if (!really) foreach (var (o, spot) in was) o.Spot = spot;
        return stuck;
    }
    /// <summary>A visitor stays longer than planned, whatever that does to the bookings after it.</summary>
    void StaysOn(Trip t, double until)
    {
        var late = new List<Trip>(); MakeRoom(t, until, true, late);
        foreach (var o in late) Tell($"{o.Name} may find no free spot {When(o.Moves[0].At)}, because {t.Name} is still here.", -1);
    }
    static string Outstays(Trip o) => $"{o.Name} is booked on that spot from {Planner.Clock(o.Moves[0].At % 1440)}, and no other is free.";

    /// <summary>A flight that ended before it began leaves its plane free for the next one.</summary>
    void LetGo(Trip t)
    {
        foreach (var c in Crafts) if (c.Trip == t.Id && c.State != CraftState.Away) { c.Trip = 0; c.PumpWait = -1; }
        foreach (var p in Parties) if (p.Trip == t.Id && WantsToFly(p)) GoHome(p);
    }
    /// <summary>A takeoff was moved to much later, so people who came for it go home, and come back in time for the new one.</summary>
    void ComeBackLater(Trip t)
    {
        if (t.Next is { Landing: false, Started: false } m && m.At > Now + FieldTuning.WaitAboard) foreach (var p in Parties) if (p.Trip == t.Id && WantsToFly(p)) GoHome(p);
    }
    static bool WantsToFly(Party p) => p.State is PartyState.Driving or PartyState.ToPlane or PartyState.Aboard;

    /// <summary>
    /// Games from before this version can hold planes that still wait for a flight that was called off, with the people for it, and planes and leases
    /// whose place has been taken away. Those pilots would never fly again.
    /// </summary>
    void Mend()
    {
        foreach (var j in Jobs) if (j.NeedsClosedRunway && Ground.Strips.Find(s => s.Id == j.Strip) is { Closed: Closure.Open } s) Close(s, Closure.Nights);      // before build 10 they worked beside landing planes
        bool Alive(int trip) => Trips.Exists(t => t.Id == trip && t.State == TripState.Booked);
        foreach (var c in Crafts) if (c.Trip != 0 && c.Pilot != 0 && c.State != CraftState.TakingOff && !Alive(c.Trip)) { c.Trip = 0; c.PumpWait = -1; }
        foreach (var p in Parties) if (WantsToFly(p) && !Alive(p.Trip)) GoHome(p);
        foreach (var p in Locals.Where(p => Ground.Find(p.Home) is null).ToList()) { Crafts.RemoveAll(c => c.Pilot == p.Id); Tell($"{p.Name} had no place to park any more and left.", -1); Leave(p); }
        foreach (var c in Crafts.Where(c => c.State == CraftState.Parked && Ground.Find(c.At) is null).ToList())
        {
            if (c.Pilot != 0) { c.At = Pilots.Find(p => p.Id == c.Pilot)!.Home; c.Pos = ParkPoint(Ground.Find(c.At)!, c); continue; }
            Crafts.Remove(c); if (Trips.Find(t => t.Id == c.Trip) is { State: TripState.Booked } t) End(t, "their spot was taken away");
        }
    }
}
