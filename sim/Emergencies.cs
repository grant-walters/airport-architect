using System.Numerics;

namespace AirportSim;

public enum FireKind : byte { EngineFire, FuelSpill }
public enum FireStage : byte { Coming, Burning, Out, Done }

/// <summary>One fire or spill. At most one is planned for a day.</summary>
public sealed class Fire
{
    public FireKind Kind;
    public FireStage Stage;
    public int Flight;
    public Vector2 At;
    public double StartedAt, FirstTruckAt = -1, OutAt = -1;
    public float WorkLeft = Tuning.FireFightSeconds, Timer, Cost;
    /// <summary>Help took so long that people were hurt.</summary>
    public bool Hurt;
}

public enum TruckState : byte { Ready, Driving, Working, Returning }

public sealed class FireTruck
{
    public int Id;
    public Vector2 Pos, Home, Face = new(0, -1);
    public TruckState State;
    public readonly List<Vector2> Route = [];
}

/// <summary>Where a fire truck drives: out to the apron edge, then straight across to the trouble.</summary>
public static class FireRoute
{
    const float ApronEdge = -76;
    public static Vector2 RunwayMiddle(bool longRunway) => new((Airfield.RunwayWest + Airfield.RunwayEast(longRunway)) / 2, Airfield.RunwayY);

    public static Vector2[] To(Vector2 from, Vector2 target) => target.Y <= ApronEdge && from.Y <= ApronEdge ? [target] : target.Y > ApronEdge
        ? [new(from.X, ApronEdge), new(target.X, ApronEdge), target]
        : [new(from.X, ApronEdge), target];

    /// <summary>Game minutes from a station to the middle of the runway, which is what an inspector measures.</summary>
    public static float ResponseMinutes(Vector2 station, bool longRunway)
    {
        float d = 0; var at = station;
        foreach (var p in To(station, RunwayMiddle(longRunway))) { d += Vector2.Distance(at, p); at = p; }
        return d / Tuning.FireTruckSpeed / Tuning.SecondsPerGameMinute;
    }
}

public sealed partial class Simulation
{
    /// <summary>The fire planned for today, if there is one.</summary>
    public Fire? Emergency { get; private set; }
    public readonly List<FireTruck> FireTrucks = [];
    bool emergenciesOn;
    public bool EmergencyNow => Emergency is { Stage: FireStage.Burning or FireStage.Out };
    Vector2? FireAt => Emergency?.At;

    /// <summary>A spill beside this parked plane has stopped all work on it.</summary>
    bool OnFire(Flight f) => EmergencyNow && Emergency!.Kind == FireKind.FuelSpill && Emergency.Flight == f.Index;
    bool BurningNow(Flight f) => EmergencyNow && Emergency!.Kind == FireKind.EngineFire && Emergency.Flight == f.Index;

    /// <summary>Airliners may only use the runway while enough fire trucks stand ready.</summary>
    bool FireCovered(Flight f) => !emergenciesOn || f.Plan.Type.FireRating == 0
        || FireTrucks.Count(t => t.State == TruckState.Ready) >= Math.Min(f.Plan.Type.FireRating, Layout.FireCover);

    void SetUpEmergencies(int seed, bool on)
    {
        emergenciesOn = on;
        SyncFireTrucks();
        if (!on) return;
        // Its own random numbers, so turning emergencies on changes nothing else about the day.
        var rng = new Random(seed * 7919 + 13);
        var airliners = Flights.Where(f => !f.Plan.Private).ToList();
        if (airliners.Count < 2 || rng.NextDouble() > Tuning.EmergencyChance) return;
        Emergency = new Fire { Kind = rng.NextDouble() < 0.5 ? FireKind.EngineFire : FireKind.FuelSpill, Flight = airliners[rng.Next(airliners.Count)].Index };
    }

