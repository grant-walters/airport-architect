using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

public enum CraftState { Away, Circling, Landing, Taxiing, Parked, Pumping, Holding, TakingOff, Circuit, Touching }

/// <summary>A promise to stop short of a stretch of taxiway until another plane is through. Numbers count along the route of the plane that waits.</summary>
public sealed class GiveWay { public int To, At, Until; }

/// <summary>One plane.</summary>
public sealed partial class Craft
{
    public int Id, Pilot, Trip, Paint; public string Plane = "guzzy-127"; public CraftState State;
    public Vector2 Pos; public float Heading, Height, Speed;
    /// <summary>The tie-down, hangar or pump it stands on, or 0. And where it is going.</summary>
    public int At, Dest;
    /// <summary>The runway it has to itself, or 0. Nobody else may use it meanwhile.</summary>
    public int Strip;
    public Vector2[] Path = []; public int Leg;
    /// <summary>Tiles still ahead of it on taxiways. Planes going the other way wait until these are clear.</summary>
    public List<int> Route = []; public int Along;
    /// <summary>Who goes first where its way meets another plane's.</summary>
    public List<GiveWay> Lets = [];
    /// <summary>Where on its path it must be slow: the end of the landing roll, or where the takeoff run begins.</summary>
    public int Mark, Hold = -1, Runway; public Vector2 RollTo;
    public bool WantsFuel, Fueled; public float FuelLeft;
    /// <summary>On its way back to its parking place with everyone aboard, because of the weather.</summary>
    public bool TurnedBack;
    public double WaitFrom, PumpWait = -1;
    /// <summary>What it is waiting for, in plain words, or empty.</summary>
    public string Why = "";
    [JsonIgnore] public FieldPlane Type => FieldPlane.Get(Plane);
    [JsonIgnore] public bool Moves => State is CraftState.Landing or CraftState.Taxiing or CraftState.Holding or CraftState.TakingOff;
}

public sealed partial class Aerodrome
{
    // Planes travel over a graph of taxiway tiles and runway sections. Sections are numbered from here up.
    const int FirstSection = Grounds.Cells, SectionsEach = 200;
    static int SectionNode(int strip, int i) => FirstSection + strip * SectionsEach + i;
    static bool IsSection(int node) => node >= FirstSection;
    Strip StripOf(int node) => Ground.Strips[(node - FirstSection) / SectionsEach];
    static int IndexOf(int node) => (node - FirstSection) % SectionsEach;
    Vector2 PointOf(int node) => IsSection(node) ? StripOf(node).Section(IndexOf(node)) : Grounds.Mid(node);

    IEnumerable<(int to, float cost)> Ways(int node)
    {
        if (IsSection(node))
        {   // rolling on the way planes land is easy; going back up the runway keeps everyone else off it
            int s = (node - FirstSection) / SectionsEach, i = IndexOf(node); var strip = Ground.Strips[s];
            if (i + 1 < strip.Length) yield return (node + 1, 1.2f);
            if (i > 0) yield return (node - 1, 4);
            foreach (int c in strip.Beside(i)) if (Taxiable(c)) yield return (c, 1.5f);
            yield break;
        }
        int x = node % Grounds.W, y = node / Grounds.W;
        for (int r = 0; r < 4; r++)
        {
            int nx = x + (r == 1 ? 1 : r == 3 ? -1 : 0), ny = y + (r == 0 ? -1 : r == 2 ? 1 : 0); if (!Grounds.In(nx, ny)) continue;
            int c = Grounds.At(nx, ny);
            if (Taxiable(c)) yield return (c, Ground[c] == Cover.Taxiway ? 0.8f : 1);
            else if (Ground.StripAt(nx, ny) is { } strip)
            {
                int s = Ground.Strips.IndexOf(strip), i = strip.Upright ? ny - strip.Y : nx - strip.X;
                if (!strip.ClosedAt(Now)) yield return (SectionNode(s, i), 4);
            }
        }
    }
    bool Taxiable(int c) => Ground.Taxiable(c) && !busyTiles.Contains(c);
    /// <summary>Taxiway tiles that builders are working on this moment.</summary>
    readonly HashSet<int> busyTiles = [];

    /// <summary>The cheapest way from any start to any goal, both ends included, or null.</summary>
    List<int>? FindRoute(IEnumerable<int> from, Func<int, bool> goal)
    {
        var look = Search.Begin(FirstSection + Ground.Strips.Count * SectionsEach);
        foreach (int s in from) look.Reach(s, 0, -1);
        while (look.Next(out int n))
        {
            if (goal(n)) return look.WayTo(n);
            foreach (var (to, c) in Ways(n)) look.Reach(to, look.Cost(n) + c, n);
        }
        return null;
    }

    HashSet<int> Doors(Thing t) { var mid = MiddleOfFront(t).Where(Taxiable).ToHashSet(); return mid.Count > 0 ? mid : [.. t.FrontCells().Where(Taxiable)]; }

    int StopSection(Strip s, FieldPlane p) => Math.Min(s.Length - 1, FieldTuning.TouchdownSection + p.RollSections(s.AllPaved));
    List<int>? LandingRoute(Strip s, FieldPlane p, Thing to) { var doors = Doors(to); return doors.Count == 0 ? null : FindRoute([SectionNode(Ground.Strips.IndexOf(s), StopSection(s, p))], doors.Contains); }

    /// <summary>From a parking place to the first section with enough runway left to take off.</summary>
    List<int>? TakeoffRoute(Strip s, FieldPlane p, Thing from)
    {
        int k = Ground.Strips.IndexOf(s), last = s.Length - p.TakeoffSections(s.AllPaved);
        return FindRoute(Doors(from), n => IsSection(n) && (n - FirstSection) / SectionsEach == k && IndexOf(n) <= last);
    }

    float ApproachSeconds(FieldPlane p) => Landings0 / p.Speed;
    double ApproachMinutes(FieldPlane p) => ApproachSeconds(p) / Tuning.SecondsPerGameMinute;

