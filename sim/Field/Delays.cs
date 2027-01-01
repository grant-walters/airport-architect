using System.Numerics;

namespace AirportSim;

public sealed partial class Trip
{
    /// <summary>When everyone was aboard, when the plane set off for the runway and when it got there, for this takeoff. 0 is not yet. And how long the walk to the plane took.</summary>
    public double Ready, SetOff, AtRunway, Walked;
    /// <summary>Minutes this flight has stood still past its time, for each reason.</summary>
    public Dictionary<string, double> Waits = [];
}

public sealed partial class Party
{
    /// <summary>When they began to walk to the plane.</summary>
    public double WalkFrom;
}

/// <summary>A flight that was late because of where it parks. Kind is "walk" or "taxi".</summary>
public sealed record FarSpot(double At, int Spot, Vector2 Where, string Kind);
/// <summary>What was most to blame for a delay.</summary>
public sealed record Blamed(string Kind, string Text, Vector2? Where);
/// <summary>How far a parking place is from everything, in minutes: the walk to it, the way to the runway, and how late flights from there would take off.</summary>
public sealed record Reach(double Walk, double Taxi, double Late);

/// <summary>Why flights are late. The player has to see whether it is the walk, the taxiing or the queue.</summary>
public sealed partial class Aerodrome
{
    const double Minutes = Tuning.Tick / (double)Tuning.SecondsPerGameMinute;
    /// <summary>Flights of the last day that parked too far out.</summary>
    public List<FarSpot> Far = [];

    /// <summary>Notes what a plane stands still for. Called after every try to move on.</summary>
    void NoteWait(Craft c)
    {
        if (c.Why.Length == 0 || Trips.Find(t => t.Id == c.Trip && t.State == TripState.Booked) is not { Next: { } m } t || Now < m.At - (m.Landing ? 0 : 3) || !m.Landing && t.Ready == 0) return;
        t.Waits[c.Why] = t.Waits.GetValueOrDefault(c.Why) + 5 * Minutes;
    }

    /// <summary>What kept this flight longest, or null if nothing stands out. Asked at the moment it lands or takes off.</summary>
    Blamed? Blame(Trip t, Slot m)
    {
        var list = new List<(double minutes, Blamed cause)>(); var spot = Ground.Find(t.Spot); string place = spot is null ? "the plane" : PlaceName(spot); void Add(double minutes, string kind, string text, Vector2? at = null) => list.Add((minutes, new(kind, text, at)));
        foreach (var (why, n) in t.Waits) Add(n, "wait", $"Waited {n:F0} min: {why}.");
        if (!m.Landing && t.Ready > 0 && t.SetOff > 0)
        {
            if (t.Jet) Add(m.At - t.Wanted, "slot", $"Waited {m.At - t.Wanted:F0} min for a runway slot.");
            double due = m.At - 3, stood = t.Waits.Values.Sum();
            if (t.Walked >= 10) Add(t.Ready - due, "walk", $"Walk to {place}: {t.Walked:F0} min.", spot?.Center); else Add(t.Ready - due, "people", "The people arrived late.");
            double held = t.AtRunway > 0 && m.From > t.AtRunway ? m.From - t.AtRunway : 0, taxi = Now - t.SetOff - held;
            Add(taxi - 9, "taxi", $"Taxi from {place}: {taxi:F0} min.", spot?.Center);      // nine minutes, with the takeoff itself, is nobody's fault
            Add(t.SetOff - Math.Max(t.Ready, due) - Math.Max(0, stood - held), "fuel", "Fueling took a while.");
        }
        var worst = list.OrderByDescending(x => x.minutes).FirstOrDefault(); return worst.minutes >= 3 ? worst.cause : null;
    }
    /// <summary>The same as a sentence to put behind the bad news, and the place is remembered if that was the trouble.</summary>
    (string text, Vector2? at) BlameFor(Trip t, Slot m)
    {
        if (Blame(t, m) is not { } c) return ("", null); if (c.Kind is "walk" or "taxi" && c.Where is { } at) { Far.RemoveAll(f => f.At < Now - 1440); Far.Add(new(Now, t.Spot, at, c.Kind)); }
        return (" " + c.Text, c.Where);
    }
    static void Forget(Trip t) { t.Ready = t.SetOff = t.AtRunway = t.Walked = 0; t.Waits.Clear(); }

    /// <summary>Places that are too far out, as one notice for each kind of trouble.</summary>
    void FarAlerts(List<Alert> list)
    {
        foreach (var kind in Far.Where(f => f.At > Now - 1440 && Ground.Find(f.Spot) is { } s && s.Center == f.Where).GroupBy(f => f.Kind))
        {
            if (kind.Count() < 2) continue; var spots = kind.GroupBy(f => f.Spot).OrderByDescending(g => g.Count()).ToList(); var worst = Ground.Find(spots[0].Key)!;
            list.Add(new($"{kind.Count()} late flights in 24 h: long {(kind.Key == "walk" ? "walk to" : "taxi from")} {PlaceName(worst)}{(spots.Count > 1 ? $" and {spots.Count - 1} more" : "")}.", worst.Center));
        }
    }

    /// <summary>How far this place is from people and runway, also before it is built. Null if it isn't a parking place or can't be reached.</summary>
    public Reach? ReachOf(Thing spot)
    {
        var plane = spot.Kind switch { ThingKind.TieDown or ThingKind.Hangar => "guzzy-127", ThingKind.JetStand or ThingKind.JetHangar => "bybelcraft-jack-air", ThingKind.LargeStand => "waltstream-w560", _ => "" }; if (plane.Length == 0) return null;
        var p = FieldPlane.Get(plane); if (Ground.Strips.Find(s => s.CantUse(p) is null) is not { } strip || TakeoffRoute(strip, p, spot) is null) return null;
        double taxi = WorkOutMinutes(p, false, spot).takes + 3, walk = 0, late = 0;
        if (p.Size == 0)
        {   // visitors come out of the shed, and those who lease a hangar come by car
            var park = spot.Kind == ThingKind.Hangar ? Ground.Things.Find(t => t.Kind == ThingKind.CarPark && Ground.Lacks(t) is null) : null; double early = park is null ? VisitorEarly : FieldTuning.ShowUpLatest, drive = 0;
            if (park is not null) { var gates = park.FrontCells().Where(c => Ground[c] == Cover.Road).ToHashSet(); drive = ((Walkway(townEnd, gates.Contains, RoadCost, false)?.Count ?? 0) * Grounds.Cell + 20) / FieldTuning.CarSpeed / Tuning.SecondsPerGameMinute; }
            walk = WalkMinutes(WalkPath(park?.Center ?? Shed.Center + Shed.Front * 6, spot.Center + new Vector2(3, 2)), 0); late = Math.Max(0, drive + walk - early + 3);
        }
        return new(walk, taxi, Math.Max(0, late + taxi - 9));
    }
    const int VisitorEarly = 22;
}
