using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

public enum TripState { Asking, Booked, Over }

/// <summary>One landing or takeoff that someone wants or has been promised.</summary>
public sealed partial class Slot
{
    public bool Landing, Started, Done; public double At;
    /// <summary>Minutes the runway is taken, estimated when it was booked.</summary>
    public double Takes;
}

/// <summary>
/// One request and the flying that follows from it. A local takes off and comes back; a visitor lands and leaves again.
/// </summary>
public sealed partial class Trip
{
    public int Id, Pilot, Paint, People = 1, Flex, Craft; public string Name = "", Plane = "guzzy-127";
    public TripState State; public List<Slot> Moves = [];
    public double Asked, Deadline;
    /// <summary>The tie-down a visitor will use, or the pilot's own place.</summary>
    public int Spot;
    /// <summary>How many days in a row they'd like the same times.</summary>
    public int Days = 1;
    public bool WantsFuel, MovingIn;
    /// <summary>A visitor's party has been sent on its way after landing.</summary>
    public bool Met;
    /// <summary>Asked for more than a few hours ahead.</summary>
    public bool Ahead;
    [JsonIgnore] public bool Visitor => Pilot == 0;
    [JsonIgnore] public FieldPlane Type => FieldPlane.Get(Plane);
    [JsonIgnore] public Slot? Next => Moves.Find(m => !m.Done);
    [JsonIgnore] public int Nights => Moves.Count < 2 ? 0 : (int)(Moves[1].At / 1440) - (int)(Moves[0].At / 1440);
}

/// <summary>Another time that would work, and whether the pilot is likely to take it.</summary>
public sealed record OtherTime(double First, double Second, int Shift, bool Likely);

public sealed partial class Aerodrome
{
    [JsonIgnore] public IEnumerable<Trip> Asking => Trips.Where(t => t.State == TripState.Asking);

    /// <summary>What a request brings in if it goes ahead, without repeats.</summary>
    public float Worth(Trip t) => t.Type.LandingFee + (t.WantsFuel ? t.Type.FuelProfit : 0) + (t.Visitor ? t.Nights * NightFee(t) : 0);

    // ---- Who wants to fly today ----

    void PlanDay(bool first)
    {
        double midnight = Math.Floor(Now / 1440) * 1440;
        foreach (var p in Locals) PlanPilot(p, midnight, first);
        float busy = FieldTuning.VisitorsPerDay * (0.4f + Goodwill * 0.012f) * (Weekend ? FieldTuning.WeekendFactor : 1);
        int visitors = (int)busy + (Dice() < busy % 1 ? 1 : 0);
        for (int i = 0; i < visitors; i++)
        {
            double land = midnight + FlyingTime(FieldTuning.Dawn + 45, FieldTuning.Dusk - 90);
            int stay = Dice() < 0.22 ? 1440 * (1 + Dice(2)) + (int)Between(-240, 120) : 45 + Dice(20) * 10;
            // Most ask on the day, an hour or three before. Some ask the evening before, so the next day starts with something in it.
            bool ahead = Dice() < 0.25; if (ahead) land += 1440;
            double ask = ahead ? midnight + 16 * 60 + Dice() * 240 : Math.Max(midnight + 6 * 60 + 5 + Dice() * 50, land - Between(50, 170));
            if (ask > Now && land > ask + 30) Coming.Add((ask, true, 0, (int)land, stay));
        }
        PlanJets(midnight);
    }

    void PlanPilot(Pilot p, double midnight, bool first)
    {
        if (p.Jet) return;
        double keen = p.Keen * (Weekend ? 1.25 : 1) * (0.7 + p.Mood / 200);
        double from = FieldTuning.Dawn + 30;
        for (; Dice() < keen && from < FieldTuning.Dusk - 150; keen -= 1)
        {
            double off = midnight + Math.Max(from, FlyingTime(from, FieldTuning.Dusk - 120)); int away = 50 + Dice(17) * 10;
            away = (int)Math.Min(away, midnight + FieldTuning.Dusk - 25 - off);
            double ask = Math.Max(midnight + 6 * 60 + 3 + Dice() * 25, off - Between(60, 190));
            if (first) { off = Math.Max(off, Now + 75); ask = Math.Clamp(ask, Now + 1, off - 60); first = false; }
            if (away >= 40) Coming.Add((ask, false, p.Id, (int)off, away));
            from = off - midnight + away + 90;
        }
    }

