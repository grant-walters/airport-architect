using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

public enum JobKind { Build, Move, Remove, Surface, Clear, NewStrip, Extend, Pave, Desk, Room, Lights, Beam, Hall }

/// <summary>Something builders have been asked to do. It is paid for when ordered.</summary>
public sealed class Work
{
    public int Id; public JobKind Kind;
    public float Hours, HoursLeft; public int Cost, Crew = 2;
    /// <summary>For buildings: what goes up, or where it moves to.</summary>
    public Thing? Thing;
    /// <summary>For paving: tiles in the order they get done, and what they become. Each opens as soon as it's finished.</summary>
    public List<int> Tiles = []; public Cover To; public int Done;
    /// <summary>For runways: the runway worked on, what it becomes, and which sections, in order.</summary>
    public int Strip; public Strip? After; public List<int> Sections = [];
    /// <summary>Only in saves from before players shaped their terminals: which room was being built.</summary>
    public string Room = "";
    /// <summary>Why nobody is working on it, or empty.</summary>
    public string Why = "";
    [JsonIgnore] public bool Started => HoursLeft < Hours;
    [JsonIgnore] public float Progress => Hours <= 0 ? 1 : 1 - HoursLeft / Hours;
    [JsonIgnore] public bool NeedsClosedRunway => Kind is JobKind.Pave or JobKind.Extend or JobKind.Lights;
}

public enum BuilderState { Idle, Driving, Working }

/// <summary>A builder truck and the two builders who come with it.</summary>
public sealed class Truck
{
    public int Id, Job, Strip; public BuilderState State; public Vector2 Pos; public float Heading; public Vector2[] Path = []; public int Leg;
    public Vector2 Site; public float WalkLeft;
    /// <summary>It waits for a runway to come free, and whether it is just now moving aside for a plane.</summary>
    public bool Waits, Aside;
}

public sealed partial class Aerodrome
{
    public List<Work> Jobs = [];
    public List<Truck> Trucks = [];

    Vector2 TruckHome(int n) => Shed.Center + new Vector2(Grounds.Cell * 1.4f + n % 3 * 4, -2 + n / 3 * 8);

    // ---- What may go where ----

    /// <summary>Tiles that ordered work has claimed already.</summary>
    bool Claimed(int x, int y) => Jobs.Exists(j => j.Kind is JobKind.Build or JobKind.Move or JobKind.Hall && j.Thing!.Covers(x, y) || j.Kind == JobKind.Surface && j.Tiles.Contains(Grounds.At(x, y)) || j.After is { } s && s.Near(x, y));

    public string? CantPlace(Thing t, int ignore = 0)
    {
        if (t.Kind == ThingKind.Terminal && (Terminal is { } had && had.Id != ignore || ignore == 0 && HallJob is not null)) return "You can have one terminal for now.";
        if (Trial && ignore == 0 && t.Kind == ThingKind.TieDown && Ground.Things.Count(o => o.Kind == ThingKind.TieDown && o.Pilot == 0) + Jobs.Count(j => j.Kind == JobKind.Build && j.Thing!.Kind == ThingKind.TieDown) >= RangeTuning.TrialSpots) return "No more tie-downs in this trial.";
        foreach (int c in t.Cells())
        {
            if (t.X < 0 || t.Y < 0 || t.X + t.W > Grounds.W || t.Y + t.H > Grounds.H) return "Outside your land.";
            if (Taken(c % Grounds.W, c / Grounds.W, ignore) is { } why) return why;
        }
        return null;
    }
    /// <summary>Why nothing can be built on this tile, or null when it's free.</summary>
    public string? Taken(int x, int y, int ignore = 0)
    {
        if (!Grounds.In(x, y) || y >= Grounds.PublicRoad) return "Outside your land.";
        if (Ground.ThingAt(x, y) is { } o && o.Id != ignore) return $"Blocked by {(o.Kind == ThingKind.Shed ? "the" : "a")} {o.Def.Name.ToLowerInvariant()}.";
        if (Ground.Strips.Exists(s => s.Near(x, y))) return "Too close to the runway.";
        if (Ground[Grounds.At(x, y)] is var cover and not Cover.Grass) return cover == Cover.Road ? "Blocked by a road." : "Blocked by paving.";
        return Claimed(x, y) ? "Already planned here." : null;
    }

    /// <summary>Whether its open side touches what it needs, counting taxiways and roads that are ordered but not built yet.</summary>
    public bool WillReach(Thing t) => t.Def.Needs switch
    {
        "taxiway" => t.FrontCells().Any(c => Ground.Taxiable(c) || Jobs.Exists(j => j.Kind == JobKind.Surface && j.To != Cover.Road && j.Tiles.Contains(c))),
        "road" => t.FrontCells().Any(c => Ground[c] == Cover.Road || Jobs.Exists(j => j.Kind == JobKind.Surface && j.To == Cover.Road && j.Tiles.Contains(c))),
        _ => t.Hall is null || JudgeAt(t).Closed is null,
    };