    /// <summary>Game minutes a landing or takeoff keeps the runway, before and after its time, from the shape of the taxiways.</summary>
    (double lead, double takes) RunwayMinutes(FieldPlane p, bool landing, Thing? spot)
    {
        if (timed is not null && spot is not null) { if (!timed.TryGetValue((p.Id, landing, spot.Id), out var known)) timed[(p.Id, landing, spot.Id)] = known = WorkOutMinutes(p, landing, spot); return known; }
        return WorkOutMinutes(p, landing, spot);
    }
    (double lead, double takes) WorkOutMinutes(FieldPlane p, bool landing, Thing? spot, Strip? runway = null)
    {
        var s = runway ?? Ground.Strips.Find(s => s.CantUse(p) is null); if (s is null || spot is null) return (landing ? ApproachMinutes(p) : 0, 6);
        static double Half(double seconds) => Math.Round(seconds / Tuning.SecondsPerGameMinute * 2, MidpointRounding.AwayFromZero) / 2;
        float taxi = s.AllPaved ? FieldTuning.PavedTaxi : FieldTuning.DirtTaxi;
        if (landing)
        {
            var r = LandingRoute(s, p, spot); int stop = StopSection(s, p), on = r is null ? 20 : r.TakeWhile(IsSection).Count(); bool turns = r is { Count: > 1 } && IsSection(r[1]) && r[1] < r[0];
            // Roll to walking pace, or briskly to a turn-off further along, and then clear of the edge.
            return (Half(ApproachSeconds(p)), Half((stop - FieldTuning.TouchdownSection) * Grounds.Cell / (p.Speed * 0.55f) + (turns ? 7 + on * Grounds.Cell / taxi : (on - 1) * Grounds.Cell / MathF.Max(taxi, 14)) + 1));
        }
        var way = TakeoffRoute(s, p, spot); int run = way is null ? 10 : way.Count(IsSection), before = way is null ? 0 : way.TakeWhile(n => !IsSection(n)).Count();
        double begin = 5 + before * Grounds.Cell / taxi - 3 * Tuning.SecondsPerGameMinute;       // it sets off three minutes early
        return (Half(Math.Max(0, -begin)), Half(Math.Max(0, begin) + 3 + (run > 1 ? 6 : 0) + run * Grounds.Cell / taxi + p.Speed / (s.AllPaved ? FieldTuning.PavedPull : FieldTuning.DirtPull) + 3));
    }
    /// <summary>Answers of <see cref="RunwayMinutes"/> while many trips are timed at once and nothing on the ground changes.</summary>
    Dictionary<(string, bool, int), (double lead, double takes)>? timed;

    // ---- Keeping planes apart ----

    /// <summary>Tiles two routes share, in one piece. "Same" when both go the same way along it. Mine are counted along my route, Theirs along the other one.</summary>
    readonly record struct Shared(int Mine, int MineEnd, int Theirs, int TheirsEnd, bool Same);
    /// <summary>Tiles between where a plane waits and the stretch it waits for. More for long wings and noses.</summary>
    static int Room(Craft a, Craft b) => 2 + (a.Type.Size + b.Type.Size) / 2;

    static List<Shared> Meetings(List<int> mine, int from, int end, List<int> theirs, int along)
    {
        var list = new List<Shared>();
        for (int k = from; k <= end; k++)
        {
            if (IsSection(mine[k])) continue; int i = theirs.IndexOf(mine[k], along); if (i < 0) continue;
            int step = k < end && !IsSection(mine[k + 1]) && theirs.IndexOf(mine[k + 1], along) is var n && n >= 0 && Math.Abs(n - i) == 1 ? n - i : 0, last = k;
            while (step != 0 && last < end && i + (last + 1 - k) * step is var at && at >= along && at < theirs.Count && theirs[at] == mine[last + 1]) last++;
            int other = i + (last - k) * step; list.Add(new(k, last, Math.Min(i, other), Math.Max(i, other), step > 0)); k = last;
        }
        return list;
    }

    /// <summary>A plane that turns in or out of a parking place takes up all tiles in front of it, so they all count as part of its way.</summary>
    List<int> Widen(List<int> r, Thing? from, Thing? to)
    {
        var w = new List<int>(r);
        if (from is not null) foreach (int c in Doors(from)) if (!w.Contains(c)) w.Insert(0, c);
        if (to is not null) foreach (int c in Doors(to)) if (!w.Contains(c)) w.Add(c);
        return w;
    }

    /// <summary>The first tile of its route a plane still takes up. Its tail is on the last tile for a while.</summary>
    int Tail(Craft c) => c.Along > 0 && c.Along < c.Route.Count && Vector2.Distance(c.Pos, PointOf(c.Route[c.Along - 1])) < 12.5f ? c.Along - 1 : Math.Min(c.Along, c.Route.Count);

    float TaxiSpeed(int node) => (IsSection(node) ? StripOf(node).AllPaved : Ground[node] == Cover.Taxiway) ? FieldTuning.PavedTaxi : FieldTuning.DirtTaxi;

    /// <summary>Seconds from now until a plane reaches each point of its route, if nobody holds it up.</summary>
    float[] Arrivals(List<int> r, int from, float start)
    {
        var t = new float[r.Count];
        for (int i = from; i < r.Count; i++)
        {
            t[i] = i == from ? start : t[i - 1] + Vector2.Distance(PointOf(r[i]), PointOf(r[i - 1])) / TaxiSpeed(r[i]);
            if (i > from + 1 && MathF.Abs(Vector2.Dot(PointOf(r[i]) - PointOf(r[i - 1]), PointOf(r[i - 1]) - PointOf(r[i - 2]))) < 1) t[i] += 1.5f;       // slows for a corner
        }
        return t;
    }

    /// <summary>Seconds until a landing plane starts taxiing.</summary>
    float RollLeft(Craft c)
    {
        var s = Ground.Strips.Find(s => s.Id == c.Strip); if (s is null) return 0;
        float touch = MathF.Max(0, FieldTuning.TouchdownSection * Grounds.Cell - Vector2.Dot(c.Pos - s.Start, s.Along)), roll = MathF.Max(0, Vector2.Dot(c.RollTo - c.Pos, s.Along) - touch);
        return touch / c.Type.Speed + roll / (c.Type.Speed * 0.55f) + (c.Mark == 1 ? 6 : 0);
    }