    /// <summary>Mornings and late afternoons are busiest.</summary>
    double FlyingTime(double from, double to)
    {
        double u = Dice(), t = u < 0.4 ? 8 * 60 + Dice() * 150 : u < 0.7 ? 14.5 * 60 + Dice() * 150 : from + Dice() * (to - from);
        return Math.Clamp(t, from, to);
    }

    void StepRequests()
    {
        for (int i = Coming.Count - 1; i >= 0; i--)
        {
            var c = Coming[i]; if (c.at > Now) continue;
            Coming.RemoveAt(i);
            if (c.visitor) Ask(null, c.first, c.stay);
            else if (Pilots.Find(p => p.Id == c.pilot) is { Home: not 0 } p && Crafts.Exists(x => x.Pilot == p.Id && x.State is CraftState.Parked or CraftState.Away) && !Trips.Exists(t => t.Pilot == p.Id && t.State != TripState.Over && t.Moves[^1].At + 40 > c.first && t.Moves[0].At < c.first + c.stay)) Ask(p, c.first, c.stay);
        }
        if (Ticks % 50 == 0) BreakSilence();
        foreach (var t in Asking.ToList())
        {
            if (Clerk && (t.Jet ? AutoJets : t.Visitor ? AutoVisitors : AutoLocals) && Now > t.Asked + 1 && Clashes(t).Count == 0) { Approve(t); continue; }
            if (Now < t.Deadline) continue;
            End(t); Today.Ignored++; Please(t, FieldTuning.Ignored);
            Tell($"{t.Name} never got an answer and gave up.", -1);
        }
    }

    /// <summary>After a long quiet spell in daylight, someone at the field decides to go up, or someone nearby drops in. Never a request that couldn't be met.</summary>
    void BreakSilence()
    {
        if (Minute < FieldTuning.Dawn || Minute > FieldTuning.Dusk - 150) { LastAsked = Math.Max(LastAsked, Now - FieldTuning.QuietAtMost / 2); return; }
        if (Now < LastAsked + FieldTuning.QuietAtMost || Asking.Any()) return;
        double first = Round(Now + Between(45, 80)); int stay = 40 + Dice(5) * 10; double latest = Math.Floor(Now / 1440) * 1440 + FieldTuning.Dusk - 25; if (first + stay > latest) return;
        var home = Locals.Where(p => !p.Jet && Crafts.Exists(c => c.Pilot == p.Id && c.State == CraftState.Parked) && !Trips.Exists(t => t.Pilot == p.Id && t.State != TripState.Over && t.Moves[0].At < first + stay + 60)).OrderByDescending(p => p.Keen).ToList();
        bool visit = Ground.Things.Exists(s => s.Kind == ThingKind.TieDown && s.Pilot == 0 && Ground.Lacks(s) is null && !Trips.Exists(o => o.State == TripState.Booked && o.Spot == s.Id && o.Moves[0].At - 10 < first + stay && first < o.Moves[^1].At + 20));
        if (home.Count > 0 && (!visit || Dice() < 0.5)) Ask(home[Dice(home.Count)], first, stay); else if (visit) Ask(null, first, stay); else LastAsked = Now - FieldTuning.QuietAtMost + 15;
    }

    void Ask(Pilot? p, double first, int stay)
    {
        LastAsked = Now;
        first = Round(first); double second = Round(first + stay);
        var t = new Trip { Id = NextId++, Asked = Now, State = TripState.Asking };
        if (p is null)
        {
            t.Name = NewName(); t.Plane = AnyPlane(x => x.Visitor); t.Paint = Dice(300); t.Flex = 10 + Dice(10) * 6; t.WantsFuel = Dice() < 0.55; t.People = 1 + Dice(t.Plane == "guzzy-127" ? 3 : 7);
            // Leaves in daylight.
            double day = second % 1440; if (day > FieldTuning.Dusk - 20) second += FieldTuning.Dusk - 20 - day; if (day < FieldTuning.Dawn + 15) second += FieldTuning.Dawn + 15 - day;
            if (second < first + 30) return;
            if (stay < 1440 && Dice() < 0.12) t.Days = 2 + Dice(FieldTuning.MaxSeveralDays - 1);
        }
        else { t.Pilot = p.Id; t.Name = p.Name; t.Plane = p.Plane; t.Paint = p.Paint; t.Flex = p.Flex; t.Spot = p.Home; t.WantsFuel = Dice() < p.FuelShare; t.People = 1 + Dice(p.Friends + 1); if (Dice() < 0.1) t.Days = 2 + Dice(FieldTuning.MaxSeveralDays - 1); }
        t.Ahead = first - Now > 5 * 60;
        t.Deadline = Now + (t.Ahead ? FieldTuning.AnswerMinutesAhead : FieldTuning.AnswerMinutes);
        t.Moves.Add(new Slot { Landing = p is null, At = first }); t.Moves.Add(new Slot { Landing = p is not null, At = second });
        Measure(t); Trips.Add(t); Today.Requests++;
    }