    /// <summary>How long a typical landing keeps the runway, now or with these tiles added as taxiway. Changes nothing.</summary>
    public double LandingMinutes(List<int>? added = null)
    {
        var was = added?.Select(c => Ground[c]).ToList(); if (added is not null) foreach (int c in added) Ground[c] = Cover.DirtTaxiway;
        var (lead, takes) = RunwayMinutes(FieldPlane.All[0], true, Ground.Things.Find(t => t.Kind == ThingKind.TieDown && Ground.Lacks(t) is null)); double m = lead + takes;
        if (added is not null) for (int i = 0; i < added.Count; i++) Ground[added[i]] = was![i];
        return m;
    }

    /// <summary>The tiles of a drag that can become this surface.</summary>
    public (List<int> tiles, int cost, string? why) PlanSurface(IEnumerable<int> cells, Cover to)
    {
        var list = new List<int>(); string? why = null;
        foreach (int c in cells.Distinct())
        {
            int x = c % Grounds.W, y = c / Grounds.W;
            if (Ground[c] == to || to == Cover.DirtTaxiway && Ground[c] == Cover.Taxiway) continue;
            if (y >= Grounds.PublicRoad) why ??= "Outside your land.";
            else if (Ground.ThingAt(x, y) is not null) why ??= "Blocked by a building.";
            else if (Ground.StripAt(x, y) is not null) continue;       // taxiways may be dragged right onto the runway
            else if (Claimed(x, y)) why ??= "Already planned here.";
            else if (Ground[c] == Cover.Road || to == Cover.Road && Ground.Taxiable(c)) why ??= "Roads and taxiways can't cross.";
            else list.Add(c);
        }
        if (list.Count == 0) why ??= "Already built.";
        return (list, list.Sum(c => SurfaceCost(c, to)), why);
    }
    int SurfaceCost(int c, Cover to) => to switch { Cover.DirtTaxiway => FieldTuning.DirtTaxiCost, Cover.Taxiway => FieldTuning.PavedTaxiCost, _ => FieldTuning.RoadCost };

    public string? CantStrip(Strip s, int ignore = 0)
    {
        if (s.X < 1 || s.Y < 1 || s.X + s.W > Grounds.W - 1 || s.Y + s.H > Grounds.PublicRoad - 1) return "Outside your land.";
        if (ignore == 0 && Ground.Strips.Count + Jobs.Count(j => j.Kind == JobKind.NewStrip) >= 3) return "Limit reached: 3 runways.";
        int least = FieldPlane.All.Where(p => !p.Paved).Min(p => p.NeedsSections(false));
        if (s.Length < least) return $"A runway needs at least {least * Grounds.Cell:F0} metres.";
        for (int y = s.Y - 1; y <= s.Y + s.H; y++) for (int x = s.X - 1; x <= s.X + s.W; x++)
        {
            if (!Grounds.In(x, y)) continue; bool on = s.Covers(x, y);
            if (Ground.ThingAt(x, y) is { } t) return $"Too close to the {t.Def.Name.ToLowerInvariant()}.";
            if (Ground.Strips.Exists(o => o.Id != ignore && o.Near(x, y))) return "Runways can't touch or cross.";
            if (on && Ground[Grounds.At(x, y)] != Cover.Grass) return "Blocked by paving.";
            if (Jobs.Exists(j => j.Kind is JobKind.Build or JobKind.Move or JobKind.Hall && j.Thing!.Covers(x, y) || on && j.Kind == JobKind.Surface && j.Tiles.Contains(Grounds.At(x, y)) || j.After is { } a && a.Id != ignore && a.Near(x, y))) return "Already planned here.";
        }
        return null;
    }
    /// <summary>A new runway costs the same whether it is paved at once or later.</summary>
    public static int StripCost(Strip s) => s.Wide * (s.Length * FieldTuning.DirtRunwayCost + s.Paved.Sum(p => p) * FieldTuning.PavedRunwayCost);
    static float StripHours(Strip s) => s.Wide * (s.Length * FieldTuning.DirtRunwayHours + s.Paved.Sum(p => p) * FieldTuning.PavedRunwayHours);

    // ---- Ordering ----

    string? Order(Work j)
    {
        if (j.Cost > Money) return $"Not enough money: ${j.Cost:N0} needed.";
        j.Id = NextId++; j.HoursLeft = j.Hours; Earn(MoneyKind.Building, -j.Cost); Jobs.Add(j); GroundVersion++;
        return null;
    }

