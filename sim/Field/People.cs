using System.Numerics;

namespace AirportSim;

public enum PartyState { Driving, ToPlane, Aboard, Leaving, Lounge, Entering, Exiting }

/// <summary>A pilot and their friends, who walk about together.</summary>
public sealed partial class Party
{
    public int Trip, Size; public PartyState State; public Vector2 Pos; public float Heading; public Vector2[] Path = []; public int Leg;
}

public enum CarState { Coming, Parked, Going }
public sealed class Car
{
    public int Trip, Paint, Park, Slot = -1; public CarState State; public Vector2 Pos; public float Heading; public Vector2[] Path = []; public int Leg;
}

public sealed partial class Aerodrome
{
    public List<Party> Parties = [];
    public List<Car> Cars = [];

    /// <summary>Cheapest way over tiles, both ends included, or null. A cost of infinity can't be crossed.</summary>
    static List<int>? Walkway(IEnumerable<int> from, Func<int, bool> goal, Func<int, float> cost, bool corners)
    {
        var look = Search.Begin(Grounds.Cells); var price = look.Price;
        foreach (int s in from) look.Reach(s, 0, -1);
        while (look.Next(out int n))
        {
            if (goal(n)) return look.WayTo(n);
            int x = n % Grounds.W, y = n / Grounds.W;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
            {
                if (dx == 0 && dy == 0 || dx != 0 && dy != 0 && !corners || !Grounds.In(x + dx, y + dy)) continue;
                int to = Grounds.At(x + dx, y + dy); float c = goal(to) ? 1 : Price(to); if (float.IsInfinity(c)) continue;
                if (dx != 0 && dy != 0) { if (float.IsInfinity(Price(Grounds.At(x + dx, y))) || float.IsInfinity(Price(Grounds.At(x, y + dy)))) continue; c *= 1.42f; }
                look.Reach(to, c + look.Cost(n), n);
            }
        }
        return null;
        float Price(int c) { float p = price[c]; return float.IsNaN(p) ? price[c] = cost(c) : p; }      // each tile is asked about up to eight times
    }

    /// <summary>What stands on each tile, for searches that ask about thousands of them. Only right until something is built or moved.</summary>
    readonly Thing?[] placed = new Thing?[Grounds.Cells];
    void MapThings() { Array.Clear(placed); for (int i = Ground.Things.Count - 1; i >= 0; i--) { var t = Ground.Things[i]; if (t.Hall is not null) { foreach (int c in t.Cells()) placed[c] = t; continue; } for (int y = Math.Max(0, t.Y); y < Math.Min(Grounds.H, t.Y + t.H); y++) for (int x = Math.Max(0, t.X); x < Math.Min(Grounds.W, t.X + t.W); x++) placed[Grounds.At(x, y)] = t; } }

    static int CellAt(Vector2 p) { var (x, y) = Grounds.CellOf(p); return Grounds.At(Math.Clamp(x, 0, Grounds.W - 1), Math.Clamp(y, 0, Grounds.H - 1)); }

    Vector2[] WalkPath(Vector2 from, Vector2 to)
    {
        int goal = CellAt(to), start = CellAt(from); MapThings();
        float Cost(int c)
        {
            int x = c % Grounds.W, y = c / Grounds.W;
            if (placed[c] is { Kind: not (ThingKind.CarPark or ThingKind.Bench or ThingKind.TieDown or ThingKind.JetStand or ThingKind.LargeStand) }) return float.PositiveInfinity;
            return Ground.StripAt(x, y) is not null ? 30 : Ground.Taxiable(c) ? 1.6f : 1;
        }
        var way = Walkway([start], c => c == goal, Cost, true); if (way is null) return [from, to];
        var pts = new List<Vector2> { from }; for (int i = 1; i < way.Count - 1; i++) pts.Add(Grounds.Mid(way[i])); pts.Add(to);
        return [.. pts];
    }

    static Vector2 SlotPos(Thing park, int slot) => park.Center + new Vector2(-6.3f + slot % 4 * 4.2f, slot < 4 ? -4.8f : 4.8f);
    static Vector2 Lane(Vector2 p, Vector2 way) => p + new Vector2(-way.Y, way.X) * 1.9f;     // keep right