    // ---- The timetable ----

    /// <summary>Works out how long each move will keep the runway, with the taxiways as they are now.</summary>
    void Measure(Trip t) { foreach (var m in t.Moves) m.Takes = RunwayMinutes(t.Type, m.Landing, Ground.Find(t.Spot) ?? Ground.Things.Find(s => Suits(s, t.Type))); }

    static bool Overlap(Slot a, double at, Slot b) => at < b.At + b.Takes && b.At < at + a.Takes;

    /// <summary>What stands in the way of this move at this time: another flight, the dark, or a closed runway.</summary>
    string? Clash(Trip t, Slot m, double at)
    {
        double day = at % 1440;
        if (day < Dawn || day > Dusk) return $"{(m.Landing ? "Landing" : "Taking off")} at {Planner.Clock(day)} would be in the dark.";
        var open = Ground.Strips.Where(s => s.CantUse(t.Type) is null).ToList();
        if (open.Count == 0) return Ground.Strips.Count == 0 ? "There is no runway." : Ground.Strips.Select(s => s.CantUse(t.Type)).First();
        open.RemoveAll(s => s.DarkAt(day)); if (open.Count == 0) return $"The runway it needs has no lights, and {Planner.Clock(day)} is in the dark.";
        int free = open.Count(s => !s.ClosedAt(at));
        if (free == 0) return $"The runway is closed at {Planner.Clock(day)}.";
        var others = Trips.Where(o => o != t && o.State == TripState.Booked).SelectMany(o => o.Moves.Where(x => !x.Done && !x.Guess && Overlap(m, at, x)).Select(x => (o, x))).ToList();
        if (others.Count < free) return null;
        var (w, x) = others[0];
        return $"{w.Name} {(x.Landing ? "lands" : "takes off")} at {Planner.Clock(x.At % 1440)}, too close to {Planner.Clock(day)}.";
    }

    /// <summary>A free tie-down for a visitor between two times, or null.</summary>
    Thing? FreeSpot(Trip t, double from, double to) => Ground.Things.Where(s => Suits(s, t.Type) && s.Pilot == 0 && Ground.Lacks(s) is null
        && !Trips.Exists(o => o != t && o.State == TripState.Booked && o.Spot == s.Id && o.Moves[0].At - 10 < to && from < GoneBy(o) + 20)
        && !(from < Now + 60 && Crafts.Exists(c => c.At == s.Id && Trips.Find(o => o.Id == c.Trip) is not { State: TripState.Booked }))).MinBy(s => s.Kind);

    /// <summary>Everything wrong with approving this as asked. Empty means it fits.</summary>
    public List<string> Clashes(Trip t)
    {
        var list = t.Moves.Where(m => !m.Done && !m.Guess).Select(m => Clash(t, m, m.At)).Where(c => c is not null).Select(c => c!).ToList();
        if (t.Visitor && NoParking(t) is { } none) list.Add(none);
        return list;
    }
    string? NoParking(Trip t) => FreeSpot(t, t.Moves[0].At, GoneBy(t)) is null ? $"No {ParkingFor(t.Type)} is free for the whole visit." : null;

    /// <summary>Null if it can be approved at all. A clash on the runway is allowed: somebody will have to wait.</summary>
    public string? CantApprove(Trip t)
    {
        if (!Ground.Strips.Exists(s => s.CantUse(t.Type) is null)) return Clash(t, t.Moves[0], t.Moves[0].At);
        if (t.Moves.Exists(m => !m.Guess && (m.At % 1440 < Dawn || m.At % 1440 > Dusk))) return "Nobody can fly in the dark without runway lights.";
        return t.Visitor ? NoParking(t) : null;
    }