    public string? OrderThing(ThingKind kind, int x, int y, int rot)
    {
        var t = Thing.New(kind, x, y, rot); t.Id = NextId++;
        return CantPlace(t) ?? Order(new Work { Kind = JobKind.Build, Thing = t, Cost = t.Cost, Hours = t.Hours, Crew = t.Def.Crew });
    }

    /// <summary>Moving something costs builders half the time of building it, and no money.</summary>
    public string? OrderMove(int id, int x, int y, int rot)
    {
        if (Ground.Find(id) is not { } o) return "It's gone.";
        if (Jobs.Exists(j => j.Thing?.Id == id)) return "Work is already ordered.";
        if (o.Kind is ThingKind.Terminal or ThingKind.FuelDepot && InUse(o) is { } busy) return busy;
        var t = o.At(x, y, rot);
        return CantPlace(t, id) ?? Order(new Work { Kind = JobKind.Move, Thing = t, Hours = MathF.Max(0.5f, t.Hours / 2), Crew = t.Def.Crew });
    }

    public string? CantRemove(Thing t)
    {
        if (t.Kind == ThingKind.Shed) return "The office can't be sold.";
        if (InUse(t) is { } busy) return busy;
        if (Jobs.Exists(j => j.Thing?.Id == t.Id)) return "Work is already ordered.";
        if (t.Pilot != 0) return $"{Pilots.Find(p => p.Id == t.Pilot)?.Name} leases it. End the lease first.";
        if (Trips.Exists(b => b.State == TripState.Booked && b.Spot == t.Id) || Crafts.Exists(c => c.At == t.Id || c.Dest == t.Id)) return "A plane is using it.";
        return null;
    }
    public string? OrderRemove(Thing t) => CantRemove(t) ?? Order(new Work { Kind = JobKind.Remove, Thing = t.Copy(), Hours = MathF.Max(0.3f, t.Hours / 4), Crew = t.Def.Crew });

    public string? OrderSurface(IEnumerable<int> cells, Cover to)
    {
        var (tiles, cost, why) = PlanSurface(cells, to); if (tiles.Count == 0) return why;
        return Order(new Work { Kind = JobKind.Surface, Tiles = tiles, To = to, Cost = cost, Crew = Math.Min(8, 2 + tiles.Count / 6), Hours = tiles.Count * TileHours(to) });
    }
    public static float TileHours(Cover to) => to switch { Cover.DirtTaxiway => FieldTuning.DirtTaxiHours, Cover.Taxiway => FieldTuning.PavedTaxiHours, _ => FieldTuning.RoadHours };
    public string? OrderClear(IEnumerable<int> cells)
    {
        var list = cells.Distinct().Where(c => Ground[c] != Cover.Grass && c / Grounds.W < Grounds.PublicRoad && !Jobs.Exists(j => j.Tiles.Contains(c))).ToList();
        if (list.Count == 0) return "Nothing to remove here.";
        return Order(new Work { Kind = JobKind.Clear, Tiles = list, Crew = Math.Min(8, 2 + list.Count / 6), Hours = list.Count * FieldTuning.ClearHours });
    }
    public string? OrderStrip(Strip s, bool paved = false)
    {
        s.Paved = new byte[s.Length]; if (paved) Array.Fill(s.Paved, (byte)1);
        return CantStrip(s) ?? Order(new Work { Kind = JobKind.NewStrip, After = s, Strip = s.Id = NextId++, Cost = StripCost(s), Crew = 8, Hours = StripHours(s) });
    }

    /// <summary>The runway made longer at one end. New ground is dirt, unless it joins a runway that jets already use.</summary>
    public static Strip Longer(Strip s, int sections, bool atStart)
    {
        var a = s.Copy(); a.Length += sections; a.Paved = atStart ? [.. Fresh(s, sections), .. s.Paved] : [.. s.Paved, .. Fresh(s, sections)];
        if (atStart) { if (s.Upright) a.Y -= sections; else a.X -= sections; }
        return a;
    }
    public string? CantLengthen(Strip s, int sections, bool atStart) => sections < 1 ? "Drag away from the runway to make it longer." : Jobs.Exists(j => j.Strip == s.Id) ? "Work is already ordered on this runway." : CantStrip(Longer(s, sections, atStart), s.Id);
    public string? OrderLonger(Strip s, int sections, bool atStart)
    {
        if (CantLengthen(s, sections, atStart) is { } no) return no;
        if (Order(new Work { Kind = JobKind.Extend, Strip = s.Id, After = Longer(s, sections, atStart), Cost = LongerCost(s, sections), Crew = 8, Hours = LongerHours(s, sections) }) is { } poor) return poor;
        if (s.Closed == Closure.Open) Close(s, Closure.Nights); return null;      // at night, unless the player closes it sooner
    }

