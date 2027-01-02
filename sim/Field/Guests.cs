using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

public sealed partial class Party
{
    /// <summary>For jet guests: on their way out to the plane, and not in from it.</summary>
    public bool Departing;
    /// <summary>Driven between the terminal and the plane.</summary>
    public bool Cart;
    /// <summary>The room they wait in, or are on their way to.</summary>
    public int Room;
    /// <summary>Where along their way they get into the car, or out of it. 0 if they don't.</summary>
    public int Swap;
}

public enum RideState { Coming, Waiting, Going }

/// <summary>A car that brings jet guests to the terminal, or takes them into town.</summary>
public sealed class Ride
{
    public int Trip, Paint; public bool Brings; public RideState State; public Vector2 Pos; public float Heading; public Vector2[] Path = []; public int Leg;
}

/// <summary>What happens to jet guests on the ground: car, terminal, plane, and the same the other way round.</summary>
public sealed partial class Aerodrome
{
    public List<Ride> Rides = [];

    static double WalkMinutes(Vector2[] path, int swap) { double d = 0; for (int i = 1; i < path.Length; i++) d += Vector2.Distance(path[i - 1], path[i]) / (swap > 0 && i >= swap ? ExecutiveTuning.CartSpeed : FieldTuning.Walk); return d / Tuning.SecondsPerGameMinute; }

    /// <summary>
    /// The way between a room in the terminal and somewhere on the field, through doors and round the furniture. With the covered car door in use,
    /// guests walk to it and are driven from there: that is where the path has its swap.
    /// </summary>
    (Vector2[] path, int swap) Between(Thing home, int room, Vector2 to, bool car, Vector2? start = null)
    {
        var r = Report!; var from = start ?? SpotIn(home, room); if (r.Map is not { } m) return ([from, to], 0); int at = m.Near(from); var pts = new List<Vector2>(); int swap = 0;
        if (car && r.Car is { } door)
        {
            var (a, b) = door.Sides; if (home.Hall![a.x, a.y] != 0) (a, b) = (b, a); int inner = m.At(b), outer = m.At(a);
            if (m.Way(at, i => i == inner, null, true) is { } walk) { pts.AddRange(m.Points(walk)); pts.Add(m.Mid(outer)); swap = pts.Count - 1; at = outer; }
        }
        int goal = m.Holds(to) ? m.Near(to) : -1; var way = goal >= 0 ? m.Way(at, i => i == goal) : null;
        if (way is not null) { pts.AddRange(m.Points(way).Skip(pts.Count > 0 ? 1 : 0)); pts.Add(to); return ([.. pts], swap); }
        // Past the last wall, the rest goes over the tiles of the field.
        way = m.Way(at, m.Leaves, i => Vector2.Distance(m.Mid(i), to)); if (way is null) { if (pts.Count == 0) pts.Add(from); pts.Add(to); return ([.. pts], swap); }
        pts.AddRange(m.Points(way).Skip(pts.Count > 0 ? 1 : 0)); pts.AddRange(WalkPath(pts[^1], to).Skip(1)); return ([.. pts], swap);
    }
    (Vector2[] path, int swap) ToPlaneFrom(Thing home, int room, Craft c) => Between(home, room, BesideDoor(c), true);

    /// <summary>Where guests stand and walk to in a room, in the middle of its seats.</summary>
    Vector2 SpotIn(Thing home, int room)
    {
        if (Report is not { Map: { } m } r) return home.Center; if (r.Spots.TryGetValue(room, out int i)) return m.Mid(i);
        return r.Spots.Count > 0 ? m.Mid(r.Spots.Values.First()) : m.All.Where(i => m.Inside(i) && m.Free(i)).Select(m.Mid).FirstOrDefault(home.Center);
    }

    /// <summary>
    /// Which room a group waits in. Guests who expect the best like a room of their own, others leave those free. If no room has space for all of them,
    /// they take the one with the most seats left. A private room is for one group, so others only join them there when nothing else has space.
    /// </summary>
    public int RoomFor(Party p)
    {
        if (Report is not { } r || Terminal?.Hall is not { } h || r.Holds.Count == 0) return 0; int expects = Trips.Find(t => t.Id == p.Trip)?.Type.Expects ?? 0;
        string[] likes = expects >= 4 ? ["private", "quiet", "lounge"] : expects == 3 ? ["quiet", "lounge", "private"] : ["lounge", "quiet", "private"];
        int Left(int room) => r.Holds[room] - Parties.Where(o => o != p && o.Room == room && o.State is (PartyState.Lounge or PartyState.Entering)).Sum(o => o.Size);
        int Rank(int k) => Left(k) < p.Size ? 9 : h.Room(k)!.Kind == "private" && NotAlone(p, k) ? 8 : Array.IndexOf(likes, h.Room(k)!.Kind);
        return r.Holds.Keys.OrderBy(Rank).ThenByDescending(k => Left(k) >= p.Size && r.Spacious.Contains(k)).ThenByDescending(Left).ThenBy(k => k).First();
    }