    /// <summary>
    /// Sees whether a plane may set off along this route now. Where its way meets another plane's, one of the two goes first: the new one if
    /// it is through before the other gets there, else it stops short and lets the other pass. The other plane stops short too, if it turns out to be early.
    /// Nobody sets off when that would leave planes waiting for each other in a circle, so they can't get stuck nose to nose.
    /// Returns the plane in the way, or null after making those promises. Call it last, just before setting off.
    /// </summary>
    /// <param name="end">The last tile it drives to before it stops or parks.</param>
    /// <param name="stays">It will stand on that tile for a while, waiting for the runway.</param>
    /// <param name="free">The first tile of the route where it could stop.</param>
    /// <param name="strip">The runway it will wait for, or else the one it takes as it goes.</param>
    Craft? InTheWay(List<int> route, Craft me, int end, bool stays, float start, int free, int strip)
    {
        var mine = Arrivals(route, 0, start); var lets = new List<GiveWay>(); var others = new List<(Craft c, GiveWay g)>(); bool landing = me.State == CraftState.Circling;
        foreach (var o in Crafts)
        {
            if (o == me || !o.Moves || o.Along >= o.Route.Count) continue;
            int tail = Tail(o);
            var meet = Meetings(route, 0, end, o.Route, tail); if (meet.Count == 0) continue;
            bool stands = o.State == CraftState.Holding || o.State == CraftState.Taxiing && o.Dest == 0; int stop = stands ? o.Hold : o.Route.Count - 1, off = o.State == CraftState.Landing ? Math.Max(0, o.Mark == 1 ? 0 : o.Route.FindIndex(n => !IsSection(n)) - 1) : o.Along;
            var theirs = Arrivals(o.Route, tail, o.State == CraftState.Landing ? RollLeft(o) : 0);
            float Clear(float[] t, int i, int last) => i + 1 < t.Length && i < last ? t[i + 1] : t[i] + 6;
            bool first = meet.TrueForAll(m => o.State != CraftState.Holding && m.Theirs - off >= Room(me, o) + 1 && !(stays && m.MineEnd >= end - 1 && !(m.Same && o.State != CraftState.Landing)) && Clear(mine, m.Same ? m.Mine : m.MineEnd, end) + FieldTuning.TaxiMargin <= theirs[m.Theirs]);
            if (first) { foreach (var m in meet) others.Add((o, new GiveWay { To = me.Id, At = m.Theirs, Until = m.Same ? m.Theirs : m.TheirsEnd })); continue; }
            // Two at the same way onto the runway: the second waits where it's parked, off the taxiway, unless it has far to go.
            if (stays && stands && meet[^1] is { Same: true } last && last.TheirsEnd >= stop - 1 && mine[end] < FieldTuning.QueueFrom) return o;
            foreach (var m in meet)
            {
                bool queue = m.Same && o.State != CraftState.Landing && m.Theirs <= o.Along && m.TheirsEnd >= o.Along && Vector2.Distance(o.Pos, PointOf(o.Route[o.Along])) < 6;        // it is in front already, so just drive behind it
                if (queue && !landing) { if (Vector2.Distance(o.Pos, me.Pos) < FieldTuning.FollowGap - 2) return o; continue; }
                if (stands && m.TheirsEnd >= stop - 1 && (!m.Same || landing)) return o;                // it will stand right there
                float wait = Clear(theirs, m.Same ? m.Theirs : m.TheirsEnd, stop) + FieldTuning.TaxiMargin - mine[m.Mine];
                if (wait > 0 && m.Mine - free < Room(me, o) + 1 || wait > (landing ? 0 : FieldTuning.TaxiWaitAtMost) || o.Lets.Count > 0 && (landing || m.Mine - free < Room(me, o) + 1)) return o;
                if (m.Mine - free < Room(me, o) + 1 && !landing) return o;
                lets.Add(new GiveWay { To = o.Id, At = m.Mine, Until = m.Same ? m.Mine : m.MineEnd });
            }
        }
        // Follow who waits for whom. Coming back to this plane would mean a circle.
        var seen = new HashSet<int>(); var todo = new Stack<Craft>();
        void Behind(Craft c, List<int> r, int along, int last)
        {
            foreach (var o in Crafts) if (o != c && o.Moves && o.Along < o.Route.Count && r.IndexOf(o.Route[Tail(o)], along) is var k && k >= 0 && k <= last && !IsSection(r[k]) && seen.Add(o.Id)) todo.Push(o);
        }
        foreach (var g in lets) if (seen.Add(g.To)) todo.Push(Crafts.Find(c => c.Id == g.To)!);
        Behind(me, route, 0, end); if (stays) foreach (var o in Crafts) if (o != me && o.Strip == strip && seen.Add(o.Id)) todo.Push(o);
        while (todo.TryPop(out var c))
        {
            if (others.Exists(x => x.c == c)) return c;
            foreach (var g in c.Lets) if (seen.Add(g.To) && Crafts.Find(o => o.Id == g.To) is { } o) todo.Push(o);
            Behind(c, c.Route, c.Along, c.Route.Count - 1);
            if (c.Dest == 0 && c.State is CraftState.Taxiing or CraftState.Holding) { if (!stays && c.Runway == strip) return c; foreach (var o in Crafts) if (o != c && o.Strip == c.Runway && seen.Add(o.Id)) todo.Push(o); }
        }
        me.Lets = lets; foreach (var (c, g) in others) c.Lets.Add(g);
        return null;
    }

    /// <summary>Forgets promises that have been kept: the other plane is past.</summary>
    void KeepPromises(Craft c) => c.Lets.RemoveAll(g => Crafts.Find(o => o.Id == g.To) is not { Moves: true } o || g.Until < c.Along || !Enumerable.Range(g.At, g.Until - g.At + 1).Any(i => i < c.Route.Count && o.Route.IndexOf(c.Route[i], Tail(o)) >= 0));

    string NameOf(Craft c) => Pilots.Find(p => p.Id == c.Pilot)?.Name ?? Trips.Find(t => t.Id == c.Trip)?.Name ?? "another plane";
    string PassingBy(Craft c) => $"letting {NameOf(c)}'s plane pass";

    bool StripFree(Strip s) => !Crafts.Exists(c => c.Strip == s.Id) && !Trucks.Exists(t => t.Strip == s.Id);
    bool PlaceFree(Thing t, Craft me) => (t.Kind == ThingKind.JetHangar || !Crafts.Exists(c => c != me && (c.At == t.Id || c.Dest == t.Id))) && busyThings.Contains(t.Id) is false;
    /// <summary>The visitor who is on the ground and will still park on this spot, for example after the pump. Until they leave, nobody else may land for it.</summary>
    Craft? StillNeeds(Thing spot, Craft me) => Crafts.Find(o => o != me && o.Pilot == 0 && (o.State is CraftState.Landing or CraftState.Parked or CraftState.Pumping || o.State == CraftState.Taxiing && o.Dest != 0) && Trips.Exists(t => t.Id == o.Trip && t.Spot == spot.Id && t.State == TripState.Booked));
    bool SpotFree(Thing spot, Craft me) => PlaceFree(spot, me) && StillNeeds(spot, me) is null;
    readonly HashSet<int> busyThings = [];
    static Vector2 V(Vector2 a, Vector2 b, float across, float along) => a * along + b * across;

