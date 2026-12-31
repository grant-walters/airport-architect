using System.Text.Json.Serialization;

namespace AirportSim;

public enum SkyKind { Fog, Rain, Wind, Storm }

/// <summary>A few hours of weather that matters for flying. Times are game minutes since the first midnight.</summary>
public sealed record Spell(SkyKind Kind, double From, double To, int Knots = 0)
{
    public bool Covers(double at) => at >= From && at < To;
    [JsonIgnore] public string Word => Kind switch { SkyKind.Fog => "fog", SkyKind.Rain => "rain", SkyKind.Storm => "thunderstorm", _ => "strong wind" };
}

/// <summary>
/// Weather that changes what can fly. It is worked out from the day number alone, so it takes no part in any other chance, and the forecast
/// for today and tomorrow is always right. A flight is never lost to it: whoever can't fly waits and gets the first time after it that fits.
/// </summary>
public sealed partial class Aerodrome
{
    /// <summary>Decides the weather of every day. Saves from before there was weather get theirs when they are opened.</summary>
    public ulong SkyLuck;
    /// <summary>The first day that can have weather.</summary>
    public int SkyFrom = FieldTuning.FirstWeatherDay;
    /// <summary>Switches weather off altogether.</summary>
    public bool ClearSkies;
    /// <summary>Allows thunderstorms, which stop all flying, fueling and building outside for a while. Off unless the player wants them; meant as a sandbox option.</summary>
    public bool Thunderstorms;
    public int ToldToday, ToldAhead;

    /// <summary>What the weather does on a day, whether or not the forecast shows it yet.</summary>
    Spell? SpellOn(int day)
    {
        if (ClearSkies || day < SkyFrom) return null;
        ulong at = SkyLuck + (ulong)day * 0xD1B54A32D192ED03;
        double Roll() { ulong z = at += 0x9E3779B97F4A7C15; z = (z ^ z >> 30) * 0xBF58476D1CE4E5B9; z = (z ^ z >> 27) * 0x94D049BB133111EB; return ((z ^ z >> 31) >> 11) * (1.0 / (1ul << 53)); }
        double kind = Roll(), start = Roll(), length = Roll(), strength = Roll(), midnight = (day - 1) * 1440.0;
        Spell Make(SkyKind k, (int from, int to) begins, (int from, int to) lasts, int knots = 0) { double f = Round(begins.from + start * (begins.to - begins.from)); return new(k, midnight + f, midnight + f + Round(lasts.from + length * (lasts.to - lasts.from)), knots); }
        if ((kind -= FieldTuning.FogChance) < 0) return Make(SkyKind.Fog, FieldTuning.FogBegins, FieldTuning.FogLasts);
        if ((kind -= FieldTuning.WindChance) < 0) return Make(SkyKind.Wind, FieldTuning.WindBegins, FieldTuning.WindLasts, (int)(FieldTuning.WindKnots.from + strength * (FieldTuning.WindKnots.to - FieldTuning.WindKnots.from)));
        if ((kind -= FieldTuning.RainChance) < 0) return Make(SkyKind.Rain, FieldTuning.RainBegins, FieldTuning.RainLasts);
        return Thunderstorms && (kind -= FieldTuning.StormChance) < 0 ? Make(SkyKind.Storm, FieldTuning.StormBegins, FieldTuning.StormLasts) : null;
    }

    static int DayOf(double at) => (int)Math.Floor(at / 1440) + 1;
    /// <summary>The weather forecast for a day, or null if it is clear or further ahead than tomorrow.</summary>
    public Spell? Forecast(int day) => day <= Day + 1 ? SpellOn(day) : null;
    /// <summary>The forecast for one moment.</summary>
    public Spell? WeatherAt(double at) => Forecast(DayOf(at)) is { } s && s.Covers(at) ? s : null;