    public string? Approve(Trip t)
    {
        if (t.State != TripState.Asking) return "That request is gone.";
        if (CantApprove(t) is { } why) return why;
        Book(t); int fits = 1;
        for (int d = 1; d < t.Days; d++)
        {   // the same again on the days after
            var again = new Trip { Id = NextId++, Pilot = t.Pilot, Name = t.Name, Plane = t.Plane, Paint = t.Paint, Flex = t.Flex, People = t.People, Spot = t.Spot, WantsFuel = Dice() < 0.5, State = TripState.Asking, Asked = Now, Ahead = true };
            foreach (var m in t.Moves) again.Moves.Add(new Slot { Landing = m.Landing, At = m.At + d * 1440, Takes = m.Takes });
            if (Clashes(again).Count > 0) continue;
            Trips.Add(again); Book(again); fits++;
        }
        if (fits < t.Days) Tell($"{t.Name} can only come on {fits} of the {t.Days} days asked for.");
        return null;
    }
    void Book(Trip t)
    {
        if (t.Visitor) t.Spot = FreeSpot(t, t.Moves[0].At, GoneBy(t))!.Id;
        t.State = TripState.Booked; Measure(t);
    }

    public void Decline(Trip t) { if (t.State != TripState.Asking) return; End(t); Today.Declined++; if (Pilots.Find(p => p.Id == t.Pilot) is { } p) p.Mood = Math.Max(0, p.Mood - 1.5f); }

    /// <summary>The nearest times at which everything fits, or null if there are none within a couple of hours.</summary>
    public OtherTime? NearestFree(Trip t, double after = 0)
    {
        double a = t.Moves[0].At, b = t.Moves[1].At; after = Math.Max(after, Now + 25);
        if (t.Moves[0].Done)
        {   // already flying: only the second half can move
            for (int d = 0; d <= 600; d += FieldTuning.SlotStep) if (b + d >= after && Clash(t, t.Moves[1], b + d) is null) return new(a, b + d, d, d <= t.Flex);
            return null;
        }
        for (int d = 0; d <= FieldTuning.OfferWithin; d += FieldTuning.SlotStep)
            foreach (int s in d == 0 ? new[] { 0 } : [d, -d])
            {
                if (a + s < after || Clash(t, t.Moves[0], a + s) is not null) continue;
                for (int e = 0; e <= 60; e += FieldTuning.SlotStep)
                    foreach (int s2 in e == 0 ? new[] { 0 } : [e, -e])
                    {
                        double back = b + s + s2; if (back < a + s + 30 || !t.Moves[1].Guess && Clash(t, t.Moves[1], back) is not null || t.Visitor && FreeSpot(t, a + s, back) is null) continue;
                        int shift = Math.Max(Math.Abs(s), Math.Abs(s + s2));
                        return new(a + s, back, Math.Abs(s) >= Math.Abs(s2) ? s : s2, shift <= t.Flex);
                    }
            }
        return null;
    }

    bool Agrees(Trip t, OtherTime o, float extra = 1)
    {
        double shift = Math.Max(Math.Abs(o.First - t.Moves[0].At), Math.Abs(o.Second - t.Moves[1].At));
        return shift <= t.Flex * extra || Dice() < 0.35;
    }

    /// <summary>Offers the nearest free time. Says what the pilot answered.</summary>
    public string Offer(Trip t)
    {
        if (t.State != TripState.Asking) return "That request is gone.";
        if (NearestFree(t) is not { } o) return "There is no free time near enough.";
        if (!Agrees(t, o)) { End(t); return $"{t.Name} can't make {Planner.Clock(o.First % 1440)}, and will try elsewhere."; }
        t.Moves[0].At = o.First; t.Moves[1].At = o.Second;
        return Approve(t) ?? $"{t.Name} is happy with {Planner.Clock(o.First % 1440)}.";
    }

    // ---- Changing what was promised ----

    /// <summary>Booked flights that would meet a closed runway between now and then.</summary>
    public List<Trip> Affected(Strip s, double from, double to) => [.. Trips.Where(t => t.State == TripState.Booked && t.Moves.Exists(m => !m.Done && !m.Started && m.At + m.Takes > from && m.At < to)
        && Ground.Strips.All(o => o.Id == s.Id || o.CantUse(t.Type) is not null || o.ClosedAt(from))).OrderBy(t => t.Next!.At)];