    // ---- Landing ----

    void StepCrafts()
    {
        foreach (var c in Crafts) if (c.Lets.Count > 0) KeepPromises(c);
        if (Ticks % 5 == 0)
        {
            foreach (var c in Crafts.Where(c => c.State == CraftState.Circling).OrderBy(c => c.WaitFrom).ToList()) { TryLand(c); if (c.State == CraftState.Circling) NoteWait(c); }
            foreach (var c in Crafts.Where(c => c.State is CraftState.Parked or CraftState.Pumping).ToList()) { TryLeave(c); NoteWait(c); }
            foreach (var c in Crafts) if (c.State == CraftState.Taxiing) NoteWait(c);
        }
        if (Ticks % 5 == 0) StepLive();
        foreach (var c in Crafts) StepCraft(c);
        Crafts.RemoveAll(c => c.State == CraftState.Away && c.Pilot == 0 && Trips.Find(t => t.Id == c.Trip) is not { State: TripState.Booked });
    }

    void TryLand(Craft c)
    {
        var t = Trips.Find(t => t.Id == c.Trip)!; var m = t.Next!;
        if (Now < m.At - ApproachMinutes(c.Type)) return;
        if (Now > m.At + FieldTuning.GiveUpAfter || Minute > Dusk + 10 || Minute < Dawn - 10) { Divert(c, t, m); return; }
        c.Why = "";
        var spot = Ground.Find(t.Spot);
        if (spot is null || t.Visitor && (!SpotFree(spot, c) || spot.Pilot != 0)) 
        {   // it stays in the air until a spot is empty, so it can never stand in the way of the plane it waits for
            var other = FreeSpots(t, Now, Math.Max(GoneBy(t), Now + FieldTuning.ShortestStay), true).Where(s => SpotFree(s, c)).MinBy(s => s.Kind);
            if (other is null)
            {
                if (Now > m.At) m.SpotWait += 5 * Tuning.Tick / Tuning.SecondsPerGameMinute;
                c.Why = spot is not null && Crafts.Find(o => o != c && (o.At == spot.Id || o.Dest == spot.Id)) is { } on ? $"{NameOf(on)} is still on its {ParkingFor(c.Type)}" : spot is not null && StillNeeds(spot, c) is { } pumping ? $"{NameOf(pumping)} still needs its {ParkingFor(c.Type)}" : $"no {ParkingFor(c.Type)} is free"; return;
            }
            spot = other; t.Spot = spot.Id;
        }
        var usable = Ground.Strips.Where(s => s.CantUse(c.Type) is null).ToList();
        if (usable.Count == 0) { c.Why = "no runway is long enough"; return; }
        foreach (var s in usable)
        {
            if (s.ClosedAt(Now)) { c.Why = "the runway is closed"; continue; }
            if (TooDark(s)) { c.Why = "that runway has no lights"; continue; }
            if (!StripFree(s)) { c.Why = "the runway is busy"; continue; }
            if (WeatherAt(Now)?.Kind == SkyKind.Rain && Now < s.LandedAt + FieldTuning.WetGap) { c.Why = "the runway is wet, so landings are kept further apart"; continue; }
            // Someone at the edge of the runway who was due well before this one goes first.
            if (Crafts.Find(o => o.State == CraftState.Holding && o.Runway == s.Id && o.WaitFrom + 2 < c.WaitFrom) is { } early) { c.Why = $"{NameOf(early)} takes off first"; continue; }
            // Straight to the pump if it is free, which saves a trip later.
            Thing to = spot; List<int>? r = null;
            if (t.WantsFuel && !c.Fueled && UsesPump(c.Type)) foreach (var pump in Ground.Things.Where(p => p.Kind == ThingKind.Pump)) if (PlaceFree(pump, c) && LandingRoute(s, c.Type, pump) is { } way && Free(way) && MeetsLanding(c, s, way, pump) is null) { to = pump; r = way; break; }
            r ??= LandingRoute(s, c.Type, spot);
            if (r is null) { c.Why = "there is no way from the runway to its parking place"; continue; }
            if (!Free(r)) { c.Why = "another runway on its way is busy"; continue; }
            if (to == spot && MeetsLanding(c, s, r, to) is { } who) { c.Why = $"{NameOf(who)}'s plane is using its way off the runway"; continue; }
            c.WantsFuel = t.WantsFuel && !c.Fueled; Land(c, s, r, to); return;
        }
    }

    /// <summary>Whether other runways on the way are free.</summary>
    bool Free(List<int> r) => !r.Skip(1).Any(n => IsSection(n) && StripOf(n) != StripOf(r[0]) && !StripFree(StripOf(n)));
    Craft? MeetsLanding(Craft c, Strip s, List<int> r, Thing to)
    {
        int stop = IndexOf(r[0]), off = Math.Max(1, r.FindIndex(n => !IsSection(n))); bool back = r.Count > 1 && r[1] < r[0];
        float roll = (stop - FieldTuning.TouchdownSection) * Grounds.Cell / (c.Type.Speed * 0.55f);
        r = Widen(r, null, to); return InTheWay(r, c, r.Count - 1, false, ApproachSeconds(c.Type) + roll + (back ? 6 : 0), back ? 0 : off - 1, s.Id);
    }

    void Land(Craft c, Strip s, List<int> r, Thing to)
    {
        var along = s.Along; var start = s.Start + along * (FieldTuning.TouchdownSection * Grounds.Cell - Landings0);
        var pts = new List<Vector2> { start }; int off = r.FindIndex(n => !IsSection(n)); if (off < 0) off = r.Count;
        var stop = PointOf(r[0]);
        if (off > 1 && r[1] < r[0]) { TurnRound(pts, stop, along); c.Mark = 1; pts.Add(PointOf(r[off - 1])); }
        else { c.Mark = 0; pts.Add(PointOf(r[off - 1])); }
        AddRoute(pts, r, off); pts.Add(DoorPoint(to, c)); pts.Add(ParkPoint(to, c));
        c.State = CraftState.Landing; c.Strip = s.Id; if (Trips.Find(t => t.Id == c.Trip)?.Next is { } now) { now.From = Now; now.Strip = s.Id; } c.Pos = start; c.Heading = Angle(along); c.Speed = c.Type.Speed; c.Height = Landings0 * 0.055f;
        // The landing roll ends at the turn, or where it leaves the runway.
        float roll = Vector2.Dot((c.Mark == 1 ? stop - along * 10 : PointOf(r[off - 1])) - start, along);
        Follow(c, pts, Widen(r, null, to), to.Id, 7); c.RollTo = start + along * roll; c.WaitFrom = 0; c.Why = "";
    }