    /// <summary>The weather that keeps this plane from landing or taking off at that time, or null.</summary>
    public Spell? Stops(FieldPlane p, bool landing, double at) => WeatherAt(at) is { } s && (s.Kind == SkyKind.Storm || s.Kind == SkyKind.Wind && s.Knots > p.Wind || s.Kind == SkyKind.Fog && landing && !Ground.Strips.Exists(r => r.Beam && r.CantUse(p) is null)) ? s : null;
    /// <summary>Lightning is close, so nobody fuels planes or builds outside.</summary>
    [JsonIgnore] public bool Lightning => WeatherAt(Now)?.Kind == SkyKind.Storm;
    /// <summary>What the weather would do to this landing or takeoff at that time, or null.</summary>
    public string? InTheSky(Trip t, Slot m, double at) => Stops(t.Type, m.Landing, at) is { } s ? TooMuch(t.Type, s) : null;
    static string TooMuch(FieldPlane p, Spell s) => s.Kind == SkyKind.Storm ? $"Thunderstorm until {Planner.Clock(s.To % 1440)}. Nobody can land or take off." : s.Kind == SkyKind.Fog ? $"Fog until {Planner.Clock(s.To % 1440)}. Nobody can land before it lifts." : $"Strong wind until {Planner.Clock(s.To % 1440)}, too much for a {p.Type.Name}.";

    /// <summary>Extra minutes the next landing has to stay behind one at this time, because the runway is wet.</summary>
    public double WetGap(Slot m, double at) => m.Landing && WeatherAt(at)?.Kind == SkyKind.Rain ? FieldTuning.WetGap : 0;

    /// <summary>Booked landings and takeoffs that this weather would hold up.</summary>
    public List<(Trip t, Slot m)> Caught(Spell s) => [.. Trips.Where(t => t.State == TripState.Booked).SelectMany(t => t.Moves.Where(m => !m.Done && !m.Started && !m.Guess && s.Covers(m.At) && Stops(t.Type, m.Landing, m.At) is not null).Select(m => (t, m)))];

    /// <summary>What a spell means for flying, in plain words.</summary>
    public string Explain(Spell s)
    {
        string when = $"{Planner.Clock(s.From % 1440)} to {Planner.Clock(s.To % 1440)}";
        if (s.Kind == SkyKind.Storm) return $"Thunderstorm {when}. Nobody lands, takes off, fuels or builds outside while lightning is close.";
        if (s.Kind == SkyKind.Rain) return $"Rain {when}. The runway gets slippery, so landings need {FieldTuning.WetGap:F0} more minutes between them.";
        if (s.Kind == SkyKind.Fog) return $"Fog {when}. " + (Ground.Strips.Exists(r => r.Beam) ? "The landing beam guides planes down, so they can still land." : "Nobody can land before it lifts. Takeoffs are fine.");
        var small = FieldPlane.All.Where(p => p.Wind < s.Knots && (p.Local + p.Visitor > 0 || Stage >= 2 && p.Calls > 0)).Select(p => p.Type.Name).ToList();
        return $"Strong wind {when}, {s.Knots} knots. " + (small.Count == 0 ? "Planes here can take it." : $"Too much for the {string.Join(" and the ", small)}, which can't land or take off.");
    }

    /// <summary>Says in the morning what today brings, and in the evening what tomorrow does.</summary>
    void TellForecast()
    {
        void Say(int day, string name)
        {
            if (Forecast(day) is not { } s) return; int n = Caught(s).Count;
            Tell($"{name}: {char.ToLower(Explain(s)[0])}{Explain(s)[1..]}{(n == 0 ? "" : n == 1 ? " One booked flight is in it." : $" {n} booked flights are in it.")}");
        }
        if (ToldToday < Day && Minute >= FieldTuning.ForecastToday) { ToldToday = Day; Say(Day, "Today"); }
        if (ToldAhead < Day && Minute >= FieldTuning.ForecastAhead) { ToldAhead = Day; Say(Day + 1, "Tomorrow"); }
    }