    bool ShortNotice(Trip t) => t.Next is { } m && m.At < Now + 180;

    /// <summary>Asks someone to come at another time instead, after the given moment if there is one.</summary>
    public string Postpone(Trip t, double after = 0)
    {
        if (t.Moves.Count < 2) { t.Moves[0].At = Round(Math.Max(after, Now + 30)); while (Clash(t, t.Moves[0], t.Moves[0].At) is not null) t.Moves[0].At += FieldTuning.SlotStep; return $"{t.Name} moves in {When(t.Moves[0].At)} instead."; }
        if (NearestFree(t, after) is not { } o) { Cancel(t); return $"No other time was near enough for {t.Name}, so the flight is off."; }
        if (!t.Moves[0].Done && !Agrees(t, o, 2)) { Cancel(t); return $"{t.Name} couldn't make {Planner.Clock(o.First % 1440)}, so the flight is off."; }
        t.Moves[0].At = o.First; t.Moves[1].At = o.Second; if (ShortNotice(t)) Please(t, FieldTuning.BrokenPromise / 2);
        if (t.Visitor && !t.Moves[0].Done) t.Spot = FreeSpot(t, o.First, o.Second)!.Id;
        return $"{t.Name} moved to {Planner.Clock((t.Moves[0].Done ? o.Second : o.First) % 1440)}.";
    }

    /// <summary>Takes back a promise. People remember, more so at short notice. Someone already in the air can't be cancelled.</summary>
    public string? Cancel(Trip t)
    {
        if (t.State != TripState.Booked) return "It isn't booked.";
        if (t.Moves.Exists(m => m.Done || m.Started)) return $"{t.Name} is already under way.";
        Please(t, ShortNotice(t) ? FieldTuning.BrokenPromiseSoon : FieldTuning.BrokenPromise); End(t);
        return null;
    }

    void End(Trip t)
    {
        t.State = TripState.Over;
        if (t.MovingIn && !t.Moves[0].Done && Pilots.Find(p => p.Id == t.Pilot) is { } p) { t.MovingIn = false; Leave(p); }
        foreach (var x in Parties) if (x.Trip == t.Id && x.State is PartyState.Driving or PartyState.ToPlane) GoHome(x);
    }

    /// <summary>Starts landings, and moves flights that dusk has caught to the next morning.</summary>
    void StepBookings()
    {
        foreach (var t in Trips.Where(t => t.State == TripState.Booked).ToList())
        {
            if (t.Next is not { Started: false, Guess: false } m) continue;
            bool dark = Minute > Dusk + 10 || m.At < Math.Floor(Now / 1440) * 1440;
            if (m.Landing)
            {
                if (Now < m.At - ApproachMinutes(t.Type)) continue;
                var c = Crafts.Find(c => c.Id == t.Craft) ?? Crafts.Find(c => t.Pilot != 0 && c.Pilot == t.Pilot);
                if (c is null) { c = new Craft { Id = NextId++, Plane = t.Plane, Paint = t.Paint, Pilot = t.Pilot, State = CraftState.Away }; Crafts.Add(c); }
                t.Craft = c.Id; c.Trip = t.Id; m.Started = true; c.State = CraftState.Circling; c.WaitFrom = m.At;
            }
            else
            {
                if (Now < m.At - FieldTuning.ShowUpEarliest) continue;
                if (dark || Now > m.At + FieldTuning.GiveUpAfter + 40) { GiveUp(t, m, dark ? "it got dark before they could leave" : "they waited too long to take off"); continue; }
                BringPeople(t, m);
            }
        }
    }

    /// <summary>A takeoff that isn't going to happen today.</summary>
    void GiveUp(Trip t, Slot m, string why)
    {
        Please(t, FieldTuning.LongWait);
        if (!t.Visitor) { Tell($"{t.Name} called off a flight: {why}.", -1); End(t); return; }
        foreach (var x in Parties) if (x.Trip == t.Id) GoHome(x);
        double at = Math.Floor(Now / 1440 + 1) * 1440 + FieldTuning.Dawn + 30;
        while (Clash(t, m, at) is not null && at % 1440 < Dusk) at += FieldTuning.SlotStep;
        m.At = at; if (t.Jet) t.Wanted = Math.Min(t.Wanted, at); Earn(MoneyKind.VisitorParking, NightFee(t));
        Tell($"{t.Name} is staying the night: {why}.", -1);
    }
}