    Vector2[] RoadPath(List<int> cells)
    {
        var pts = new List<Vector2>();
        for (int i = 0; i < cells.Count; i++)
        {
            Vector2 p = Grounds.Mid(cells[i]), a = i > 0 ? Vector2.Normalize(p - Grounds.Mid(cells[i - 1])) : Vector2.Zero, b = i + 1 < cells.Count ? Vector2.Normalize(Grounds.Mid(cells[i + 1]) - p) : a; if (i == 0) a = b;
            if (a == b && i > 0 && i + 1 < cells.Count) continue;
            pts.Add(p + (new Vector2(-a.Y, a.X) + (a == b ? Vector2.Zero : new Vector2(-b.Y, b.X))) * 1.9f);
        }
        return Airfield.Smooth(4, [.. pts]);
    }

    static readonly int[] townEnd = [Grounds.At(20, Grounds.PublicRoad)];
    float RoadCost(int c) => Ground[c] == Cover.Road ? 1 : float.PositiveInfinity;

    /// <summary>Sends for the pilot and friends when it is time to get ready.</summary>
    void BringPeople(Trip t, Slot m)
    {
        if (Parties.Exists(p => p.Trip == t.Id)) return;
        var craft = Crafts.Find(c => t.Pilot != 0 ? c.Pilot == t.Pilot : c.Trip == t.Id); if (craft is null) return;
        int early = t.Visitor ? VisitorEarly : FieldTuning.ShowUpLatest + t.Id * 7 % (FieldTuning.ShowUpEarliest - FieldTuning.ShowUpLatest);
        if (BringGuests(t, m, craft)) return;
        if (Now < m.At - early) return; if (craft.State != CraftState.Parked || craft.Trip != 0 && craft.Trip != t.Id) { t.BusyUntil = Now; return; }
        craft.Trip = t.Id; t.Craft = craft.Id; craft.Fueled = craft.Fueled && t.Visitor; craft.PumpWait = -1;
        var party = new Party { Trip = t.Id, Size = t.People }; Parties.Add(party); Forget(t); t.SentLate = Math.Max(0, t.BusyUntil - (m.At - early));
        if (t.Visitor) { party.State = PartyState.ToPlane; party.Pos = Shed.Center + Shed.Front * 6; party.Path = WalkPath(party.Pos, craft.Pos + new Vector2(3, 2)); return; }
        // By car, to a free space if there is one, else to the side of the public road.
        var car = new Car { Trip = t.Id, Paint = t.Paint };
        foreach (var park in Ground.Things.Where(p => p.Kind == ThingKind.CarPark))
        {
            int slot = Enumerable.Range(0, FieldTuning.CarSpaces).FirstOrDefault(i => !Cars.Exists(c => c.Park == park.Id && c.Slot == i), -1); if (slot < 0) continue;
            var gates = park.FrontCells().Where(c => Ground[c] == Cover.Road).ToHashSet(); if (gates.Count == 0) continue;
            if (Walkway(townEnd, gates.Contains, RoadCost, false) is not { } way) continue;
            car.Park = park.Id; car.Slot = slot; car.Path = [.. RoadPath(way), park.Center + park.Front * 7, new(SlotPos(park, slot).X, park.Center.Y), SlotPos(park, slot)]; break;
        }
        if (car.Slot < 0)
        {
            Say("Pilots are parking beside the public road, because no car park has room for them.");
            float x = Grounds.Mid(Grounds.At(48, 0)).X + Cars.Count(c => c.Slot < 0) * 7 % 90; var verge = new Vector2(x, Grounds.Mid(Grounds.At(0, Grounds.PublicRoad)).Y - 5.6f);
            car.Path = [Lane(Grounds.Mid(townEnd[0]), new(1, 0)), new(x - 12, verge.Y + 7.5f), verge];
        }
        car.Pos = car.Path[0]; Cars.Add(car);
    }

    double saidAt = -1e9;
    /// <summary>Something worth a mention, but not every few minutes.</summary>
    void Say(string text) { if (Now < saidAt + 600) return; saidAt = Now; Tell(text, -1); }

    /// <summary>After landing, people walk back to their car, or to the shed for a lift into town.</summary>
    void SendHome(Trip t, Craft c)
    {
        if (WelcomeGuests(t, c)) return;
        var car = Cars.Find(x => x.Trip == t.Id); var from = c.Pos + new Vector2(3, 2);
        if (car is null && t.MovingIn) return;
        Parties.Add(new Party { Trip = t.Id, Size = t.People, State = PartyState.Leaving, Pos = from, Path = WalkPath(from, car?.Pos + new Vector2(1.5f, 0) ?? Shed.Center + Shed.Front * 6) });
    }

