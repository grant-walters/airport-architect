using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

/// <summary>What the player has told a plane to do.</summary>
public enum Told : byte { Nothing, Go, Wait }
public enum CircuitLeg : byte { Joining, Upwind, Crosswind, Downwind, Base, Final }

public sealed partial class Craft
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public Told Told; [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public CircuitLeg Flies;
    /// <summary>Flying over the runway this time instead of landing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Over;
    /// <summary>It can't be sorted out without the player: another plane wants the runway, or its way, at the same time.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Asks;
    /// <summary>When it could have been down, or off, if nobody had been in the way. 0 before it is ready.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double Due; [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double AskedAt;
    /// <summary>When the player last told it something, and its own height in the circuit, counted from the lowest.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double ToldAt; [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Tier;
    /// <summary>Landings a student still wants, and laps flown without landing.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Laps, Rounds;
}

public sealed partial class Trip
{
    /// <summary>Practises landings and never parks here. And what makes this flight special.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Student, LowFuel, FirstSolo;
}

/// <summary>How a day of directing went.</summary>
public sealed class LiveDay
{
    public int Day, Landings, Takeoffs, Touches, GoArounds, Orders, TurnedAway, Questions; public bool Shown; public double Waited, Worst; public string WorstName = ""; public int[] Hours = new int[24]; public float StudentGoodwill;
    [JsonIgnore] public int Flights => Landings + Takeoffs;
    [JsonIgnore] public double Average => Flights == 0 ? 0 : Waited / Flights;
    [JsonIgnore] public int Best => Hours.Max();
}

