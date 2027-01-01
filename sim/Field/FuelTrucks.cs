using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

public enum FuelState { Idle, Driving, Filling, Returning, Refilling }

/// <summary>A truck that brings fuel to jets where they park. Its tank runs out, and then it has to go home.</summary>
public sealed class FuelTruck
{
    public int Id, Depot, Craft; public FuelState State; public float Tank = ExecutiveTuning.Tank, Left;
    public Vector2 Pos; public float Heading; public Vector2[] Path = []; public int Leg;
}

public sealed partial class Aerodrome
{
    public List<FuelTruck> FuelTrucks = [];

    static Vector2 Right(Thing t) => new(-t.Front.Y, t.Front.X);
    Vector2 BayOf(FuelTruck t) { var d = Ground.Find(t.Depot); return d is null ? t.Pos : d.Center + Right(d) * (-3 + FuelTrucks.Where(o => o.Depot == t.Depot).ToList().IndexOf(t) * 5.2f) + d.Front * 2; }

    internal void AddFuelTruck(Thing depot) { var t = new FuelTruck { Id = NextId++, Depot = depot.Id, Heading = Angle(depot.Front) }; FuelTrucks.Add(t); t.Pos = BayOf(t); }
    public string? BuyFuelTruck(Thing depot)
    {
        if (FuelTrucks.Count(t => t.Depot == depot.Id) >= ExecutiveTuning.MostTrucks) return $"A depot has room for {ExecutiveTuning.MostTrucks} trucks.";
        if (ExecutiveTuning.TruckCost > Money) return $"A fuel truck costs ${ExecutiveTuning.TruckCost:N0}.";
        Earn(MoneyKind.Building, -ExecutiveTuning.TruckCost); AddFuelTruck(depot); return null;
    }

    /// <summary>The Jack Air is used to taxiing to a pump, and does so while there are no fuel trucks. Jets never do.</summary>
    bool UsesPump(FieldPlane p) => p.Size == 0 || !p.Jet && FuelTrucks.Count == 0;

    static bool Wants(Craft c, Trip t) => t.State == TripState.Booked && t.Jet && t.WantsFuel && !c.Fueled && c.State == CraftState.Parked;
    Trip? FuelFor(Craft c) => Trips.Find(t => (t.Craft == c.Id || t.Pilot != 0 && t.Pilot == c.Pilot) && Wants(c, t));

    /// <summary>Beside the plane, clear of its wing and of the way out.</summary>
    Vector2 FuelPoint(Craft c, Thing at) => at.Kind == ThingKind.JetHangar ? ParkPoint(at, c) + at.Front * (at.Def.H * Grounds.Cell / 2 + 3) + Right(at) * 6 : at.Center + Right(at) * (at.Def.W * Grounds.Cell / 2 - 2) - at.Front * 2;

    void StepFuel()
    {
        foreach (var t in FuelTrucks)
        {
            switch (t.State)
            {
                case FuelState.Idle:
                    if (Ticks % 10 != 0) break;
                    if (NextToFuel(t) is { } c && Ground.Find(c.At) is { } at)
                    {
                        if (t.Tank < c.Type.Tank) { Refill(t); break; }
                        if (FuelPath(t.Pos, FuelPoint(c, at)) is { } way) { t.Craft = c.Id; SetOff(t, way, FuelState.Driving); }
                    }
                    else if (t.Tank < ExecutiveTuning.Tank / 2 && Vector2.Distance(t.Pos, BayOf(t)) < 4) Refill(t);
                    else if (Vector2.Distance(t.Pos, BayOf(t)) > 4 && FuelPath(t.Pos, BayOf(t)) is { } home) SetOff(t, home, FuelState.Returning);
                    break;
                case FuelState.Driving:
                    if (Crafts.Find(x => x.Id == t.Craft) is not { } to || FuelFor(to) is null) { t.Craft = 0; t.State = FuelState.Idle; break; }
                    if (Roll(t)) { t.State = FuelState.Filling; t.Left = to.Type.FuelMinutes; }
                    break;
                case FuelState.Filling:
                    var plane = Crafts.Find(x => x.Id == t.Craft); var trip = plane is null ? null : FuelFor(plane);
                    if (plane is null || trip is null) { t.Craft = 0; t.State = FuelState.Idle; break; }
                    if (Lightning || (t.Left -= Tuning.Tick / Tuning.SecondsPerGameMinute) > 0) break;
                    plane.Fueled = true; plane.WantsFuel = trip.WantsFuel = false; plane.PumpWait = -1; t.Tank -= plane.Type.Tank; t.Craft = 0; t.State = FuelState.Idle; Earn(MoneyKind.Fuel, plane.Type.FuelProfit); Paid?.Invoke(plane.Pos, plane.Type.FuelProfit);
                    break;
                case FuelState.Returning: if (Roll(t)) { t.State = FuelState.Idle; if (Ground.Find(t.Depot) is { } d) t.Heading = Angle(d.Front); } else if (Ticks % 50 == 0 && NextToFuel(t) is { } urgent && t.Tank >= urgent.Type.Tank) t.State = FuelState.Idle; break;
                case FuelState.Refilling:
                    if (t.Leg < t.Path.Length) { Roll(t); break; }
                    if ((t.Left -= Tuning.Tick / Tuning.SecondsPerGameMinute) <= 0) { t.Tank = ExecutiveTuning.Tank; t.State = FuelState.Idle; }
                    break;
            }
        }
    }