    void GoHome(Party p)
    {
        if (p.State >= PartyState.Lounge || p.Departing && p.State == PartyState.Driving) return;      // jet guests turn round in the terminal
        var car = Cars.Find(x => x.Trip == p.Trip);
        if (p.State == PartyState.Driving && car is not null) { p.State = PartyState.Leaving; p.Pos = car.Path[^1]; p.Path = [p.Pos]; p.Leg = 0; return; }
        p.State = PartyState.Leaving; p.Swap = 0; p.Path = WalkPath(p.Pos, car?.Pos ?? Shed.Center + Shed.Front * 6); p.Leg = 0;
    }

    static bool Go(ref Vector2 pos, ref float heading, Vector2[] path, ref int leg, float speed, float turn)
    {
        float left = speed * Tuning.Tick;
        while (left > 0 && leg < path.Length)
        {
            var d = path[leg] - pos; float len = d.Length();
            if (len > 0.01f) heading += Math.Clamp(MathF.IEEERemainder(Angle(d) - heading, MathF.Tau), -turn, turn);
            if (len <= left) { pos = path[leg++]; left -= len; } else { pos += d / len * left; left = 0; }
        }
        return leg >= path.Length;
    }

    void StepPeople()
    {
        for (int i = Cars.Count - 1; i >= 0; i--)
        {
            var c = Cars[i]; if (c.State == CarState.Parked) continue;
            bool there = Go(ref c.Pos, ref c.Heading, c.Path, ref c.Leg, c.Leg >= c.Path.Length - 3 && c.State == CarState.Coming ? 4 : FieldTuning.CarSpeed, 0.35f);
            if (!there) continue;
            if (c.State == CarState.Going) { Cars.RemoveAt(i); continue; }
            c.State = CarState.Parked;
            if (Parties.Find(p => p.Trip == c.Trip && p.State == PartyState.Driving) is { } p && Trips.Find(t => t.Id == c.Trip) is { } t && Crafts.Find(x => x.Id == t.Craft) is { } craft)
            { p.State = PartyState.ToPlane; p.Pos = c.Pos + new Vector2(1.5f, 0); p.Path = WalkPath(p.Pos, craft.Pos + new Vector2(3, 2)); p.Leg = 0; }
        }
        for (int i = Parties.Count - 1; i >= 0; i--)
        {
            var p = Parties[i]; if (p.State is PartyState.Driving or PartyState.Aboard or >= PartyState.Lounge) continue;
            if (p.Swap > 0 && p.Leg >= p.Swap) { p.Cart = !p.Cart; p.Swap = 0; }
            if (p.WalkFrom == 0 && p.State == PartyState.ToPlane) p.WalkFrom = Now;
            if (!Go(ref p.Pos, ref p.Heading, p.Path, ref p.Leg, p.Cart ? ExecutiveTuning.CartSpeed : FieldTuning.Walk, 0.5f)) continue;
            if (p.State == PartyState.ToPlane) { p.State = PartyState.Aboard; if (Trips.Find(t => t.Id == p.Trip) is { } off) { off.Ready = Now; off.Walked = Now - p.WalkFrom; } continue; }
            var car = Cars.Find(c => c.Trip == p.Trip);
            if (car is { State: CarState.Coming }) continue;       // called off on the way here: turn round once parked
            Parties.RemoveAt(i);
            if (car is null) continue;
            car.State = CarState.Going; car.Leg = 0;
            var park = Ground.Find(car.Park); var gates = park?.FrontCells().Where(c => Ground[c] == Cover.Road).ToList();
            var way = gates is { Count: > 0 } ? Walkway(gates, c => c == townEnd[0], RoadCost, false) : null;
            car.Path = way is null ? [Lane(new(car.Pos.X - 10, Grounds.Mid(townEnd[0]).Y), new(-1, 0)), Lane(Grounds.Mid(townEnd[0]), new(-1, 0))] : [new(car.Pos.X, park!.Center.Y), park.Center + park.Front * 7, .. RoadPath(way)];
        }
        // A car whose trip has ended with nobody left to drive it, for example after a lease was ended.
        if (Ticks % 600 == 0) Cars.RemoveAll(c => c.State == CarState.Parked && Trips.Find(t => t.Id == c.Trip) is not { State: TripState.Booked } && !Parties.Exists(p => p.Trip == c.Trip));
    }
}