    /// <summary>For tests and screenshots: makes something happen to a chosen flight.</summary>
    public void PlanFire(FireKind kind, int flight) { emergenciesOn = true; Emergency = new Fire { Kind = kind, Flight = flight }; }

    void SyncFireTrucks()
    {
        int want = Layout.FireCover;
        if (Layout.FireStation is { } station)
            foreach (var t in FireTrucks)
            {   // the station may have been moved
                var home = station + new Vector2(-5.2f + t.Id % 3 * 5.2f, t.Id / 3 * 2f);
                if (t.Home == home) continue;
                t.Home = home; if (t.State == TruckState.Ready) t.Pos = home; else if (t.State == TruckState.Returning) Send(t, home, TruckState.Returning);
            }
        while (FireTrucks.Count < want)
        {
            int n = FireTrucks.Count;
            var home = Layout.FireStation!.Value + new Vector2(-5.2f + n % 3 * 5.2f, n / 3 * 2f);
            FireTrucks.Add(new FireTruck { Id = n, Home = home, Pos = home });
        }
        for (int i = FireTrucks.Count - 1; i >= 0 && FireTrucks.Count > want; i--)
            if (FireTrucks[i].State == TruckState.Ready) FireTrucks.RemoveAt(i);
    }

    /// <summary>True while this landing plane should stop because its engine is burning.</summary>
    bool BurnsOnRunway(Plane p)
    {
        if (Emergency is not { Kind: FireKind.EngineFire } e || e.Flight != p.Flight.Index || e.Stage == FireStage.Done) return false;
        if (e.Stage == FireStage.Coming && (p.Height > 0 || p.Pos.X < EastLink - 190)) return false;
        if (e.Stage == FireStage.Coming) StartFire(e);
        e.At = p.Pos;
        return true;
    }

    /// <summary>Called as fueling starts.</summary>
    void MaybeSpill(Flight f)
    {
        if (Emergency is not { Kind: FireKind.FuelSpill, Stage: FireStage.Coming } e || e.Flight != f.Index) return;
        e.At = FuelSpot(f.Plan.Stand) + new Vector2(5, 0);
        StartFire(e);
    }

    void StartFire(Fire e) { e.Stage = FireStage.Burning; e.StartedAt = Time; }

    void StepEmergencies()
    {
        if (Ticks % 50 == 0) SyncFireTrucks();
        foreach (var t in FireTrucks) DriveTruck(t);
        if (Emergency is not { } e || !EmergencyNow) return;
        double burning = (Time - e.StartedAt) / Tuning.SecondsPerGameMinute;
        if (e.Stage == FireStage.Burning)
        {
            // The first two trucks go. Any others stay to cover the runway.
            if (burning > 0.4)
                for (int i = 0; i < FireTrucks.Count && FireTrucks.Count(t => t.State is TruckState.Driving or TruckState.Working) < 2; i++)
                    if (FireTrucks[i].State is TruckState.Ready or TruckState.Returning) Send(FireTrucks[i], e.At + Aside(FireTrucks[i], e), TruckState.Driving);
            int working = FireTrucks.Count(t => t.State == TruckState.Working);
            if (working > 0 && e.FirstTruckAt < 0) e.FirstTruckAt = Time;
            e.WorkLeft -= working * Tuning.Tick;
            if (e.WorkLeft > 0 && burning < Tuning.FireBurnsOutMinutes) return;
            e.Stage = FireStage.Out; e.OutAt = Time; e.Timer = 10;
            double waited = ResponseTime(e);
            e.Hurt = waited > Tuning.FireResponseMinutes * 2.4;
            e.Cost = 800 + (float)waited * Tuning.FireCostPerMinute * (e.Kind == FireKind.EngineFire ? 1 : 0.6f) + (e.Hurt ? 12_000 : 0);
            return;
        }
        e.Timer -= Tuning.Tick;
        if (e.Timer > 0) return;
        e.Stage = FireStage.Done;
        foreach (var t in FireTrucks) if (t.State != TruckState.Ready) Send(t, t.Home, TruckState.Returning);
    }