    void Refill(FuelTruck t) { t.Left = ExecutiveTuning.RefillMinutes; var way = Vector2.Distance(t.Pos, BayOf(t)) > 4 ? FuelPath(t.Pos, BayOf(t)) : null; SetOff(t, way ?? [], FuelState.Refilling); }
    static void SetOff(FuelTruck t, Vector2[] path, FuelState s) { t.Path = path; t.Leg = 0; t.State = s; }

    /// <summary>Whoever leaves first is filled first.</summary>
    Craft? NextToFuel(FuelTruck me) => Crafts.Where(c => c.Type.Size > 0 && c.State == CraftState.Parked && !UsesPump(c.Type) && !FuelTrucks.Exists(o => o != me && o.Craft == c.Id) && FuelFor(c) is not null)
        .OrderBy(c => FuelFor(c)!.Next is { } m ? m.At + (m.Guess ? 60 : 0) : 0).ThenBy(c => c.Id).FirstOrDefault();

    /// <summary>Along roads where it can, over grass and across taxiways where it must, and never over a runway.</summary>
    Vector2[]? FuelPath(Vector2 from, Vector2 to)
    {
        int goal = CellAt(to), start = CellAt(from);
        float Cost(int c)
        {
            int x = c % Grounds.W, y = c / Grounds.W; if (Ground.StripAt(x, y) is not null || y >= Grounds.PublicRoad) return float.PositiveInfinity;
            if (Ground.ThingAt(x, y) is { } t && t.Kind is not (ThingKind.JetStand or ThingKind.LargeStand)) return float.PositiveInfinity;
            return Ground.ThingAt(x, y) is not null ? 4 : Ground[c] == Cover.Road ? 0.7f : Ground.Taxiable(c) ? 3.5f : 1.3f;
        }
        var way = Walkway([start], c => c == goal, Cost, true); if (way is null) return null;
        return [.. way.Skip(1).SkipLast(1).Select(Grounds.Mid), to];
    }

    /// <summary>Drives on. Off the taxiways it waits for planes that are about to come past.</summary>
    bool Roll(FuelTruck t)
    {
        if (t.Leg < t.Path.Length && !Ground.Taxiable(CellAt(t.Pos)))
        {
            int next = CellAt(t.Path[t.Leg]);
            if (Ground.Taxiable(next) && Crafts.Exists(c => c.Moves && Vector2.Distance(c.Pos, t.Path[t.Leg]) < 70 && c.Route.Skip(c.Along).Contains(next))) return false;
        }
        return Go(ref t.Pos, ref t.Heading, t.Path, ref t.Leg, ExecutiveTuning.TruckSpeed, 0.2f);
    }

    public string Describe(FuelTruck t)
    {
        string tank = $" {t.Tank / ExecutiveTuning.Tank * 100:F0}% full."; string who = Crafts.Find(c => c.Id == t.Craft) is { } c ? Trips.Find(x => x.Id == c.Trip)?.Name ?? Pilots.Find(p => p.Id == c.Pilot)?.Name ?? "a jet" : "a jet";
        return t.State switch { FuelState.Driving => $"On the way to {who}.", FuelState.Filling => Lightning ? $"Waiting beside {who} until the lightning has passed." : $"Filling up {who}. {MathF.Ceiling(t.Left):F0} minutes left.", FuelState.Returning => "Heading home.", FuelState.Refilling => t.Leg < t.Path.Length ? "Going home to fill its own tank." : $"Filling its own tank. {MathF.Ceiling(t.Left):F0} minutes left.", _ => "Ready." } + tank;
    }
}
