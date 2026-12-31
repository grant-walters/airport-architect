using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

public sealed partial class Party
{
    /// <summary>For jet guests: on their way out to the plane, and not in from it.</summary>
    public bool Departing;
    /// <summary>Driven between the terminal and the plane.</summary>
    public bool Cart;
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

    /// <summary>A point in the terminal, in metres right of its middle and back from it. The model's own axes.</summary>
    public static Vector2 In(Thing t, float right, float back) => t.Center + Right(t) * right - t.Front * back;
    static readonly Vector2 glassDoor = new(-0.1f, -4.8f), streetDoor = new(0.5f, 5.2f), waiting = new(-5.6f, -1.6f);
    Vector2 Outside(Thing t) => In(t, 0, -t.Def.H * Grounds.Cell / 2 - 1);

    /// <summary>The road tiles that touch the back of the terminal.</summary>
    IEnumerable<int> Curb(Thing t) { var back = t.Copy(); back.Rot = (t.Rot + 2) & 3; return back.FrontCells().Where(c => Ground[c] == Cover.Road); }

    double WalkMinutes(Vector2[] path, bool cart) { float d = 0; for (int i = 1; i < path.Length; i++) d += Vector2.Distance(path[i - 1], path[i]); return d / (cart ? ExecutiveTuning.CartSpeed : FieldTuning.Walk) / Tuning.SecondsPerGameMinute; }
    Vector2[] ToPlaneFrom(Thing t, Craft c) => [In(t, waiting.X, waiting.Y), In(t, glassDoor.X, glassDoor.Y), .. WalkPath(Outside(t), BesideDoor(c))];
    /// <summary>At the foot of the steps, on the plane's left.</summary>
    static Vector2 BesideDoor(Craft c) { var f = new Vector2(MathF.Cos(c.Heading), MathF.Sin(c.Heading)); return c.Pos + new Vector2(f.Y, -f.X) * 3.2f + f * (c.Type.Size == 2 ? 9 : c.Type.Jet ? 3.4f : -2.3f); }

    bool SendRide(Trip t, bool brings)
    {
        if (Terminal is not { } home) return false; var gates = Curb(home).ToHashSet(); if (gates.Count == 0) return false;
        if (Walkway(townEnd, gates.Contains, RoadCost, false) is not { } way) return false;
        var path = RoadPath(way); Rides.Add(new Ride { Trip = t.Id, Paint = t.Paint, Brings = brings, Path = path, Pos = path[0] }); return true;
    }

    /// <summary>After landing, guests go to the terminal and wait there for a car. False if there is no terminal, and they use the shed.</summary>
    bool WelcomeGuests(Trip t, Craft c)
    {
        if (!t.Jet) return false; if (t.MovingIn) return true;
        if (!TerminalOpen || !SendRide(t, false)) return false;
        bool cart = Terminal!.Open("car"); var path = ToPlaneFrom(Terminal, c).Reverse().ToArray();
        Parties.Add(new Party { Trip = t.Id, Size = t.People, State = PartyState.Entering, Pos = path[0], Path = path, Cart = cart }); return true;
    }

    /// <summary>Sends a car with the guests, who wait inside until their plane is ready. False if they use the shed instead.</summary>
    bool BringGuests(Trip t, Slot m, Craft craft)
    {
        if (!t.Jet || !TerminalOpen) return false;
        if (Now < m.At - 38 || craft.State != CraftState.Parked || craft.Trip != 0 && craft.Trip != t.Id) return true;
        if (!SendRide(t, true)) return false;
        craft.Trip = t.Id; t.Craft = craft.Id; craft.PumpWait = -1; Parties.Add(new Party { Trip = t.Id, Size = t.People, State = PartyState.Driving, Departing = true }); return true;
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
                if (p is { State: PartyState.Driving } && home is not null) { p.State = PartyState.Entering; p.Pos = In(home, streetDoor.X, home.Def.H * Grounds.Cell / 2); p.Path = [In(home, streetDoor.X, streetDoor.Y), In(home, waiting.X, waiting.Y)]; p.Leg = 0; }
            }
            else if (p is { State: PartyState.Lounge } && home is not null) { p.State = PartyState.Exiting; p.Path = [In(home, streetDoor.X, streetDoor.Y), In(home, streetDoor.X, home.Def.H * Grounds.Cell / 2)]; p.Leg = 0; continue; }
            else if (p is not null && home is not null) continue;
            r.State = RideState.Going; r.Leg = 0; var gates = home is null ? [] : Curb(home).ToList();
            r.Path = gates.Count > 0 && Walkway(gates, c => c == townEnd[0], RoadCost, false) is { } way ? RoadPath(way) : [r.Pos];
        }
        for (int i = Parties.Count - 1; i >= 0; i--)
        {
            var p = Parties[i]; if (p.State < PartyState.Lounge) continue;
            if (Terminal is not { } home) { Parties.RemoveAt(i); continue; }
            if (p.State == PartyState.Lounge)
            {
                if (InLounge > Seats && Trips.Find(t => t.Id == p.Trip) is { } standing) standing.NoSeat = true;
                if (p.Departing && Ticks % 10 == 0) MaybeBoard(p, home); continue;
            }
            if (!Go(ref p.Pos, ref p.Heading, p.Path, ref p.Leg, p.Cart ? ExecutiveTuning.CartSpeed : FieldTuning.Walk, 0.5f)) continue;
            if (p.State == PartyState.Entering) { p.State = PartyState.Lounge; p.Cart = false; } else Parties.RemoveAt(i);
        }
    }

    /// <summary>Guests go out once the plane is fueled and it is nearly time.</summary>
    void MaybeBoard(Party p, Thing home)
    {
        if (Trips.Find(t => t.Id == p.Trip) is not { State: TripState.Booked, Next: { Landing: false } m } t || Crafts.Find(c => c.Id == t.Craft) is not { } c || m.At > Now + FieldTuning.WaitAboard) { p.Departing = false; SendRide(new Trip { Id = p.Trip }, false); return; }
        bool cart = home.Open("car"); var path = ToPlaneFrom(home, c); if (Now < m.At - WalkMinutes(path, cart) - ExecutiveTuning.BoardEarly || c.State != CraftState.Parked) return;
        if (t.WantsFuel && !c.Fueled && !UsesPump(c.Type) && Now < m.At + 5) return;
        p.State = PartyState.ToPlane; p.Cart = cart; p.Path = path; p.Leg = 0; p.Pos = path[0];
    }

    [JsonIgnore] bool JetsQuiet => Rides.Count == 0 && !FuelTrucks.Exists(t => t.State is not FuelState.Idle) && !Impatient.Any();

    /// <summary>Why a terminal, depot or jet hangar can't be moved or taken away just now, or null.</summary>
    string? InUse(Thing t) => t.Kind switch
    {
        ThingKind.Terminal => Parties.Exists(p => p.State >= PartyState.Lounge || p.Departing) || Rides.Count > 0 ? "Guests are using it." : Jobs.Exists(j => j.Kind == JobKind.Room) ? "Builders are at work inside." : null,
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