    /// <summary>Turns round inside the width of the runway and comes back along the middle.</summary>
    static void TurnRound(List<Vector2> pts, Vector2 at, Vector2 along)
    {
        var side = new Vector2(-along.Y, along.X);
        pts.Add(at - along * 14);
        for (int i = 0; i <= 8; i++) { float a = i / 8f * MathF.PI; pts.Add(at + V(along, side, MathF.Cos(a) * 4.2f, MathF.Sin(a) * 4.2f)); }
        pts.Add(at - along * 16);
    }

    void AddRoute(List<Vector2> pts, List<int> r, int from)
    {   // only the corners matter
        for (int i = from; i < r.Count; i++)
        {
            var p = PointOf(r[i]);
            if (i > from && i + 1 < r.Count && Vector2.Distance((PointOf(r[i - 1]) + PointOf(r[i + 1])) / 2, p) < 0.1f) continue;
            pts.Add(p);
        }
    }

    static void Follow(Craft c, List<Vector2> pts, List<int> route, int dest, float radius)
    {
        for (int i = pts.Count - 1; i > 0; i--) if (Vector2.Distance(pts[i], pts[i - 1]) < 0.3f) pts.RemoveAt(i);
        c.Path = Airfield.Smooth(radius, [.. pts]); c.Leg = 0; c.Route = route; c.Along = 0; c.Dest = dest; c.At = 0;
    }

    void Divert(Craft c, Trip t, Slot m)
    {
        c.Why = ""; Please(t, FieldTuning.Diverted);
        if (t.Visitor) { Tell($"{t.Name} couldn't land and went elsewhere.", -1); c.State = CraftState.Away; End(t, "couldn't land"); return; }
        double at = Math.Floor(Now / 1440 + (Minute > 360 ? 1 : 0)) * 1440 + FieldTuning.Dawn + 45;
        while (Clash(t, m, at) is not null && at % 1440 < Dusk) at += FieldTuning.SlotStep;
        m.At = at; m.Wanted = null; m.Started = false; c.State = CraftState.Away;
        Tell($"{t.Name} couldn't land and spent the night elsewhere. Back {When(at)}.", -1);
    }

    // ---- Leaving a parking place ----

    void TryLeave(Craft c)
    {
        if (c.State == CraftState.Pumping && c.FuelLeft > 0) return;
        var at = Ground.Find(c.At); if (at is null || busyThings.Contains(at.Id)) return;
        var t = Trips.Find(t => t.Id == c.Trip && t.State == TripState.Booked);
        bool ready = t?.Next is { Landing: false } m0 && Parties.Exists(p => p.Trip == t.Id && p.State == PartyState.Aboard);
        c.Why = "";
        if (ready)
        {
            var m = t!.Next!;
            if (t.WantsFuel && !c.Fueled && c.State == CraftState.Parked)
            {
                if (Lightning) { c.Why = "nobody may fuel while lightning is close"; c.PumpWait = -1; return; }
                if (UsesPump(c.Type) ? ToPump(c) : FuelTrucks.Exists(f => f.Craft == c.Id && f.State == FuelState.Filling)) { if (!UsesPump(c.Type)) c.Why = "the fuel truck is still filling it up"; return; }
                if (!UsesPump(c.Type)) c.Why = FuelTrucks.Count == 0 ? "there is no fuel truck" : "it hasn't been fueled yet";
                if (c.PumpWait < 0) c.PumpWait = Now;
                if (Now < c.PumpWait + 35 && (UsesPump(c.Type) ? Ground.Things.Exists(p => p.Kind == ThingKind.Pump) : FuelTrucks.Count > 0)) return;
                t.WantsFuel = false; if (t.Jet) t.NoFuel = true; else Please(t, FieldTuning.NoFuel);
                Tell($"{t.Name} gave up on fuel: {(c.Why.Length > 0 ? c.Why : "there is no pump")}.", -1, c.Pos);
            }
            if (Now < m.At - 3) return;
            if (m.Started is false) c.WaitFrom = m.At;
            if (Live && !MayTaxi(c, at)) return;
            TryTakeOff(c, t, m, at); if (c.State == CraftState.Taxiing) c.Told = Told.Nothing; return;
        }
        // Done at the pump, or a lease moved it: go to its own place.
        var home = Ground.Find(c.Pilot != 0 ? Pilots.Find(p => p.Id == c.Pilot)?.Home ?? 0 : t?.Spot ?? 0);
        if (home is null || home.Id == c.At || !PlaceFree(home, c)) { if (home is not null && home.Id != c.At) c.Why = "its parking place is taken"; return; }
        Drive(c, at, home);
    }

    bool ToPump(Craft c)
    {
        var at = Ground.Find(c.At)!; c.Why = "the pump is busy";
        foreach (var pump in Ground.Things.Where(p => p.Kind == ThingKind.Pump)) if (PlaceFree(pump, c) && Drive(c, at, pump)) return true;
        return false;
    }

    bool Drive(Craft c, Thing from, Thing to)
    {
        var doors = Doors(to); var r = doors.Count == 0 ? null : FindRoute(Doors(from), doors.Contains);
        if (r is null) { c.Why = $"no taxiway leads from here to the {to.Def.Name.ToLowerInvariant()}"; return false; }
        var crossed = r.Where(IsSection).Select(StripOf).Distinct().ToList();
        if (crossed.Exists(s => !StripFree(s))) { c.Why = "the runway is busy"; return false; }
        var wide = Widen(r, from, to);
        if (InTheWay(wide, c, wide.Count - 1, false, 5, -1, crossed.Count > 0 ? crossed[0].Id : 0) is { } who) { c.Why = PassingBy(who); return false; }
        var pts = new List<Vector2> { c.Pos, DoorPoint(from, c) }; AddRoute(pts, r, 0); pts.Add(DoorPoint(to, c)); pts.Add(ParkPoint(to, c));
        if (crossed.Count > 0) c.Strip = crossed[0].Id;
        Follow(c, pts, wide, to.Id, 7); c.State = CraftState.Taxiing; c.Why = ""; c.PumpWait = -1;
        return true;
    }