/// <summary>
/// Directing planes live, a trial of another way to run the first stage. Nobody books: planes turn up and the player says who goes next. A pilot with the
/// runway to himself doesn't ask. Where two want it at once both ask, and an order to one of them settles it. Whoever gets no answer does something safe but slow.
/// </summary>
public sealed partial class Aerodrome
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Live;
    /// <summary>How many students may practise at the same time.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Students;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public double NextLesson, CalmSince; [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public List<LiveDay>? LiveDays;
    [JsonIgnore] public LiveDay LiveToday { get { LiveDays ??= []; if (LiveDays.Count == 0 || LiveDays[^1].Day != Day) LiveDays.Add(new() { Day = Day }); return LiveDays[^1]; } }
    /// <summary>A plane went around, and why. For the picture and the sound.</summary>
    [JsonIgnore] public Action<Craft, string>? WentAround;

    float Landings0 => Live ? LiveTuning.Commit : FieldTuning.Approach;
    Trip? TripOf(Craft c) => Trips.Find(t => t.Id == c.Trip);
    [JsonIgnore] public IEnumerable<Craft> Askers => Crafts.Where(c => c.Asks);
    /// <summary>Somebody needs an answer now or within a minute, or did a moment ago, so the clock should be slow.</summary>
    [JsonIgnore] public bool NeedsDirecting => Live && Now < CalmSince + LiveTuning.CalmFor;
    public static bool InWave(double minute) => LiveTuning.Waves.Any(w => minute % 1440 >= w.from && minute % 1440 < w.to);

    // ---- Orders ----

    /// <summary>Whether this plane is one the player can direct just now.</summary>
    public bool CanOrder(Craft c) => Live && (c.State is CraftState.Circuit && !(TripOf(c)?.Student == true && c.Laps <= 0) || c.State == CraftState.Holding || c.State == CraftState.Taxiing && c.Dest == 0 && c.Strip == 0 || c.State is CraftState.Parked or CraftState.Pumping && c.Due > 0 && TripOf(c) is { State: TripState.Booked, Next: { Landing: false, Done: false } });

    /// <summary>Tells a plane to go ahead or to wait. Returns why it can't be told that, or null.</summary>
    public string? Order(Craft c, bool go)
    {
        if (!CanOrder(c)) return c.State switch { CraftState.Landing or CraftState.Touching => "It's too late to change that.", CraftState.TakingOff => "It's taking off already.", _ => "It doesn't need anything now." };
        if (go && LiveStrip(c) is null) return "The runway is closed.";
        LiveToday.Orders++; if (c.Asks) LiveToday.Questions++;
        c.Told = go ? Told.Go : Told.Wait; c.ToldAt = Now; c.Asks = false;
        if (c.State == CraftState.Circuit && c.Flies is CircuitLeg.Base or CircuitLeg.Final && !go && !c.Over) { c.Over = true; c.Rounds++; LiveToday.GoArounds++; c.Told = Told.Nothing; }
        // Asked to wait on the ground: whoever wanted the runway at the same time is free to go, without another order.
        return null;
    }

    /// <summary>The flight is off or comes another time, so nothing that was said about it counts any more.</summary>
    void ForgetOrders(Trip t) { if (Live) foreach (var c in Crafts) if (c.Trip == t.Id || c.Id == t.Craft) { c.Due = c.AskedAt = c.ToldAt = 0; c.Told = Told.Nothing; c.Asks = false; c.Rounds = 0; } }

    /// <summary>Nobody waits for ever on the ground because the player forgot about them, least of all overnight.</summary>
    void EndWaits()
    {
        foreach (var c in Crafts) if (c.Told == Told.Wait && c.State is CraftState.Holding or CraftState.Parked or CraftState.Pumping && (Now > c.ToldAt + LiveTuning.WaitLasts || Minute > Dusk - LiveTuning.HurryBeforeDusk))
            { c.Told = Told.Nothing; if (c.State == CraftState.Holding) Tell($"{NameOf(c)} is done waiting and takes the next gap.", 0, c.Pos); }
    }

    // ---- Who wants the runway when ----

    Strip? LiveStrip(Craft c) => Ground.Strips.Find(s => s.CantUse(c.Type) is null && !s.ClosedAt(Now));
    /// <summary>A place beside the runway: metres along it from its start, and metres out to the side of the circuit.</summary>
    public static (float a, float b) Beside(Strip s, Vector2 p) { var d = p - s.Start; return (Vector2.Dot(d, s.Along), Vector2.Dot(d, Side(s))); }
    /// <summary>The day's flying is over and everybody is down.</summary>
    [JsonIgnore] public bool DayFlown => Live && Minute > Dusk && (Minute > Dusk + 2 * LiveTuning.LastLight || !Crafts.Exists(c => c.State is not (CraftState.Parked or CraftState.Away or CraftState.Pumping)));
    static Vector2 Side(Strip s) => new(s.Along.Y, -s.Along.X);
    static float Touch => FieldTuning.TouchdownSection * Grounds.Cell;
    static float Turn(Strip s) => s.Length * Grounds.Cell + LiveTuning.Beyond;

    /// <summary>Metres a plane in the circuit still has to fly before it touches down, if it turns in as soon as it can.</summary>
    public static float ToGo(Craft c, Strip s)
    {
        var (a, b) = Beside(s, c.Pos); const float W = LiveTuning.Wide, In = LiveTuning.TurnIn; float last = W + In + Touch, mid = s.Length * Grounds.Cell / 2, down = Turn(s) + In;
        float rest = c.Flies switch
        {
            CircuitLeg.Joining => MathF.Max(0, b - W) + mid + In + last, CircuitLeg.Upwind => MathF.Max(0, Turn(s) - a) + W + down + last, CircuitLeg.Crosswind => MathF.Max(0, W - b) + down + last,
            CircuitLeg.Downwind => MathF.Max(0, a + In) + W + Touch - MathF.Min(a, -In), CircuitLeg.Base => MathF.Max(0, b) + Touch - a, _ => MathF.Max(0, Touch - a),
        };
        return c.Over && c.Flies is CircuitLeg.Base or CircuitLeg.Final ? rest + Turn(s) - Touch + W + down + last : rest;
    }

    const float OffSeconds = 22, TouchSeconds = 13;
    /// <summary>Seconds from now between which a plane has, or would have, the runway if nobody stops it. Null if it doesn't want it.</summary>
    public (float from, float to)? Wants(Craft c)
    {
        if (LiveStrip(c) is not { } s) return null; var t = TripOf(c);
        switch (c.State)
        {
            case CraftState.Landing: return (0, RollLeft(c) + 6);
            case CraftState.TakingOff when c.Strip != 0: return (0, c.Height > 0 ? 3 : 15);
            case CraftState.Touching: return (0, MathF.Max(2, TouchSeconds + (Touch - Beside(s, c.Pos).a) / c.Type.Speed));
            case CraftState.Taxiing when c.Strip != 0: return (0, 8);
            case CraftState.Taxiing when c.Dest == 0: { float left = 0; for (int i = c.Along; i < Math.Min(c.Hold, c.Route.Count - 1); i++) left += Vector2.Distance(PointOf(c.Route[i]), PointOf(c.Route[i + 1])) / TaxiSpeed(c.Route[i]); return (left + 2, left + 2 + OffSeconds); }
            case CraftState.Holding: return (0, OffSeconds);
            case CraftState.Circuit:
                if (t is null || t.Student && c.Laps <= 0) return null; float at = ToGo(c, s) / c.Type.Speed;
                return (MathF.Max(0, at - LiveTuning.Commit / c.Type.Speed), at + (t.Student ? TouchSeconds + (t.FirstSolo ? 6 : 0) : t.Next is { } m ? (float)m.Takes * Tuning.SecondsPerGameMinute : 25));
            default: return null;
        }
    }
    static bool Settled(Craft c) => c.Told == Told.Go || c.State is CraftState.Landing or CraftState.TakingOff or CraftState.Touching || c.State == CraftState.Taxiing && c.Strip != 0;
    bool Meet(Craft c, Craft o, float spare) => Wants(c) is { } x && Wants(o) is { } y && x.from < y.to + spare && y.from < x.to + spare;

    /// <summary>Whether a plane standing at the edge of the runway is in the way of one that wants to land.</summary>
    public Craft? ExitBlockedBy(Craft c)
    {
        if (c.State != CraftState.Circuit || TripOf(c) is not { Student: false } t || LiveStrip(c) is not { } s || Ground.Find(t.Spot) is not { } spot) return null;
        return LandingRoute(s, c.Type, spot) is not { } way ? null : Crafts.Find(o => o.State == CraftState.Holding && o.Hold >= 0 && o.Hold < o.Route.Count && way.Contains(o.Route[o.Hold]));
    }

    // ---- Every half second: who asks, and who helps himself ----

    void StepLive()
    {
        if (!Live) return; int spare = (int)LiveTuning.Margin; bool soon = false; EndWaits();
        var active = Crafts.Where(c => Wants(c) is not null).ToList();
        foreach (var c in active)
        {
            bool open = c.Told == Told.Nothing && !Settled(c), now = c.State == CraftState.Holding || c.State == CraftState.Circuit && !c.Over && c.Flies is CircuitLeg.Joining or CircuitLeg.Crosswind or CircuitLeg.Downwind && Wants(c)!.Value.from < LiveTuning.AskAhead;
            if (!open) { c.Asks = false; continue; }
            bool rival = false, clear = true;
            foreach (var o in active)
            {
                if (o == c || o.Told == Told.Wait || !Meet(c, o, spare)) continue; clear = false;
                if (!Settled(o) && !(o.State == CraftState.Circuit && o.Over)) rival = true;
            }
            if (rival) soon = true;
            if (c.State == CraftState.Taxiing) { c.Asks = false; continue; }
            if (!now) { c.Asks = false; continue; }
            // In the air it makes up its mind where it turns in, and not before, so that the player can still let somebody else go first.
            bool undecided = c.State == CraftState.Circuit && !(c.Flies == CircuitLeg.Downwind && Beside(LiveStrip(c)!, c.Pos).a <= -LiveTuning.TurnIn + 90);
            if (clear && !undecided && (c.State != CraftState.Circuit || ExitBlockedBy(c) is null)) { c.Told = Told.Go; c.Asks = false; continue; }
            if (c.AskedAt == 0 && rival) c.AskedAt = Now;
            // Nobody answers: safe but slow.
            if (c.State == CraftState.Holding && (Now > c.Due + LiveTuning.NextGap || Minute > Dusk - LiveTuning.HurryBeforeDusk) && (!active.Exists(o => o != c && o.Told != Told.Wait && Meet(c, o, 1)) || Now > c.Due + LiveTuning.JustGo)) { c.Told = Told.Go; c.Asks = false; continue; }
            if (c.State == CraftState.Circuit && c.Rounds > 0 && (c.Rounds > 1 || !active.Exists(o => o != c && Settled(o) && Meet(c, o, 1)))) { c.Told = Told.Go; c.Asks = false; continue; }
            c.Asks = rival;
        }
        foreach (var c in Crafts) { if (c.State is CraftState.Away or CraftState.Landing or CraftState.TakingOff or CraftState.Touching) c.Asks = false; if (c.Asks) soon = true; }
        if (soon) CalmSince = Now; else if (CalmSince == 0) CalmSince = Now - LiveTuning.CalmFor;
        StepLessons();
    }

    /// <summary>Whether a plane that is ready may set off for the runway. It does by itself, unless it would stand where a plane about to land has to get off.</summary>
    bool MayTaxi(Craft c, Thing at)
    {
        var s = LiveStrip(c); var way = s is null ? null : TakeoffRoute(s, c.Type, at); int on = way?.FindIndex(IsSection) ?? -1;
        if (c.Due == 0) { c.Due = Now + (way is null ? 5 : (Arrivals(way, 0, 5)[Math.Max(0, on)] + 15) / Tuning.SecondsPerGameMinute); c.Told = Told.Nothing; }
        if (Minute > Dusk - LiveTuning.LastTaxi && s is not null && !s.Lit) { c.Asks = false; c.Why = "it's too close to dark to set off"; return false; }
        if (c.Told == Told.Wait) { c.Asks = false; c.Why = "you told it to wait"; return false; }
        if (c.Told == Told.Go || way is null || on <= 0) { c.Asks = false; return true; }
        var lands = Crafts.Find(o => o.State == CraftState.Circuit && !o.Over && o.Told != Told.Wait && TripOf(o) is { Student: false } t && Wants(o) is { } w && w.from < LiveTuning.ExitAhead && Ground.Find(t.Spot) is { } spot && LandingRoute(s!, o.Type, spot)?.Contains(way[on - 1]) == true);
        if (lands is null || Now > c.Due + LiveTuning.NextGap) { c.Asks = false; return true; }
        c.Asks = true; if (c.AskedAt == 0) c.AskedAt = Now; c.Why = $"{NameOf(lands)} needs the same taxiway to get off the runway"; return false;
    }

    // ---- In the air ----

    void Join(Craft c, Trip t, Slot m, Strip s)
    {
        c.Trip = t.Id; t.Craft = c.Id; c.State = CraftState.Circuit; c.Flies = CircuitLeg.Joining; c.Told = Told.Nothing; c.Over = c.Asks = false; c.Rounds = 0; c.AskedAt = 0; c.At = c.Dest = c.Strip = 0; c.Route = []; c.Lets.Clear(); c.Why = "";
        c.Pos = s.Start + s.Along * (s.Length * Grounds.Cell / 2) + Side(s) * (LiveTuning.Wide + LiveTuning.JoinFrom); c.Heading = Angle(-Side(s)); c.Speed = c.Type.Speed; c.Tier = Enumerable.Range(0, 99).First(k => !Crafts.Exists(o => o != c && o.State is CraftState.Circuit or CraftState.Touching && o.Tier == k)); c.Height = High(c); c.WaitFrom = m.At;
        c.Due = Now + ToGo(c, s) / c.Type.Speed / Tuning.SecondsPerGameMinute; m.Started = true; m.At = c.Due;
    }
    static float High(Craft c) => LiveTuning.CircuitHeight + c.Tier * 6;
    /// <summary>Nobody else is where planes join just now.</summary>
    bool JoinFree(Strip s) { var at = s.Start + s.Along * (s.Length * Grounds.Cell / 2) + Side(s) * (LiveTuning.Wide + LiveTuning.JoinFrom); return !Crafts.Exists(c => c.State == CraftState.Circuit && Vector2.Distance(c.Pos, at) < LiveTuning.KeepBehind); }
    static double JoinMinutes(FieldPlane p, Strip s) => (LiveTuning.JoinFrom + s.Length * Grounds.Cell / 2 + 2 * LiveTuning.TurnIn + LiveTuning.Wide + Touch) / p.Speed / Tuning.SecondsPerGameMinute;

    void StepCircuit(Craft c)
    {
        var t = TripOf(c); var s = LiveStrip(c) ?? Ground.Strips.Find(s => s.CantUse(c.Type) is null) ?? Ground.Strips.FirstOrDefault(); if (t is null || s is null) { c.State = CraftState.Away; return; }
        var (a, b) = Beside(s, c.Pos); float turn = c.Type.Speed / LiveTuning.TurnRate; const float W = LiveTuning.Wide, In = LiveTuning.TurnIn; bool leaves = t.Student && c.Laps <= 0;
        switch (c.Flies)
        {
            case CircuitLeg.Joining when b <= W + turn: c.Flies = CircuitLeg.Downwind; break;
            case CircuitLeg.Upwind when leaves && a > Turn(s) + 700: c.State = CraftState.Away; c.Height = 0; c.Trip = 0; End(t); return;
            case CircuitLeg.Upwind when !leaves && a >= Turn(s) - turn && c.Height > 25: c.Flies = CircuitLeg.Crosswind; c.Over = false; if (c.Told == Told.Wait) c.Told = Told.Nothing; break;
            case CircuitLeg.Crosswind when b >= W - turn: c.Flies = CircuitLeg.Downwind; break;
            case CircuitLeg.Downwind when a <= -In + turn:
                if (Minute > (t.Student ? Dusk - 30 : Dusk + 10) || Now > c.Due + FieldTuning.GiveUpAfter) { if (t.Student) c.Laps = 0; else { GiveUpLanding(c, t); return; } }
                if (c.Told == Told.Go) c.Flies = CircuitLeg.Base; else if (a <= -In - LiveTuning.FlyOn || leaves) { c.Flies = CircuitLeg.Base; c.Over = true; c.Rounds++; if (c.Told == Told.Wait) c.Told = Told.Nothing; } break;
            case CircuitLeg.Base when b <= turn + (c.Over ? 45 : 0): c.Flies = CircuitLeg.Final; break;
            case CircuitLeg.Final when c.Over && a > Touch: c.Flies = CircuitLeg.Upwind; break;
            case CircuitLeg.Final when !c.Over && a >= Touch - LiveTuning.Commit: if (Settle(c, t, s)) return; break;
        }
        var way = c.Flies switch { CircuitLeg.Upwind or CircuitLeg.Final => s.Along, CircuitLeg.Crosswind => Side(s), CircuitLeg.Downwind => -s.Along, _ => -Side(s) };
        // Drift back onto the line of this leg.
        float off = c.Flies switch { CircuitLeg.Upwind => c.Over ? b - 45 : b, CircuitLeg.Final => c.Over ? b - 45 : b, CircuitLeg.Downwind => b - W, _ => 0 }; if (off != 0) way = Vector2.Normalize(way - Side(s) * Math.Clamp(off / 70, -0.7f, 0.7f));
        float by = MathF.IEEERemainder(Angle(way) - c.Heading, MathF.Tau); c.Heading += Math.Clamp(by, -LiveTuning.TurnRate * Tuning.Tick, LiveTuning.TurnRate * Tuning.Tick);
        // Nobody flies into the plane in front.
        float speed = c.Type.Speed; var dir = new Vector2(MathF.Cos(c.Heading), MathF.Sin(c.Heading));
        foreach (var o in Crafts) if (o != c && o.State == CraftState.Circuit && (o.Over == c.Over || c.Flies is CircuitLeg.Upwind or CircuitLeg.Crosswind))
            { var d = o.Pos - c.Pos; float far = d.Length(); bool ahead = Vector2.Dot(d, dir) > 0.5f * far; if ((o.Flies == c.Flies || o.Flies == c.Flies + 1 && c.Flies != CircuitLeg.Joining) && ahead && far < LiveTuning.KeepBehind) speed = MathF.Min(speed, MathF.Max(c.Type.Speed * 0.7f, o.Speed * (far < 90 ? 0.9f : 1))); else if (c.Flies == CircuitLeg.Joining && o.Flies == CircuitLeg.Downwind && far < 260) speed = MathF.Min(speed, c.Type.Speed * 0.7f); }
        c.Speed += Math.Clamp(speed - c.Speed, -2 * Tuning.Tick, 2 * Tuning.Tick); c.Pos += dir * c.Speed * Tuning.Tick;
        float high = c.Over || c.Flies < CircuitLeg.Base ? High(c) + (c.Over ? 21 : 0) : MathF.Max((Touch - a) * 0.055f, c.Flies == CircuitLeg.Base ? 27 : 0);
        c.Height += Math.Clamp(high - c.Height, -LiveTuning.Climb * 1.6f * Tuning.Tick, LiveTuning.Climb * Tuning.Tick);
    }

    /// <summary>The last moment to decide: down, or round again. True if it lands.</summary>
    bool Settle(Craft c, Trip t, Strip s)
    {
        string why = "";
        if (s.ClosedAt(Now)) why = "the runway is closed"; else if (TooDark(s)) why = "it's too dark";
        else if (!StripFree(s)) why = Crafts.Find(o => o.Strip == s.Id) is { } on ? $"{NameOf(on)} was still on the runway" : "a builders' truck was on the runway";
        else if (t.Student) { c.Strip = s.Id; c.State = CraftState.Touching; c.Mark = 0; c.Pos = s.Start + s.Along * Beside(s, c.Pos).a; c.Heading = Angle(s.Along); c.Told = Told.Nothing; return true; }
        else
        {
            var spot = Ground.Find(t.Spot);
            if (spot is null || t.Visitor && (!SpotFree(spot, c) || spot.Pilot != 0)) { spot = FreeSpots(t, Now, Math.Max(GoneBy(t), Now + FieldTuning.ShortestStay), true).FirstOrDefault(x => SpotFree(x, c)); if (spot is not null) { t.Spot = spot.Id; Measure(t); } }
            if (spot is null) why = $"no {ParkingFor(c.Type)} is free";
            else
            {
                Thing to = spot; List<int>? r = null;
                if (t.WantsFuel && !c.Fueled && UsesPump(c.Type)) foreach (var pump in Ground.Things.Where(p => p.Kind == ThingKind.Pump)) if (PlaceFree(pump, c) && LandingRoute(s, c.Type, pump) is { } way && Free(way) && MeetsLanding(c, s, way, pump) is null) { to = pump; r = way; break; }
                r ??= LandingRoute(s, c.Type, spot);
                if (r is null) why = "there is no way from the runway to its parking place";
                else if (!Free(r)) why = "another runway on its way in was busy";
                else if (to == spot && MeetsLanding(c, s, r, to) is { } who) why = $"{NameOf(who)}'s plane blocked the way off the runway";
                else { c.WantsFuel = t.WantsFuel && !c.Fueled; c.Told = Told.Nothing; double due = c.Due; Land(c, s, r, to); c.Due = due; return true; }
            }
        }
        c.Over = true; c.Told = Told.Nothing; c.Rounds++; LiveToday.GoArounds++; string text = $"{NameOf(c)} went around: {why}."; Tell(text, -1); WentAround?.Invoke(c, text); return false;
    }

    void GiveUpLanding(Craft c, Trip t) { c.Height = 0; c.Told = Told.Nothing; c.Due = 0; Divert(c, t, t.Next!); }

    /// <summary>A student's touch-and-go: down, slower, and off again.</summary>
    void StepTouch(Craft c)
    {
        var s = Ground.Strips.Find(s => s.Id == c.Strip)!; var t = TripOf(c)!; float a = Beside(s, c.Pos).a, v = c.Type.Speed;
        if (c.Mark == 0)
        {
            c.Height = MathF.Max(0, (Touch - a) * 0.055f);
            if (c.Height <= 0)
            {
                c.Mark = 1; c.Laps--; var day = LiveToday; day.Touches++; day.Hours[(int)Minute / 60]++; Earn(MoneyKind.Landing, LiveTuning.StudentFee); Paid?.Invoke(c.Pos, LiveTuning.StudentFee);
                double wait = Now - c.Due; if (wait > LiveTuning.Lap) Please(MathF.Max(LiveTuning.StudentWorst, LiveTuning.PerMinute * LiveTuning.StudentMinds * (float)(wait - LiveTuning.Lap)));
                else if (day.StudentGoodwill < LiveTuning.StudentGoodwillDay) { day.StudentGoodwill += LiveTuning.StudentGoodwill; Goodwill = Math.Min(100, Goodwill + LiveTuning.StudentGoodwill); }
            }
        }
        else if (c.Mark == 1) { c.Speed -= FieldTuning.DirtBrake * Tuning.Tick; if (c.Speed < v * (t.FirstSolo ? 0.45f : 0.65f)) c.Mark = 2; }
        else
        {
            c.Speed = MathF.Min(v, c.Speed + (s.AllPaved ? FieldTuning.PavedPull : FieldTuning.DirtPull) * Tuning.Tick); if (c.Speed >= v * 0.98f) c.Height += LiveTuning.Climb * 1.3f * Tuning.Tick;
            if (c.Height > 10) { c.Strip = 0; c.State = CraftState.Circuit; c.Flies = CircuitLeg.Upwind; c.Over = false; c.Rounds = 0; c.AskedAt = 0; c.Due = Now + ToGo(c, s) / v / Tuning.SecondsPerGameMinute; }
        }
        c.Pos += s.Along * c.Speed * Tuning.Tick;
    }

    // ---- Who turns up ----

    /// <summary>The start of the trial, and of the usual game to compare it with: more based pilots, more parking, then a fresh day.</summary>
    internal void StartTrial()
    {
        Thing Put(ThingKind k, int x, int y, int rot = 0) { var t = new Thing { Id = NextId++, Kind = k, X = x, Y = y, Rot = rot }; Ground.Things.Add(t); return t; }
        foreach (int x in new[] { 50, 52 }) Settle(x == 50 ? Waiting.First(p => p.WantsHangar) : MakePilot(true), Put(ThingKind.Hangar, x, 16)); var places = new[] { 58, 60, 62, 64, 66 }.Select(x => Put(ThingKind.TieDown, x, 16)).ToList();
        Settle(Waiting.First(p => !p.WantsHangar), places[4]); Settle(MakePilot(false), Ground.Things.Where(t => t.Kind == ThingKind.TieDown).Skip(2).First()); Put(ThingKind.Pump, 56, 13, 2);
        Money = 4000; Goodwill = 55; if (Live) Students = LiveTuning.MostStudents; Today.Goodwill = Goodwill; Coming.Clear(); PlanDay(first: false); if (!Live) return;
        // One clear choice to begin with: somebody wants to land just as somebody else is ready to go.
        var early = Locals.First(); double at = Math.Floor(Now / 1440) * 1440 + 7 * 60; Coming.RemoveAll(c => c.pilot == early.Id); Coming.Add((at - 60, false, early.Id, (int)at, 70)); Coming.Add((at - 15, true, 0, (int)at + 7, 90));
    }

    void StepLessons()
    {
        int here = Trips.Count(t => t.Student && t.State == TripState.Booked); if (here >= Students || Now < NextLesson || !InWave(Now) || !InWave(Now + 30)) return;
        if (Ground.Strips.Find(s => s.CantUse(FieldPlane.Get("guzzy-127")) is null && !s.ClosedAt(Now)) is not { } strip || !JoinFree(strip) || Stops(FieldPlane.Get("guzzy-127"), true, Now) is not null) return;
        var t = new Trip { Id = NextId++, Name = NewName(), Plane = "guzzy-127", Paint = Dice(300), State = TripState.Booked, Asked = Now, Student = true, FirstSolo = Dice() < LiveTuning.FirstSoloShare }; t.Moves.Add(new Slot { Landing = true, At = Now }); Measure(t); Trips.Add(t);
        var c = new Craft { Id = NextId++, Plane = t.Plane, Paint = t.Paint, Laps = LiveTuning.Laps.from + Dice(LiveTuning.Laps.to - LiveTuning.Laps.from + 1) }; Crafts.Add(c); Join(c, t, t.Moves[0], strip);
        NextLesson = Now + LiveTuning.BetweenLessons.from + Dice(LiveTuning.BetweenLessons.to - LiveTuning.BetweenLessons.from);
    }

    /// <summary>Flights in a wave come in small groups, so that there is something to sort out.</summary>
    double WaveTime(double from, double to)
    {
        double u = Dice(); int w = u < LiveTuning.WaveShare ? 0 : u < 2 * LiveTuning.WaveShare ? 1 : -1; if (w < 0 || LiveTuning.Waves[w].to < from) return from + Dice() * Math.Max(0, to - from);
        var (a, b) = LiveTuning.Waves[w]; double t = a + 10 + Dice((b - a - 20) / LiveTuning.GroupEvery + 1) * LiveTuning.GroupEvery + Between(-LiveTuning.GroupWide, LiveTuning.GroupWide); return Math.Clamp(t, from, to);
    }

    /// <summary>People who don't book: they get ready, or come over the hill. Overnight guests still ask first, because they need a place.</summary>
    void StepComing()
    {
        for (int i = Coming.Count - 1; i >= 0; i--)
        {
            var c = Coming[i]; bool asks = c.visitor && (c.stay >= 600 || c.first > Math.Floor(Now / 1440 + 1) * 1440);
            if (asks ? c.at > Now : c.first > Now + (c.visitor ? 16 : 50)) continue; Coming.RemoveAt(i);
            if (!c.visitor && !(Pilots.Find(p => p.Id == c.pilot) is { Home: not 0 } own && Crafts.Exists(x => x.Pilot == own.Id && x.State is CraftState.Parked or CraftState.Away) && !Trips.Exists(t => t.Pilot == own.Id && t.State != TripState.Over))) continue;
            if (Ask(c.visitor ? null : Pilots.Find(p => p.Id == c.pilot), c.first, c.stay) is not { } trip || asks) continue;
            trip.State = TripState.Booked; trip.Days = 1; if (c.visitor) trip.LowFuel = Dice() < LiveTuning.LowFuelShare; if (trip.LowFuel) trip.WantsFuel = true;
        }
    }

    /// <summary>Planes that are due to land come into the circuit, a few minutes early or late.</summary>
    void Arrive(Trip t, Slot m)
    {
        if (Ground.Strips.Find(s => s.CantUse(t.Type) is null) is not { } s || Now < m.At + (t.Id * 37 % 17 - 8) - JoinMinutes(t.Type, s) || !JoinFree(s)) return;
        if (Minute > Dusk - 5 && !t.Visitor && m.At < Now - 60) return;
        if (t.Visitor && !(Ground.Find(t.Spot) is { Pilot: 0 } had && !Going(had)))
        {
            var spot = FreeSpots(t, Now, Math.Max(GoneBy(t), Now + FieldTuning.ShortestStay), true).OrderBy(x => Crafts.Exists(o => o.At == x.Id)).FirstOrDefault();
            if (spot is null) { End(t, "no tie-down was free"); LiveToday.TurnedAway++; Please(LiveTuning.TurnedAway); Tell($"{t.Name} flew on: no free tie-down.", -1); return; }
            t.Spot = spot.Id; Measure(t);
        }
        var c = Crafts.Find(c => c.Id == t.Craft) ?? Crafts.Find(c => t.Pilot != 0 && c.Pilot == t.Pilot); if (c is null) { c = new Craft { Id = NextId++, Plane = t.Plane, Paint = t.Paint, Pilot = t.Pilot }; Crafts.Add(c); }
        Join(c, t, m, s);
    }

    /// <summary>Goodwill for a flight, by how long it waited for the runway. Flying round once costs nothing.</summary>
    void ScoreLive(Trip t, Slot m, Craft c)
    {
        double wait = Math.Max(0, Now - c.Due); var day = LiveToday; if (m.Landing) day.Landings++; else day.Takeoffs++; day.Hours[(int)Minute / 60]++; day.Waited += wait; if (wait > day.Worst) (day.Worst, day.WorstName) = (wait, t.Name); c.Due = 0; c.AskedAt = 0; c.Rounds = 0;
        if (t.LowFuel && m.Landing && wait > LiveTuning.LowFuelFor) { Please(t, LiveTuning.LowFuelWait); Tell($"{t.Name} was low on fuel and waited {wait:F0} min to land.", -1); return; }
        if (wait <= LiveTuning.Lap) { Please(t, FieldTuning.GoodFlight * (float)(wait <= LiveTuning.Prompt ? 1.2 : 1 - (wait - LiveTuning.Prompt) / (LiveTuning.Lap - LiveTuning.Prompt))); return; }
        Please(t, MathF.Max(LiveTuning.WorstWait, LiveTuning.PerMinute * (float)(wait - LiveTuning.Lap))); if (wait > LiveTuning.Lap + 5) Tell($"{t.Name} waited {wait:F0} min to {(m.Landing ? "land" : "take off")}.", -1);
    }

    /// <summary>Landings and takeoffs expected in each half hour of today that are still to come, for the board. Students aren't in it.</summary>
    public int[] Expected()
    {
        var n = new int[48]; double day = Math.Floor(Now / 1440) * 1440; void Add(double at) { int i = (int)((at - day) / 30); if (at >= Now - 30 && i is >= 0 and < 48) n[i]++; }
        foreach (var c in Coming) { Add(c.first); Add(c.first + c.stay); } foreach (var t in Trips) if (t.State == TripState.Booked && !t.Student) foreach (var m in t.Moves) if (!m.Done) Add(m.At); return n;
    }
}