    public (int cost, float hours) PavePrice(Strip s) { int n = s.Paved.Count(p => p == 0) * s.Wide; return (n * FieldTuning.PavedRunwayCost, n * FieldTuning.PavedRunwayHours); }
    /// <summary>Paves what is still dirt. Builders only go on the runway while it is closed.</summary>
    public string? OrderPaving(Strip s, Closure how, double from = 0)
    {
        if (Jobs.Exists(j => j.Strip == s.Id)) return "Work is already ordered on this runway.";
        if (s.AllPaved) return "Already paved.";
        var (cost, hours) = PavePrice(s); var list = Enumerable.Range(0, s.Length).Where(i => s.Paved[i] == 0).ToList();
        if (Order(new Work { Kind = JobKind.Pave, Strip = s.Id, Sections = list, Cost = cost, Hours = hours, Crew = 8 }) is { } no) return no;
        Close(s, how, from); return null;
    }

    /// <summary>Hours of work a day a job gets with this closure and today's builders, for estimates.</summary>
    public double DoneAt(float hoursLeft, int crew, Closure how, double from)
    {
        double perHour = Math.Min(crew, Trucks.Count * FieldTuning.BuildersPerTruck), need = hoursLeft / Math.Max(1, perHour) * 60, at = Math.Max(Now, from);
        if (how != Closure.Nights) return at + need;
        double night = FieldTuning.NightWorkTo + 1440 - FieldTuning.NightWorkFrom;
        double start = Minute < FieldTuning.NightWorkTo ? Now : Math.Floor(Now / 1440) * 1440 + Math.Max(Minute, FieldTuning.NightWorkFrom);
        while (true) { double end = Math.Floor((start - FieldTuning.NightWorkTo) / 1440 + 1) * 1440 + FieldTuning.NightWorkTo; if (need <= end - start) return start + need; need -= end - start; start = end + 1440 - night; }
    }

    public void Close(Strip s, Closure how, double from = 0) { s.Closed = how; s.ClosedFrom = Math.Max(from, Now); GroundVersion++; }

    public string? OrderDesk() => Shed.Desk || Jobs.Exists(j => j.Kind == JobKind.Desk) ? "Already ordered." : Order(new Work { Kind = JobKind.Desk, Cost = 600, Hours = 3, Crew = 2 });

    public string? BuyTruck()
    {
        if (Trucks.Count >= FieldTuning.MaxTrucks) return $"Limit reached: {FieldTuning.MaxTrucks} trucks.";
        if (FieldTuning.TruckCost > Money) return $"Not enough money: ${FieldTuning.TruckCost:N0} needed.";
        Earn(MoneyKind.Building, -FieldTuning.TruckCost);
        Trucks.Add(new Truck { Id = NextId++, Pos = TruckHome(Trucks.Count) }); return null;
    }
    public string? SellTruck()
    {
        if (Trucks.Count <= 1) return "You need at least 1 truck.";
        var t = Trucks.FindLast(t => t.State == BuilderState.Idle); if (t is null) return "All trucks are working.";
        Trucks.Remove(t); Earn(MoneyKind.Returned, FieldTuning.TruckCost * FieldTuning.SellShare); return null;
    }

    /// <summary>Calls a job off. What hasn't been built yet is paid back.</summary>
    public void Withdraw(Work j)
    {
        Jobs.Remove(j); Earn(MoneyKind.Returned, MathF.Round(j.Cost * (1 - j.Progress)));
        if (j.NeedsClosedRunway && Ground.Strips.Find(s => s.Id == j.Strip) is { } s) s.Closed = Closure.Open;
        foreach (var t in Trucks.Where(t => t.Job == j.Id)) { t.Job = 0; t.State = BuilderState.Idle; }
        GroundVersion++; if (j.Kind == JobKind.Build && j.Thing!.Parks) Rehome(j.Thing.Id);
    }
    /// <summary>The place in line right behind the last of these jobs that is still there, or the front if all of them are done.</summary>
    public int Behind(IReadOnlyCollection<int> ahead) => Jobs.FindLastIndex(j => ahead.Contains(j.Id)) + 1;
    /// <summary>Takes a withdrawn job up again, as if it had never left its place in line. What was paid back is paid again.</summary>
    public void Resume(Work j, int place) { if (Jobs.Contains(j)) return; Earn(MoneyKind.Returned, -MathF.Round(j.Cost * (1 - j.Progress))); Jobs.Insert(Math.Clamp(place, 0, Jobs.Count), j); GroundVersion++; }
    /// <summary>Puts a job at this place in line, counting from 0. Trucks take jobs from the top.</summary>
    public void PutAt(Work j, int place) { if (Jobs.Remove(j)) Jobs.Insert(Math.Clamp(place, 0, Jobs.Count), j); }