    void TryTakeOff(Craft c, Trip t, Slot m, Thing at)
    {
        var usable = Ground.Strips.Where(s => s.CantUse(c.Type) is null).ToList();
        if (usable.Count == 0) c.Why = "no runway is long enough";
        foreach (var s in usable)
        {
            if (s.ClosedAt(Now)) { c.Why = "the runway is closed"; continue; }
            if (TooDark(s)) { c.Why = "it's too dark to take off"; continue; }
            if (TakeoffRoute(s, c.Type, at) is not { } r) { c.Why = "no taxiway leads to where the runway begins"; continue; }
            // Weather that comes before it could be off the ground: better wait here than at the runway.
            if (Stops(c.Type, false, Now + Arrivals(r, 0, 5)[^1] / Tuning.SecondsPerGameMinute + FieldTuning.WeatherMargin) is { } sky) { WaitOut(t, m, sky); return; }
            int on = r.FindIndex(IsSection); bool crosses = r.Skip(on).Any(n => !IsSection(n));
            if (crosses && r.Where(IsSection).Select(StripOf).Distinct().Any(x => !StripFree(x)) || on == 0 && !StripFree(s)) { c.Why = "the runway is busy"; continue; }
            int hold = crosses ? r.FindLastIndex(n => !IsSection(n)) : on - 1;
            // Whoever is due first goes first, unless it waits for a parking spot, if both need the same bit of taxiway or this one would have to stand in the way.
            if (Crafts.Find(o => o.State == CraftState.Circling && Trips.Find(x => x.Id == o.Trip) is { } ot && ot.Next!.At < m.At && Ground.Find(ot.Spot) is { } os && SpotFree(os, o) && !s.ClosedAt(Now) && s.CantUse(o.Type) is null && LandingRoute(s, o.Type, os) is { } lr && Meetings(r, 0, hold, lr, 0).Count > 0) is { } soon) { c.Why = $"{NameOf(soon)} is about to land"; continue; }
            var wide = Widen(r, at, null); int more = wide.Count - r.Count;
            if (InTheWay(wide, c, Math.Max(0, hold + more), true, 5, -1, s.Id) is { } who) { c.Why = PassingBy(who); continue; }
            m.Started = true; t.SetOff = Now; t.AtRunway = 0;
            var pts = new List<Vector2> { c.Pos, DoorPoint(at, c) };
            AddRoute(pts, r.Take(hold + 1).ToList(), 0);
            if (crosses) c.Strip = s.Id;
            Follow(c, pts, wide, 0, 7); c.State = CraftState.Taxiing; c.Hold = hold + more; c.Runway = s.Id; c.Why = ""; c.PumpWait = -1; c.WaitFrom = Math.Max(c.WaitFrom, m.At);
            if (Parties.Find(p => p.Trip == t.Id) is { } party) Parties.Remove(party);
            return;
        }
    }

    /// <summary>Ten minutes either way are forgiven, as for landings.</summary>
    bool TooDark(Strip s) => s.DarkAt(Minute + 9.99) && s.DarkAt(Minute - 9.99);
    /// <summary>Caught by the dark at the edge of the runway. Nothing happens there until morning.</summary>
    bool WaitsForMorning(Craft c) => c.State == CraftState.Holding && Ground.Strips.Find(s => s.Id == c.Runway) is { } s && TooDark(s);

    void LineUp(Craft c)
    {
        var s = Ground.Strips.Find(s => s.Id == c.Runway);
        if (Stops(c.Type, false, Now) is { } sky)
        {   // with planes close behind it can't turn round. After a while it goes, rather than keep everyone else waiting for hours
            if (TurnBack(c, sky)) return;
            if (Now < sky.From + FieldTuning.TurnBackWithin) { c.Why = $"the {sky.Word} is too much for it, and others are in its way back"; return; }
        }
        if (Live && Minute > Dusk + LiveTuning.LastLight && TurnBack(c, null)) return;
        if (s is null || s.ClosedAt(Now)) { c.Why = "the runway is closed"; return; }
        if (TooDark(s) && !(Live && Minute > Dusk - 60 && Minute < Dusk + LiveTuning.LastLight)) { c.Why = "it got too dark to take off, so it waits here for the morning"; return; }      // directed live, whoever is in line already still goes in the last light
        if (c.Strip != s.Id && !StripFree(s)) { c.Why = "the runway is busy"; return; }
        if (Live) { if (c.Told != Told.Go) { c.Why = c.Told == Told.Wait ? "you told it to wait" : c.Asks ? "it wants to know who goes first" : "letting other planes go first"; return; } c.Told = Told.Nothing; c.Asks = false; }
        c.Strip = s.Id; if (Trips.Find(t => t.Id == c.Trip)?.Next is { } now) { now.From = Now; now.Strip = s.Id; } c.Why = ""; c.Lets.Clear(); var along = s.Along; var pts = new List<Vector2> { c.Pos };
        var on = c.Route.Skip(c.Hold + 1).ToList(); var begin = PointOf(on[^1]);
        pts.Add(PointOf(on[0]));
        if (on.Count > 1 && on[^1] < on[0]) { var turn = new List<Vector2>(); TurnRound(turn, begin, -along); pts.AddRange(turn); }
        else if (on.Count > 1) pts.Add(begin);
        int runFrom = pts.Count;
        pts.Add(begin + along * (on.Count > 1 && on[^1] < on[0] ? 18 : 12)); pts.Add(s.Start + along * (s.Length * Grounds.Cell + 1100));
        var from = pts[runFrom];
        Follow(c, pts, c.Route, 0, 6); c.Along = c.Route.Count; c.State = CraftState.TakingOff;
        c.Mark = Array.FindIndex(c.Path, p => Vector2.Dot(p - from, along) > -7 && Math.Abs(Vector2.Dot(p - from, new(-along.Y, along.X))) < 0.6f);
        if (on.Count > 1 && on[^1] < on[0]) c.Mark = c.Path.Length - 2;
    }

    // ---- Every tick ----

    void StepCraft(Craft c)
    {
        switch (c.State)
        {
            case CraftState.Pumping:
                if (c.FuelLeft > 0 && !Lightning && (c.FuelLeft -= Tuning.Tick / Tuning.SecondsPerGameMinute) <= 0) { c.Fueled = true; c.WantsFuel = false; Earn(MoneyKind.Fuel, c.Type.FuelProfit); if (Trips.Find(t => t.Id == c.Trip) is { } t) t.WantsFuel = false; Paid?.Invoke(c.Pos, c.Type.FuelProfit); }
                break;
            case CraftState.Holding: c.Speed = 0; if (Ticks % 5 == 0) { if (Trips.Find(t => t.Id == c.Trip) is { AtRunway: 0 } there) there.AtRunway = Now; LineUp(c); if (c.State == CraftState.Holding) NoteWait(c); } break;
            case CraftState.Landing: StepLanding(c); break;
            case CraftState.Taxiing: StepTaxi(c); break;
            case CraftState.TakingOff: StepTakeOff(c); break;
            case CraftState.Circuit: StepCircuit(c); break;
            case CraftState.Touching: StepTouch(c); break;
        }
        while (c.Moves && c.Along + 1 < c.Route.Count && Vector2.DistanceSquared(PointOf(c.Route[c.Along + 1]), c.Pos) < Vector2.DistanceSquared(PointOf(c.Route[c.Along]), c.Pos)) c.Along++;
    }