    // ---- Waiting it out ----

    /// <summary>A flight that is due, or late and caught, in weather it can't fly in gets the first time afterwards that fits, today or in the days after.</summary>
    void WaitOut(Trip t, Slot m, Spell s) => WaitOut(t, m, s, s.To, $"of the {s.Word}");
    void WaitOut(Trip t, Slot m, Spell s, double end, string why)
    {
        double was = m.At; bool here = t.Visitor && !m.Landing; var (first, second) = After(t, end);
        if (!m.Landing) foreach (var x in Parties) if (x.Trip == t.Id) GoHome(x);
        foreach (var (x, at) in new[] { (t.Moves[0], first), (t.Moves[^1], second) }) if (!x.Done && x.At != at) { Agreed(t, x, at); x.At = at; x.Wanted = null; }
        m.HeldBy = s.Word; m.HeldFrom = was;
        if (t.Visitor && !t.Moves[0].Done && AnySpot(t, first, second + Unsure(t)) is { } spot) t.Spot = spot.Id;
        if (here && DayOf(m.At) > DayOf(was)) Earn(MoneyKind.VisitorParking, NightFee(t) * (DayOf(m.At) - DayOf(was)));
        if (!t.MovingIn) Please(t, FieldTuning.WaitedOut);
        Measure(t);
        Tell($"{t.Name} can't {(m.Landing ? "land" : "take off")} at {Planner.Clock(was % 1440)} because {why}, and will {(m.Landing ? "land" : "leave")} {When(m.At)} instead.", 0, Ground.Find(t.Spot)?.Center);
        if (!here) return;
        // Whoever has its spot next gets another one, or comes later if there is none.
        for (int i = 0; i < 9 && MakeRoom(t, m.At, true, tight: false) is { } next; i++)
        {
            if (next.Moves[0].Started) { StaysOn(t, m.At); return; }
            WaitOut(next, next.Moves[0], s, m.At + 10, $"{t.Name} is still on the only spot for it, held up by the {s.Word}");
        }
    }

    /// <summary>
    /// The weather turned while this plane was on its way to the runway, so it goes back to its parking place and waits there.
    /// False if there is no way back just now, because others are behind it.
    /// </summary>
    bool TurnBack(Craft c, Spell s)
    {
        if (Trips.Find(t => t.Id == c.Trip) is not { State: TripState.Booked, Next: { Landing: false } m } t || Ground.Find(c.Pilot != 0 ? Pilots.Find(p => p.Id == c.Pilot)?.Home ?? 0 : t.Spot) is not { } home || !PlaceFree(home, c)) return false;
        if (c.Hold < 0 || c.Hold >= c.Route.Count || IsSection(c.Route[c.Hold]) || Doors(home) is not { Count: > 0 } doors || FindRoute([c.Route[c.Hold]], doors.Contains) is not { } r) return false;
        var crossed = r.Where(IsSection).Select(StripOf).Distinct().ToList(); if (crossed.Exists(x => x.Id != c.Strip && !StripFree(x))) return false;
        var wide = Widen(r, null, home); if (InTheWay(wide, c, wide.Count - 1, false, 5, -1, crossed.Count > 0 ? crossed[0].Id : 0) is not null) return false;
        var pts = new List<System.Numerics.Vector2> { c.Pos }; AddRoute(pts, r, 1); pts.Add(DoorPoint(home, c)); pts.Add(ParkPoint(home, c));
        c.Strip = crossed.Count > 0 ? crossed[0].Id : 0; Follow(c, pts, wide, home.Id, 7); c.State = CraftState.Taxiing; c.Hold = -1; c.Runway = 0; c.Why = ""; c.TurnedBack = true; m.Started = false;
        WaitOut(t, m, s); return true;
    }