    public string JobTitle(Work j) => j.Kind switch
    {
        JobKind.Build => j.Thing!.Def.Name, JobKind.Move => $"Move {j.Thing!.Def.Name.ToLowerInvariant()}", JobKind.Remove => $"Remove {j.Thing!.Def.Name.ToLowerInvariant()}",
        JobKind.Surface => $"{(j.To == Cover.Road ? "Road" : j.To == Cover.Taxiway ? "Paved taxiway" : "Dirt taxiway")}, {j.Tiles.Count} tiles", JobKind.Clear => $"Clear {j.Tiles.Count} tiles",
        JobKind.NewStrip => $"{(j.After!.AllPaved ? "Paved" : "Dirt")} runway, {j.After.Length * Grounds.Cell:F0} m", JobKind.Extend => $"Extend runway to {j.After!.Length * Grounds.Cell:F0} m", JobKind.Pave => $"Pave runway, {j.Sections.Count * Grounds.Cell:F0} m", JobKind.Hall => "Terminal changes", JobKind.Lights => "Runway lights", JobKind.Beam => "Landing beam", _ => "Front desk",
    };

    public int BuildersOn(Work j) => Trucks.Count(t => t.Job == j.Id && t.State == BuilderState.Working && t.WalkLeft <= 0) * FieldTuning.BuildersPerTruck;

    /// <summary>Where the work is going on right now.</summary>
    public Vector2 SiteOf(Work j) => j.Kind switch
    {
        JobKind.Build or JobKind.Move or JobKind.Remove or JobKind.Hall => j.Thing!.Center, JobKind.Desk => Shed.Center, JobKind.Beam => BeamSpot(Ground.Strips.Find(s => s.Id == j.Strip)!),
        JobKind.Lights => Ground.Strips.Find(s => s.Id == j.Strip) is { } l ? l.Section((int)((l.Length - 1) * j.Progress)) + new Vector2(-l.Along.Y, l.Along.X) * (l.Wide * Grounds.Cell / 2 + 5) : default,
        JobKind.Surface or JobKind.Clear => Grounds.Mid(j.Tiles[Math.Min(j.Done, j.Tiles.Count - 1)]),
        JobKind.Pave => Ground.Strips.Find(s => s.Id == j.Strip)!.Section(j.Sections[Math.Min(j.Done, j.Sections.Count - 1)]),
        JobKind.Extend => Ground.Strips.Find(s => s.Id == j.Strip) is { } s && j.After is { } a ? a.Section((a.X, a.Y) != (s.X, s.Y) ? (int)((a.Length - s.Length) * (1 - j.Progress)) : s.Length + (int)((a.Length - s.Length - 1) * j.Progress)) : default,
        _ => j.After!.Section((int)((j.After.Length - 1) * j.Progress)),
    };

    // ---- Working ----

    /// <summary>Why builders can't do anything on this job just now, or null.</summary>
    string? Blocked(Work j)
    {
        if (Lightning && j.Kind != JobKind.Desk && !(j.Kind == JobKind.Hall && j.Thing!.Hall!.Area == Terminal?.Hall?.Area)) return "Waiting for the thunderstorm to pass";
        switch (j.Kind)
        {
            case JobKind.Pave or JobKind.Extend or JobKind.Lights:
                var s = Ground.Strips.Find(s => s.Id == j.Strip)!;
                if (!s.ClosedAt(Now)) return s.Closed == Closure.Nights ? "Starts tonight, when the runway closes" : s.Closed == Closure.From ? $"Waiting for the runway to close {When(s.ClosedFrom)}" : "Waiting: the runway is open";
                return Crafts.Exists(c => c.Strip == s.Id) ? "Waiting for the last plane to leave the runway" : null;
            case JobKind.Surface or JobKind.Clear when Ground.Taxiable(j.Tiles[Math.Min(j.Done, j.Tiles.Count - 1)]):
                int tile = j.Tiles[Math.Min(j.Done, j.Tiles.Count - 1)];
                return Crafts.Exists(c => c.Moves && c.Route.Skip(c.Along).Contains(tile)) ? "Waiting for a plane to pass" : null;
            case JobKind.Move or JobKind.Remove:
                return Crafts.Exists(c => c.Dest == j.Thing!.Id) ? "Waiting for a plane to park" : null;
            default: return null;
        }
    }

    void StepWorks()
    {
        if (Ticks % 5 == 0) GiveOrders();
        foreach (var t in Trucks) StepTruck(t);
        busyTiles.Clear(); busyThings.Clear();
        for (int i = Jobs.Count - 1; i >= 0; i--)
        {
            var j = Jobs[i]; int n = Math.Min(j.Crew, BuildersOn(j)); if (n == 0) continue;
            if (j.Kind is JobKind.Surface or JobKind.Clear) busyTiles.Add(j.Tiles[Math.Min(j.Done, j.Tiles.Count - 1)]);
            if (j.Kind is JobKind.Move or JobKind.Remove) busyThings.Add(j.Thing!.Id);
            j.HoursLeft -= n * Tuning.Tick / Tuning.SecondsPerGameMinute / 60;
            Advance(j);
            if (j.HoursLeft <= 0) Finish(j);
        }
    }