    /// <summary>Called when a plane pays, for the picture. Not part of the saved state.</summary>
    [JsonIgnore] public Action<Vector2, float>? Paid;

    void StepLanding(Craft c)
    {
        var s = Ground.Strips.Find(s => s.Id == c.Strip)!; float along = Vector2.Dot(c.Pos - s.Start, s.Along), touch = FieldTuning.TouchdownSection * Grounds.Cell, before = c.Height;
        c.Height = MathF.Max(0, (touch - along) * 0.055f);
        if (c.Height > 0) c.Speed = c.Type.Speed;
        else
        {
            if (before > 0) TouchDown(c);
            float brake = s.AllPaved ? FieldTuning.PavedBrake : FieldTuning.DirtBrake, taxi = s.AllPaved ? FieldTuning.PavedTaxi : FieldTuning.DirtTaxi, left = Vector2.Dot(c.RollTo - c.Pos, s.Along);
            // Brake steadily, but roll on briskly to a turn-off further along.
            float want = MathF.Max(taxi, MathF.Min(left > 25 ? 16 : taxi, c.Speed)); want = MathF.Min(want, MathF.Sqrt(MathF.Max(0, 2 * brake * left) + taxi * taxi));
            c.Speed = c.Speed > want ? MathF.Max(want, c.Speed - brake * Tuning.Tick) : c.Speed;
            if (left <= 1) { c.State = CraftState.Taxiing; c.Hold = -1; }
        }
        Advance(c);
    }

    void TouchDown(Craft c)
    {
        var t = Trips.Find(t => t.Id == c.Trip)!; var m = t.Next!; Handled++; Today.Landings++;
        Earn(MoneyKind.Landing, c.Type.LandingFee); float pay = c.Type.LandingFee;
        if (t.Visitor && t.Nights > 0) { Earn(MoneyKind.VisitorParking, t.Nights * NightFee(t)); pay += t.Nights * NightFee(t); }
        Paid?.Invoke(c.Pos, pay);
        Judge(t, m); m.Done = true; if (Pilots.Find(p => p.Id == t.Pilot) is { } p) p.Flights++;
        if (t.Next is { } next) NotBefore(next, Now + 30);
    }
    static void NotBefore(Slot m, double at) { if (Round(at) > m.At) { m.At = Round(at); m.Wanted = null; } }

    /// <summary>Goodwill for a flight, by how long it was kept waiting.</summary>
    void Judge(Trip t, Slot m)
    {
        Score(t, m); Forget(t);
    }
    void Score(Trip t, Slot m)
    {
        if (Live && Crafts.Find(c => c.Id == t.Craft) is { } flown) { ScoreLive(t, m, flown); return; }
        if (t.Jet) { JudgeJet(t, m); return; }
        double late = Now - m.At - (m.Landing ? 0 : 6); int benches = Math.Min(FieldTuning.UsefulBenches, Ground.Things.Count(b => b.Kind == ThingKind.Bench));
        if (m.SpotWait > FieldTuning.SpotPatience)
        {   // the longer the wait for a parking spot, the worse, up to what it costs when they give up and fly elsewhere. If the whole delay is worse, that counts instead
            float wait = (float)m.SpotWait, long1 = FieldTuning.LateAfter, cost = wait < long1 ? FieldTuning.LongWait * (wait - FieldTuning.SpotPatience) / (long1 - FieldTuning.SpotPatience) : FieldTuning.LongWait + (FieldTuning.Diverted - FieldTuning.LongWait) * Math.Min(1, (wait - long1) / (FieldTuning.GiveUpAfter - long1));
            Please(t, late > long1 ? Math.Min(cost, FieldTuning.LongWait) : cost);
            Tell(late > wait + 5 ? $"{t.Name} landed {late:F0} min late, {wait:F0} min of it waiting for a free {ParkingFor(t.Type)}." : $"{t.Name} circled {wait:F0} min for a free {ParkingFor(t.Type)}.", -1);
        }
        else if (late > FieldTuning.LateAfter) { Please(t, FieldTuning.LongWait); var (why, where) = BlameFor(t, m); Tell($"{t.Name} {(m.Landing ? "landed" : "took off")} {late:F0} min late.{why}", -1, where); }
        else Please(t, FieldTuning.GoodFlight + benches * FieldTuning.Bench);
    }

    void StepTaxi(Craft c)
    {
        var (x, y) = Grounds.CellOf(c.Pos); bool paved = Grounds.In(x, y) && (Ground[Grounds.At(x, y)] == Cover.Taxiway || Ground.StripAt(x, y) is { AllPaved: true });
        float top = paved ? FieldTuning.PavedTaxi : FieldTuning.DirtTaxi, left = Left(c);
        var ahead = new Vector2(MathF.Cos(c.Heading), MathF.Sin(c.Heading));
        if (Turning(c)) top = FieldTuning.TurnSpeed;
        if (left < 24) top = MathF.Min(top, 1.6f + left * 0.25f);
        foreach (var o in Crafts)
        {
            if (o == c || !o.Moves || o.State is CraftState.Landing or CraftState.TakingOff || o.Strip != 0) continue;
            // Only someone on the same way in front. Anyone coming across it was kept waiting before setting off.
            if (o.Along >= o.Route.Count) continue;
            int k = c.Route.IndexOf(o.Route[Tail(o)], c.Along); if (k < 0) continue;
            var d = o.Pos - c.Pos; float dist = d.Length(), gap = FieldTuning.FollowGap + (c.Type.Size + o.Type.Size) * 5;
            if (dist < gap + 16 && (k > c.Along || Vector2.Dot(d, ahead) > 0.3f * dist)) top = MathF.Min(top, MathF.Max(0, (dist - gap) * 0.5f));
        }
        c.Why = "";
        foreach (var g in c.Lets)
        {   // stop short of where the ways meet
            if (g.At <= c.Along || g.At >= c.Route.Count) continue;
            float to = Vector2.Distance(c.Pos, PointOf(c.Route[c.Along + 1])); for (int i = c.Along + 1; i < g.At; i++) to += Vector2.Distance(PointOf(c.Route[i]), PointOf(c.Route[i + 1]));
            var first = Crafts.Find(o => o.Id == g.To); float may = MathF.Max(0, (to - (first is null ? 2 : Room(c, first)) * Grounds.Cell) * 0.5f); if (may < top) top = may; if (may < 1 && first is not null) c.Why = PassingBy(first);
        }
        foreach (var o in Trucks)
        {
            var d = o.Pos - c.Pos; float dist = d.Length();
            if (o.State != BuilderState.Driving || o.Waits && !o.Aside || dist >= 20 || Vector2.Dot(d, ahead) <= 0.75f * dist) continue;     // one that waits has moved aside as far as it can
            float may = MathF.Max(0, (dist - 12) * 0.6f); if (may < top) top = may; if (may < 1) c.Why = "a builders' truck is in the way";
        }
        c.Speed = c.Speed < top ? MathF.Min(top, c.Speed + 1.8f * Tuning.Tick) : MathF.Max(top, c.Speed - 5 * Tuning.Tick);
        Advance(c);
        if (c.Strip != 0 && Ground.Strips.Find(s => s.Id == c.Strip) is { } strip && !OnStrip(strip, c) && !c.Route.Skip(c.Along).Any(IsSection)) { c.Strip = 0; if (Trips.Find(t => t.Id == c.Trip)?.Moves.FindLast(m => m.Done) is { Landing: true, To: 0 } down) down.To = strip.LandedAt = Now; }
        if (c.Leg < c.Path.Length - 1) return;
        c.Speed = 0;
        if (c.Dest == 0) { c.State = CraftState.Holding; return; }
        Arrive(c, Ground.Find(c.Dest)!);
    }