    (double first, double second) After(Trip t, double end)
    {
        double a = t.Moves[0].At, b = t.Moves[^1].At, stay = b - a, midnight = Math.Floor(end / 1440) * 1440; bool one = t.Moves.Count < 2 || t.Moves[0].Done;
        // Without a second trip of the same pilot in between.
        bool Busy(double f, double e) => t.Pilot != 0 && Trips.Exists(o => o != t && o.Pilot == t.Pilot && o.State == TripState.Booked && o.Moves[0].At < e + 20 && f < o.Moves[^1].At + 20);
        for (int day = 0; day < 4; day++)
        {
            double from = Round(Math.Max(day == 0 ? end : midnight + day * 1440 + FieldTuning.Dawn + 30, Now + FieldTuning.MoveNotice)), dusk = midnight + day * 1440 + Dusk;
            for (double x = from; x <= dusk; x += FieldTuning.SlotStep)
            {
                if (one) { if (Clash(t, t.Moves[^1], x) is null) return (t.Moves[0].Done ? a : x, x); continue; }
                if (Clash(t, t.Moves[0], x) is not null) continue;
                double back = t.Visitor && b - x >= FieldTuning.ShortestStay ? b : x + stay; if (stay < 1440 && back > dusk) back = Math.Floor(dusk / FieldTuning.SlotStep) * FieldTuning.SlotStep;      // a shorter flight, to be down by dusk
                for (int d = 0; d <= 60; d += FieldTuning.SlotStep) foreach (double y in d == 0 ? new[] { back } : [back + d, back - d])
                    if (y >= x + FieldTuning.ShortestStay && Clash(t, t.Moves[^1], y) is null && !Busy(x, y) && (!t.Visitor || FreeSpot(t, x, y + Unsure(t)) is not null)) return (x, y);
            }
        }
        return one ? (t.Moves[0].Done ? a : end, end) : (end, Math.Max(b, end + FieldTuning.ShortestStay));       // hardly ever: go right after it, and wait in line
    }

    /// <summary>
    /// How many minutes later or earlier than asked this pilot has to fly anyway because of the weather. Nobody minds being moved out of it,
    /// so only what goes beyond counts when they are asked.
    /// </summary>
    (double later, double earlier) Excuse(Trip t)
    {
        double later = 0, earlier = 0;
        foreach (var m in t.Moves) if (!m.Done && !m.Guess && Stops(t.Type, m.Landing, m.Asked) is { } s) { later = Math.Max(later, s.To - m.Asked); earlier = Math.Max(earlier, m.Asked - s.From + FieldTuning.SlotStep); }
        return (later, earlier);
    }

    // ---- Landing in fog ----

    /// <summary>A radio beam that shows planes the way down in fog. Real airports call it an instrument landing system.</summary>
    public string? OrderBeam(Strip s)
    {
        if (s.Beam) return "It has a landing beam already.";
        if (Jobs.Exists(j => j.Strip == s.Id)) return "Builders are already busy with this runway.";
        return Order(new Work { Kind = JobKind.Beam, Strip = s.Id, Cost = FieldTuning.BeamCost, Hours = FieldTuning.BeamHours, Crew = 4 });
    }

    /// <summary>Where a landing beam stands: on grass beside the place where planes touch down, as in life.</summary>
    public System.Numerics.Vector2 BeamSpot(Strip s)
    {
        var side = new System.Numerics.Vector2(-s.Along.Y, s.Along.X);
        for (int i = FieldTuning.TouchdownSection; i < s.Length; i++) foreach (int k in new[] { -1, 1 })
        {
            var p = s.Section(i) + side * (k * (s.Wide + 1) * Grounds.Cell / 2); var (x, y) = Grounds.CellOf(p);
            if (Grounds.In(x, y) && y < Grounds.PublicRoad && Ground[Grounds.At(x, y)] == Cover.Grass && Ground.ThingAt(x, y) is null) return p;
        }
        return s.Section(0);
    }
}