    /// <summary>Opens the tiles and runway sections that are finished.</summary>
    void Advance(Work j)
    {
        int all = j.Kind == JobKind.Pave ? j.Sections.Count : j.Tiles.Count; if (all == 0) return;
        int now = Math.Min(all, (int)(all * j.Progress + 1e-4f)); if (j.HoursLeft <= 0) now = all;
        for (; j.Done < now; j.Done++)
        {
            if (j.Kind == JobKind.Pave) Ground.Strips.Find(s => s.Id == j.Strip)!.Paved[j.Sections[j.Done]] = 1;
            else Ground[j.Tiles[j.Done]] = j.Kind == JobKind.Clear ? Cover.Grass : j.To;
            GroundVersion++;
        }
    }

    void Finish(Work j)
    {
        Jobs.Remove(j); GroundVersion++;
        foreach (var t in Trucks.Where(t => t.Job == j.Id)) { t.Job = 0; t.State = BuilderState.Idle; }
        switch (j.Kind)
        {
            case JobKind.Build: Ground.Things.Add(j.Thing!); if (j.Thing!.Kind == ThingKind.FuelDepot) AddFuelTruck(j.Thing); break;
            case JobKind.Hall: if (Terminal is { } home) { float back = Hall.Change(home.Hall, j.Thing!.Hall!).back; Refit(home, j.Thing); if (back > 0) Earn(MoneyKind.Returned, back); } break;
            case JobKind.Lights: if (Ground.Strips.Find(s => s.Id == j.Strip) is { } lit) { lit.Lit = true; lit.Closed = Closure.Open; } break;
            case JobKind.Move:
                var o = Ground.Find(j.Thing!.Id)!; if (o.Hall is not null) { Refit(o, j.Thing); break; } (o.X, o.Y, o.Rot) = (j.Thing.X, j.Thing.Y, j.Thing.Rot);
                foreach (var c in Crafts.Where(c => c.At == o.Id)) { c.Pos = ParkPoint(o, c); c.Heading = Angle(-o.Front); }
                break;
            case JobKind.Remove when j.Thing!.Parks && Ground.Find(j.Thing.Id) is { } used && CantRemove(used) is { } why: Tell($"The {used.Def.Name.ToLowerInvariant()} stays. {why}", -1); return;
            case JobKind.Remove: float worth = Ground.Find(j.Thing!.Id)?.Cost ?? 0; FuelTrucks.RemoveAll(f => f.Depot == j.Thing.Id); Ground.Things.RemoveAll(t => t.Id == j.Thing.Id); Earn(MoneyKind.Returned, MathF.Round(worth * FieldTuning.SellShare)); break;
            case JobKind.NewStrip: Ground.Strips.Add(j.After!); break;
            case JobKind.Extend: var was = Ground.Strips.Find(s => s.Id == j.Strip)!; was.X = j.After!.X; was.Y = j.After.Y; was.Length = j.After.Length; was.Paved = j.After.Paved; was.Closed = Closure.Open; break;
            case JobKind.Pave: Ground.Strips.Find(s => s.Id == j.Strip)!.Closed = Closure.Open; break;
            case JobKind.Desk: Shed.Desk = true; break;
            case JobKind.Beam: Ground.Strips.Find(s => s.Id == j.Strip)!.Beam = true; break;
        }
        busyTiles.ExceptWith(j.Tiles);      // finished, so planes may be timed over them
        timed = []; foreach (var t in Trips.Where(t => t.State != TripState.Over)) Measure(t); timed = null;
        string lacks = j.Kind == JobKind.Build && Ground.Lacks(j.Thing!) is { } l ? " " + l : "";
        Tell($"Finished: {JobTitle(j)}{(lacks.Length > 0 ? "." + lacks : "")}", lacks.Length > 0 ? -1 : 1, j.Kind is JobKind.Desk or JobKind.Beam ? SiteOf(j) : SiteOfDone(j));
    }
    Vector2 SiteOfDone(Work j) => j.Thing?.Center ?? j.After?.Section(j.After.Length / 2) ?? (j.Tiles.Count > 0 ? Grounds.Mid(j.Tiles[^1]) : Ground.Strips.Find(s => s.Id == j.Strip)?.Section(0) ?? default);