    static bool OnStrip(Strip s, Craft c)
    {
        var d = c.Pos - s.Start; float along = Vector2.Dot(d, s.Along), across = MathF.Abs(Vector2.Dot(d, new(-s.Along.Y, s.Along.X)));
        return along > -8 && along < s.Length * Grounds.Cell + 8 && across < s.Wide * Grounds.Cell / 2 + 3;
    }

    void Arrive(Craft c, Thing at)
    {
        c.At = at.Id; c.Dest = 0; c.Route = []; c.Lets.Clear(); c.Why = ""; c.Along = 0; c.Strip = 0; c.Path = [c.Pos]; c.Leg = 0;
        var t = Trips.Find(t => t.Id == c.Trip);
        if (at.Kind == ThingKind.Pump) { c.State = CraftState.Pumping; c.FuelLeft = c.Type.FuelMinutes; return; }
        c.State = CraftState.Parked;
        bool back = c.TurnedBack; c.TurnedBack = false; if (t is null) return;
        if (back) { SendHome(t, c); return; }
        if (t.Moves[0].Done && t.Moves[^1].Done || t.Visitor && t.Moves[0].Done && !t.Met) { SendHome(t, c); t.Met = true; }
        if (t.State == TripState.Booked && t.Next is null) { t.State = TripState.Over; c.Trip = 0; c.Fueled = false; t.MovingIn = false; }
    }

    void StepTakeOff(Craft c)
    {
        var s = Ground.Strips.Find(s => s.Id == c.Runway)!;
        if (c.Leg < c.Mark) { float top = Turning(c) ? FieldTuning.TurnSpeed : s.AllPaved ? FieldTuning.PavedTaxi : FieldTuning.DirtTaxi; c.Speed = c.Speed < top ? MathF.Min(top, c.Speed + 1.8f * Tuning.Tick) : MathF.Max(top, c.Speed - 5 * Tuning.Tick); Advance(c); return; }
        c.Speed = MathF.Min(c.Type.Speed * 1.3f, c.Speed + (s.AllPaved ? FieldTuning.PavedPull : FieldTuning.DirtPull) * Tuning.Tick);
        Advance(c);
        if (c.Speed > c.Type.Speed) c.Height += (c.Speed - c.Type.Speed + 7) * 0.4f * Tuning.Tick * MathF.Min(1, 0.3f + c.Height / 10);
        if (c.Height > 14 && c.Strip != 0)
        {
            c.Strip = 0; Handled++; Today.Takeoffs++;
            if (Trips.Find(t => t.Id == c.Trip) is { } t) { var m = t.Next!; Judge(t, m); m.Done = true; m.To = Now; if (t.Next is { } back) NotBefore(back, Now + 30); else t.State = TripState.Over; }
        }
        if (c.Leg >= c.Path.Length - 1 || Vector2.Dot(c.Pos - s.Start, s.Along) > s.Length * Grounds.Cell + 1000) { c.State = CraftState.Away; c.Height = 0; c.Fueled = false; c.Route = []; if (c.Trip != 0 && Trips.Find(t => t.Id == c.Trip) is not { State: TripState.Booked }) c.Trip = 0; }
    }

    static float Left(Craft c)
    {
        float d = Vector2.Distance(c.Pos, c.Path[Math.Min(c.Leg + 1, c.Path.Length - 1)]);
        for (int i = c.Leg + 1; i + 1 < c.Path.Length && d < 60; i++) d += Vector2.Distance(c.Path[i], c.Path[i + 1]);
        return d;
    }
    static bool Turning(Craft c)
    {
        int i = Math.Min(c.Leg + 1, c.Path.Length - 1); var to = c.Path[i] - c.Pos; if (to.LengthSquared() < 0.01f) return false;
        if (MathF.Abs(MathF.IEEERemainder(Angle(to) - c.Heading, MathF.Tau)) > 0.2f) return true;
        return i + 1 < c.Path.Length && to.Length() < 7 && MathF.Abs(MathF.IEEERemainder(Angle(c.Path[i + 1] - c.Path[i]) - c.Heading, MathF.Tau)) > 0.2f;
    }

    static void Advance(Craft p)
    {
        float left = p.Speed * Tuning.Tick;
        while (left > 0 && p.Leg < p.Path.Length - 1)
        {
            var d = p.Path[p.Leg + 1] - p.Pos; float len = d.Length();
            if (len > 0.01f) { float turn = MathF.IEEERemainder(Angle(d) - p.Heading, MathF.Tau); p.Heading += Math.Clamp(turn, -0.11f, 0.11f); if (MathF.Abs(turn) > 1.2f && p.Height <= 0) return; }   // swings round on the spot first
            if (len <= left) { p.Pos = p.Path[p.Leg + 1]; p.Leg++; left -= len; } else { p.Pos += d / len * left; left = 0; }
        }
    }
}