    bool NotAlone(Party p, int room) => Parties.Exists(o => o != p && o.Room == room && o.State is (PartyState.Lounge or PartyState.Entering));

    /// <summary>At the foot of the steps, on the plane's left.</summary>
    static Vector2 BesideDoor(Craft c) { var f = new Vector2(MathF.Cos(c.Heading), MathF.Sin(c.Heading)); return c.Pos + new Vector2(f.Y, -f.X) * 3.2f + f * (c.Type.Size == 2 ? 9 : c.Type.Jet ? 3.4f : -2.3f); }

    bool SendRide(Trip t, bool brings)
    {
        if (Terminal is null || Report is not { Curb: >= 0 and var gate }) return false;
        if (Walkway(townEnd, c => c == gate, RoadCost, false) is not { } way) return false;
        var path = RoadPath(way); Rides.Add(new Ride { Trip = t.Id, Paint = t.Paint, Brings = brings, Path = path, Pos = path[0] }); return true;
    }

    /// <summary>After landing, guests go to the terminal and wait there for a car. False if there is no terminal, and they use the shed.</summary>
    bool WelcomeGuests(Trip t, Craft c)
    {
        if (!t.Jet) return false; if (t.MovingIn) return true;
        if (!TerminalOpen || !SendRide(t, false)) return false;
        var p = new Party { Trip = t.Id, Size = t.People, State = PartyState.Entering }; p.Room = RoomFor(p); var (path, swap) = ToPlaneFrom(Terminal!, p.Room, c);
        p.Path = [.. path.Reverse()]; p.Pos = p.Path[0]; p.Cart = swap > 0; p.Swap = swap > 0 ? path.Length - swap : 0; Parties.Add(p); return true;
    }

    /// <summary>Sends a car with the guests, who wait inside until their plane is ready. False if they use the shed instead.</summary>
    bool BringGuests(Trip t, Slot m, Craft craft)
    {
        if (!t.Jet || !TerminalOpen) return false;
        if (Now < m.At - 38 || craft.State != CraftState.Parked || craft.Trip != 0 && craft.Trip != t.Id) return true;
        if (!SendRide(t, true)) return false;
        craft.Trip = t.Id; t.Craft = craft.Id; craft.PumpWait = -1; Parties.Add(new Party { Trip = t.Id, Size = t.People, State = PartyState.Driving, Departing = true }); Forget(t); return true;
    }

    void StepGuests()
    {
        for (int i = Rides.Count - 1; i >= 0; i--)
        {
            var r = Rides[i]; var p = Parties.Find(p => p.Trip == r.Trip && p.Departing == r.Brings);
            if (r.State != RideState.Waiting && !Go(ref r.Pos, ref r.Heading, r.Path, ref r.Leg, ExecutiveTuning.RideSpeed, 0.35f)) continue;
            if (r.State == RideState.Going) { Rides.RemoveAt(i); continue; }
            r.State = RideState.Waiting; var home = Terminal;
            if (r.Brings)
            {
                if (p is { State: PartyState.Driving } && home is not null) { p.State = PartyState.Entering; p.Room = RoomFor(p); p.Pos = r.Pos; p.Path = [.. Between(home, p.Room, r.Pos, false).path.Reverse()]; p.Leg = 0; }
            }
            else if (p is { State: PartyState.Lounge } && home is not null) { p.State = PartyState.Exiting; p.Path = Between(home, p.Room, r.Pos, false).path; p.Leg = 0; continue; }
            else if (p is not null && home is not null) continue;
            r.State = RideState.Going; r.Leg = 0; int here = CellAt(r.Pos);
            r.Path = Ground[here] == Cover.Road && Walkway([here], c => c == townEnd[0], RoadCost, false) is { } way ? RoadPath(way) : [r.Pos];
        }
        for (int i = Parties.Count - 1; i >= 0; i--)
        {
            var p = Parties[i]; if (p.State < PartyState.Lounge) continue;
            if (Terminal is not { } home) { Parties.RemoveAt(i); continue; }
            if (p.State == PartyState.Lounge)
            {
                if (InLounge > Seats && Trips.Find(t => t.Id == p.Trip) is { } standing) standing.NoSeat = true;
                if (Report is { } r && r.Holds.TryGetValue(p.Room, out int holds) && GuestsIn(p.Room) > holds && Trips.Find(t => t.Id == p.Trip) is { } packed) packed.Packed = true;
                if (p.Departing && Ticks % 10 == 0) MaybeBoard(p, home); continue;
            }
            if (p.Swap > 0 && p.Leg >= p.Swap) { p.Cart = !p.Cart; p.Swap = 0; }
            if (!Go(ref p.Pos, ref p.Heading, p.Path, ref p.Leg, p.Cart ? ExecutiveTuning.CartSpeed : FieldTuning.Walk, 0.5f)) continue;
            if (p.State == PartyState.Entering) { p.State = PartyState.Lounge; p.Cart = false; Settle(p, home); } else Parties.RemoveAt(i);
        }
    }