    /// <summary>Trucks take the first job on the list that has room for them. Extra trucks go to the next.</summary>
    void GiveOrders()
    {
        joined = false;
        foreach (var j in Jobs) j.Why = Blocked(j) ?? "";
        foreach (var t in Trucks.Where(t => t.Job != 0)) if (Jobs.Find(j => j.Id == t.Job) is not { } j || j.Why.Length > 0) { t.Job = 0; t.State = BuilderState.Idle; }
        foreach (var t in Trucks)
        {
            if (t.Strip != 0 && t.State == BuilderState.Driving) continue;
            int at = t.Job == 0 ? int.MaxValue : Jobs.FindIndex(j => j.Id == t.Job);
            for (int i = 0; i < Jobs.Count && i < at; i++)
            {
                var j = Jobs[i];
                if (j.Why.Length > 0 || (Trucks.Count(o => o != t && o.Job == j.Id) + 1) * FieldTuning.BuildersPerTruck > Math.Max(j.Crew, FieldTuning.BuildersPerTruck)) continue;
                if (SendTruck(t, SiteOf(j), j)) { t.Job = j.Id; break; }
                j.Why = "The truck can't get there";
            }
            if (t.Job == 0 && t.State == BuilderState.Idle && Vector2.Distance(t.Pos, TruckHome(Trucks.IndexOf(t))) > 3) SendTruck(t, TruckHome(Trucks.IndexOf(t)), null);
            // Long jobs move along, and the truck with them.
            if (t.State == BuilderState.Working && Jobs.Find(j => j.Id == t.Job) is { } mine && Vector2.Distance(t.Site, SiteOf(mine)) > 30) SendTruck(t, SiteOf(mine), mine);
        }
    }

    bool SendTruck(Truck t, Vector2 to, Work? j)
    {
        int site = CellAt(to), sx = site % Grounds.W, sy = site / Grounds.W; MapThings();
        bool OnOpenStrip(int c) => Ground.StripAt(c % Grounds.W, c / Grounds.W) is { } s && !(s.ClosedAt(Now) && StripFree(s));
        float Cost(int c) => Shut(c) ? float.PositiveInfinity : OnOpenStrip(c) ? 14 : Ground[c] != Cover.Grass ? 1 : 2.2f;
        // Stop beside the work, off the taxiways. The crew walks the rest, also into the shed.
        bool Beside(int c)
        {
            if (j?.Thing is { Hall: not null } hall) return !hall.Covers(c % Grounds.W, c / Grounds.W) && Around(hall, c % Grounds.W, c / Grounds.W) && !float.IsInfinity(Cost(c)) && !Ground.Taxiable(c) && Ground.StripAt(c % Grounds.W, c / Grounds.W) is null;
            int dx = Math.Abs(c % Grounds.W - sx), dy = Math.Abs(c / Grounds.W - sy); int near = j is null ? 0 : 2;
            return Math.Max(dx, dy) <= near && (j is null || Math.Max(dx, dy) > 0) && !float.IsInfinity(Cost(c)) && !Ground.Taxiable(c) && (j?.Kind == JobKind.Pave || Ground.StripAt(c % Grounds.W, c / Grounds.W) is null)
                && (j?.Thing is not { } th || j.Kind == JobKind.Remove || !th.Covers(c % Grounds.W, c / Grounds.W));
        }
        int start = CellAt(t.Pos); if (!Shut(start) && !AnyBeside()) return false;      // orders that can't be reached are tried again and again, so say no quickly
        var way = Walkway([start], Beside, Cost, true); if (way is null) return false;
        var pts = way.Skip(1).Select(c => Grounds.Mid(c)).ToList(); int slot = Trucks.IndexOf(t);
        if (j is null) { if (pts.Count > 0) pts[^1] = to; else pts.Add(to); } else if (pts.Count > 0) pts[^1] += new Vector2(slot % 3 - 1, slot / 3) * 2.8f;
        t.Path = [.. pts]; t.Leg = 0; t.State = BuilderState.Driving; t.Site = to; t.WalkLeft = 0;
        return true;
        static bool Around(Thing h, int x, int y) { for (int k = -1; k <= 1; k++) for (int i = -1; i <= 1; i++) if (h.Covers(x + i, y + k)) return true; return false; }
        bool AnyBeside() { JoinGround(); int r = j?.Thing is { Hall: not null } h ? Math.Max(h.W, h.H) + 1 : 2; for (int y = Math.Max(0, sy - r); y <= Math.Min(Grounds.H - 1, sy + r); y++) for (int x = Math.Max(0, sx - r); x <= Math.Min(Grounds.W - 1, sx + r); x++) if (part[Grounds.At(x, y)] == part[start] && Beside(Grounds.At(x, y))) return true; return false; }
    }
    bool Shut(int c) => placed[c] is { Kind: not (ThingKind.CarPark or ThingKind.JetStand or ThingKind.LargeStand) };