    Vector2 Aside(FireTruck t, Fire e) => e.Kind == FireKind.EngineFire
        ? new(-8 + t.Id % 2 * 16, 24)       // on the grass side of the burning plane
        : new(-4 + t.Id % 2 * 7, -22);

    static void Send(FireTruck t, Vector2 to, TruckState state)
    {
        t.State = state; t.Route.Clear();
        if (state == TruckState.Returning) { var way = FireRoute.To(t.Home, t.Pos); Array.Reverse(way); t.Route.AddRange(way.Skip(1)); t.Route.Add(t.Home); }
        else t.Route.AddRange(FireRoute.To(t.Pos, to));
    }

    static void DriveTruck(FireTruck t)
    {
        if (t.Route.Count == 0) return;
        float left = (t.State == TruckState.Returning ? 9 : Tuning.FireTruckSpeed) * Tuning.Tick;
        while (left > 0 && t.Route.Count > 0)
        {
            var d = t.Route[0] - t.Pos; float len = d.Length();
            if (len > 0.01f) t.Face = Vector2.Normalize(t.Face * 0.75f + d / len * 0.25f + new Vector2(1e-4f, 0));
            if (len <= left) { t.Pos = t.Route[0]; t.Route.RemoveAt(0); left -= len; } else { t.Pos += d / len * left; left = 0; }
        }
        if (t.Route.Count > 0) return;
        if (t.State == TruckState.Returning) { t.State = TruckState.Ready; t.Face = new(0, -1); } else t.State = TruckState.Working;
    }

    double ResponseTime(Fire e) => ((e.FirstTruckAt >= 0 ? e.FirstTruckAt : e.OutAt >= 0 ? e.OutAt : Time) - e.StartedAt) / Tuning.SecondsPerGameMinute;

    string FireHeadline()
    {
        var e = Emergency!; string code = Flights[e.Flight].Plan.Code;
        string what = e.Kind == FireKind.EngineFire ? $"{code} has an engine fire on the runway" : $"Fuel spill at {code}, stand {Flights[e.Flight].Plan.Stand + 1}";
        if (e.Stage == FireStage.Out) return what + ". It is out, and the area is being checked";
        return what + (FireTrucks.Count == 0 ? ". There are no fire trucks" : FireTrucks.Exists(t => t.State == TruckState.Working) ? ". Fire trucks are on it" : ". Fire trucks are on the way");
    }

    void WhyFire(List<Link> links)
    {
        var e = Emergency!;
        if (e.Stage == FireStage.Out) { links.Add(new("The fire crew is checking that it is safe.", e.At)); return; }
        if (FireTrucks.Count == 0) { links.Add(new("The airport has no fire trucks, so everyone is waiting for the city's.", e.At)); return; }
        var near = FireTrucks.Where(t => t.State != TruckState.Ready).MinBy(t => Vector2.Distance(t.Pos, e.At)) ?? FireTrucks[0];
        links.Add(new(near.State == TruckState.Working ? "Fire trucks are dealing with it." : "Fire trucks are on the way.", near.Pos));
        if (Layout.FireStation is { } s && FireRoute.ResponseMinutes(s, Layout.LongRunway) is var m && m > Tuning.FireResponseMinutes)
            links.Add(new($"The station is far away: about {Min(m)} to the middle of the runway.", s));
    }

    string FireReport()
    {
        var e = Emergency!; string code = Flights[e.Flight].Plan.Code;
        string what = e.Kind == FireKind.EngineFire ? $"Engine fire on {code}" : $"Fuel spill at {code}";
        if (e.OutAt < 0) return what + ", not over yet";
        return $"{what}: {(e.FirstTruckAt < 0 ? "no fire truck came" : $"first truck there in {Min(ResponseTime(e))}")}. {(e.Hurt ? "People were hurt" : "Nobody was hurt")}";
    }
}