    /// <summary>A group takes its place in a room: that is when one notices how large it is, and when the carpet gets dirty.</summary>
    void Settle(Party p, Thing home)
    {
        if (Report?.Spacious.Contains(p.Room) == true && !NotAlone(p, p.Room) && Trips.Find(t => t.Id == p.Trip) is { } t) t.Spacious = true; if (home.Hall is not { } h) return;
        float sum = 0; int n = 0; for (int i = 0; i < h.Squares.Length; i++) if (h.Squares[i] == p.Room) { sum += HallPlan.Now.Floors[h.Floors[i]].Clean; n++; } if (n > 0) Cleaning += sum / n * p.Size;
    }

    /// <summary>Guests go out once the plane is fueled and it is nearly time.</summary>
    void MaybeBoard(Party p, Thing home)
    {
        if (Trips.Find(t => t.Id == p.Trip) is not { State: TripState.Booked, Next: { Landing: false } m } t || Crafts.Find(c => c.Id == t.Craft) is not { } c || m.At > Now + FieldTuning.WaitAboard) { p.Departing = false; SendRide(new Trip { Id = p.Trip }, false); return; }
        var (path, swap) = ToPlaneFrom(home, p.Room, c); if (Now < m.At - WalkMinutes(path, swap) - ExecutiveTuning.BoardEarly || c.State != CraftState.Parked) return;
        if (t.WantsFuel && !c.Fueled && !UsesPump(c.Type) && Now < m.At + 5) return;
        p.State = PartyState.ToPlane; p.Swap = swap; p.Path = path; p.Leg = 0; p.Pos = path[0];
    }

    [JsonIgnore] bool JetsQuiet => Rides.Count == 0 && !FuelTrucks.Exists(t => t.State is not FuelState.Idle) && !Impatient.Any();

    /// <summary>Why a terminal, depot or jet hangar can't be moved or taken away just now, or null.</summary>
    string? InUse(Thing t) => t.Kind switch
    {
        ThingKind.Terminal => Parties.Exists(p => p.State >= PartyState.Lounge || p.Departing) || Rides.Count > 0 ? "Guests are using it." : Jobs.Exists(j => j.Kind == JobKind.Hall) ? "Builders are at work inside." : null,
        ThingKind.FuelDepot => FuelTrucks.Exists(f => f.Depot == t.Id && f.State != FuelState.Idle) ? "Its trucks are out." : null,
        ThingKind.JetHangar => Pilots.Exists(p => p.Home == t.Id) ? "Jet owners lease space in it. End their leases first." : null,
        _ => null,
    };

    // ---- Where planes stand ----

    /// <summary>Where a plane stands on this place. A jet hangar holds several side by side.</summary>
    Vector2 ParkPoint(Thing t, Craft c)
    {
        if (t.Kind != ThingKind.JetHangar) return t.Center; int bay = Pilots.Find(p => p.Id == c.Pilot)?.Bay ?? 0;
        return t.Center + Right(t) * ((bay + c.Type.Size / 2f - Bays / 2f) * 2 * Grounds.Cell);
    }
    /// <summary>Just inside its open side, in line with where the plane stands.</summary>
    Vector2 DoorPoint(Thing t, Craft c) => ParkPoint(t, c) + t.Front * (t.Def.H * Grounds.Cell / 2 - Grounds.Cell * 0.25f);
    /// <summary>On wide places planes use the middle of the open side, so their wings stay inside the lines.</summary>
    IEnumerable<int> MiddleOfFront(Thing t) { var all = t.FrontCells().ToList(); return t.Kind is ThingKind.JetStand or ThingKind.LargeStand ? all.Skip((all.Count - 1) / 2).Take(all.Count % 2 == 0 ? 2 : 1) : all; }
}