    /// <summary>Gives tiles the same number when a truck can drive from one to the other. Diagonal moves need both corners open, so they never join more.</summary>
    void JoinGround()
    {
        if (joined) return; joined = true; Array.Clear(part); int n = 0; var todo = new Stack<int>();
        for (int c = 0; c < Grounds.Cells; c++)
        {
            if (part[c] != 0 || Shut(c)) continue; part[c] = ++n; todo.Push(c);
            while (todo.TryPop(out int k)) { int x = k % Grounds.W; if (x > 0) To(k - 1); if (x + 1 < Grounds.W) To(k + 1); if (k >= Grounds.W) To(k - Grounds.W); if (k + Grounds.W < Grounds.Cells) To(k + Grounds.W); }
        }
        void To(int k) { if (part[k] == 0 && !Shut(k)) { part[k] = n; todo.Push(k); } }
    }
    readonly int[] part = new int[Grounds.Cells]; bool joined;

    /// <summary>A truck that waits at a runway moves off the way of a plane that comes by, or the two would wait for each other forever.</summary>
    bool MakeWay(Truck t)
    {
        foreach (var c in Crafts)
        {
            if (c.State != CraftState.Taxiing || Vector2.Distance(c.Pos, t.Pos) > FieldTuning.TruckSeesPlane) continue;
            float near = Off(t.Pos, c); if (near >= FieldTuning.TruckRoom) continue;
            // The direction that leads away from its way fastest, over open ground.
            Vector2 best = default; float most = near + 0.01f, step = FieldTuning.TruckGrassSpeed * Tuning.Tick;
            for (int i = 0; i < 16; i++)
            {
                float turn = i * MathF.Tau / 16; var p = t.Pos + new Vector2(MathF.Cos(turn), MathF.Sin(turn)) * step; var (x, y) = Grounds.CellOf(p);
                if (!Grounds.In(x, y) || Shut(Grounds.At(x, y)) || Ground.StripAt(x, y) is not null) continue;
                if (Off(p, c) is var off && off > most) { most = off; best = p; }
            }
            if (best == default) continue;
            t.Heading += Math.Clamp(MathF.IEEERemainder(Angle(best - t.Pos) - t.Heading, MathF.Tau), -0.2f, 0.2f); t.Pos = best; return true;
        }
        return false;
        static float Off(Vector2 p, Craft c)
        {
            float least = Vector2.Distance(p, c.Pos); var from = c.Pos;
            for (int i = c.Leg; i < c.Path.Length && Vector2.Distance(from, c.Pos) < FieldTuning.TruckSeesPlane * 2; i++)
            {
                var d = c.Path[i] - from; float k = d.LengthSquared() < 1e-6f ? 0 : Math.Clamp(Vector2.Dot(p - from, d) / d.LengthSquared(), 0, 1);
                least = MathF.Min(least, Vector2.Distance(p, from + d * k)); from = c.Path[i];
            }
            return least;
        }
    }

    void StepTruck(Truck t)
    {
        t.Waits = t.Aside = false; if (t.WalkLeft > 0) t.WalkLeft -= Tuning.Tick;
        if (t.State != BuilderState.Driving && !(t.State == BuilderState.Idle && t.Strip != 0)) return;
        // Never on a runway that a plane is using or about to use.
        var here = Ground.Strips.Find(s => s.Covers(Grounds.CellOf(t.Pos).x, Grounds.CellOf(t.Pos).y));
        if (here is not null && !here.ClosedAt(Now)) t.Strip = here.Id;     // it reopened, or work was called off
        if (t.Leg < t.Path.Length)
        {
            var (x, y) = Grounds.CellOf(t.Path[t.Leg]);
            if (Ground.StripAt(x, y) is { } s && t.Strip != s.Id && here != s)
            {
                if (s.ClosedAt(Now) ? Crafts.Exists(c => c.Strip == s.Id) : !StripFree(s)) { t.Waits = true; t.Aside = MakeWay(t); return; }
                if (!s.ClosedAt(Now)) t.Strip = s.Id;
            }
        }
        if (t.Strip != 0 && here is null && !t.Path.Skip(t.Leg).Take(1).Any(p => Ground.StripAt(Grounds.CellOf(p).x, Grounds.CellOf(p).y) is not null)) t.Strip = 0;
        bool grass = Ground[CellAt(t.Pos)] == Cover.Grass;
        if (!Go(ref t.Pos, ref t.Heading, t.Path, ref t.Leg, grass ? FieldTuning.TruckGrassSpeed : FieldTuning.TruckRoadSpeed, 0.2f)) return;
        t.Strip = 0; t.State = t.Job != 0 ? BuilderState.Working : BuilderState.Idle; t.WalkLeft = t.Job != 0 ? Vector2.Distance(t.Pos, t.Site) / FieldTuning.Walk : 0;
    }
}
