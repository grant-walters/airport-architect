using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

public enum TripState { Asking, Booked, Over }
/// <summary>What matters most to a pilot when their times are moved.</summary>
public enum Care { Nothing, First, Last, Length }

/// <summary>One landing or takeoff that someone wants or has been promised.</summary>
public sealed partial class Slot
{
    public bool Landing, Started, Done; public double At;
    /// <summary>Minutes the runway is taken before and after that time, estimated when it was booked. A landing needs it from its final approach on.</summary>
    public double Lead, Takes;
    /// <summary>The time they had in mind, when they have been talked into another one.</summary>
    public double? Wanted;
    /// <summary>Minutes it was kept in the air because its parking spot was still taken.</summary>
    public double SpotWait;
    /// <summary>When the runway really was taken, and which one, once it has happened.</summary>
    public double From, To; public int Strip;
    [JsonIgnore] public double Asked => Wanted ?? At;
    /// <summary>The weather that moved it, or empty, and the time it had before.</summary>
    public string HeldBy = ""; public double HeldFrom;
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
    /// <summary>The spot the player picked by hand, or 0. It is kept when the time changes, also if it is tight.</summary>
    public int Chosen;
    /// <summary>How many days in a row they'd like the same times.</summary>
    public int Days = 1;
    public bool WantsFuel, MovingIn; public Care Care;
    /// <summary>A visitor's party has been sent on its way after landing.</summary>
    public bool Met;
    /// <summary>Asked for more than a few hours ahead.</summary>
    public bool Ahead;
    /// <summary>
    /// How far this pilot can be moved, as a share of <see cref="Slack"/>. Drawn once when they ask, so asking the same thing twice gets the same
    /// answer. AgreedTo and Refused are what the player has found out about it.
    /// </summary>
    public double Limit = -1, AgreedTo = FieldTuning.MoveSure, Refused = FieldTuning.MoveNever;
    /// <summary>How often they have said no.</summary>
    public int Noes;
    /// <summary>Why a booked flight didn't happen, or empty.</summary>
    public string Off = "";
    /// <summary>Minutes this pilot thinks nothing of, give or take.</summary>
    [JsonIgnore] public double Slack => Flex + 15;
    [JsonIgnore] public bool Visitor => Pilot == 0;
    [JsonIgnore] public FieldPlane Type => FieldPlane.Get(Plane);
    [JsonIgnore] public Slot? Next => Moves.Find(m => !m.Done);
    [JsonIgnore] public int Nights => Moves.Count < 2 ? 0 : (int)(Moves[1].At / 1440) - (int)(Moves[0].At / 1440);
}

/// <summary>Another time that would work.</summary>
public sealed record OtherTime(double First, double Second);

public sealed partial class Aerodrome
{
    [JsonIgnore] public IEnumerable<Trip> Asking => Trips.Where(t => t.State == TripState.Asking);

    /// <summary>What a request brings in if it goes ahead, without repeats.</summary>
    public float Worth(Trip t) => LandingPay(t, t.Moves[0].At) + (t.WantsFuel ? t.Type.FuelProfit : 0) + (t.Visitor ? t.Nights * NightFee(t) : 0);

    // ---- Who wants to fly today ----

    void PlanDay(bool first)
    {
        double midnight = Math.Floor(Now / 1440) * 1440;
        foreach (var p in Locals) PlanPilot(p, midnight, first);
        float busy = VisitorsToday();
        int visitors = (int)busy + (Dice() < busy % 1 ? 1 : 0);
        for (int i = 0; i < visitors; i++)
        {
            double land = midnight + FlyingTime(FieldTuning.Dawn + 45, FieldTuning.Dusk - 90);
            int stay = StayFor();
            if (Ranges && stay > RangeTuning.StayMost) land = LandsForNight(midnight, stay);
            // Most ask on the day, an hour or three before. Some ask the evening before, so the next day starts with something in it.
            bool ahead = Dice() < (Ranges ? RangeTuning.PlannedShare : 0.25); if (ahead) land += 1440;
            double ask = ahead ? Ranges ? midnight + RangeTuning.PlannedFrom + Dice() * (RangeTuning.PlannedTo - RangeTuning.PlannedFrom) : midnight + 16 * 60 + Dice() * 240 : AskAt(midnight, land, true);
            int hurry = 0; if (Ranges && !ahead && Dice() < RangeTuning.DropInShare) { hurry = InAHurry; ask = Math.Min(land, midnight + FieldTuning.Dusk - RangeTuning.DropInTo - RangeTuning.DropInStayMost); land = ask + RangeTuning.DropInFrom + 5; stay = RangeTuning.DropInStay + Dice((RangeTuning.DropInStayMost - RangeTuning.DropInStay) / 10 + 1) * 10; }
            if (ask > Now && land > ask + (hurry == 0 ? 30 : 0)) Coming.Add((ask, true, hurry, (int)land, stay));
        }
        PlanJets(midnight);
    }

    float VisitorsToday() => FieldTuning.VisitorsPerDay * (0.4f + Goodwill * 0.012f) * (Weekend ? FieldTuning.WeekendFactor : 1) * (Ranges ? (float)RangeTuning.Visitors : 1);
    int StayFor() => Dice() < (Ranges ? RangeTuning.OvernightShare : 0.22) ? Ranges ? RangeTuning.NightLeast + Dice((RangeTuning.NightMost - RangeTuning.NightLeast) / 10 + 1) * 10 : 1440 * (1 + Dice(2)) + (int)Between(-240, 120) : Ranges ? RangeTuning.StayLeast + Dice((RangeTuning.StayMost - RangeTuning.StayLeast) / 10 + 1) * 10 : 45 + Dice(20) * 10;
    /// <summary>When somebody who sleeps over lands: late enough to leave after dawn.</summary>
    double LandsForNight(double midnight, int stay) => midnight + Between(FieldTuning.Dawn + 1440 - stay + 15, FieldTuning.Dusk - 40);
    /// <summary>Stands in the list of coming requests in place of a pilot's number, for a visitor who is in the air nearby.</summary>
    const int InAHurry = -1;

    void PlanPilot(Pilot p, double midnight, bool first)
    {
        if (p.Jet) return;
        double keen = p.Keen * (Weekend ? 1.25 : 1) * (0.7 + p.Mood / 200);
        double from = FieldTuning.Dawn + 30;
        for (; Dice() < keen && from < FieldTuning.Dusk - 150; keen -= 1)
        {
            double off = midnight + Math.Max(from, FlyingTime(from, FieldTuning.Dusk - 120)); int away = 50 + Dice(17) * 10;
            away = (int)Math.Min(away, midnight + FieldTuning.Dusk - 25 - off);
            double ask = AskAt(midnight, off);
            if (first) { off = Math.Max(off, Now + 75); ask = Math.Clamp(ask, Now + 1, off - 60); first = false; }
            if (away >= 40) Coming.Add((ask, false, p.Id, (int)off, away));
            from = off - midnight + away + 90;
        }
    }

    /// <summary>When someone asks for a flight later that day: one to three hours before. Early flights are asked for all through the morning, not all at six.</summary>
    double AskAt(double midnight, double fly, bool visitor = false)
    {
        double open = midnight + 6 * 60 + 5, ask = fly - (visitor && Ranges ? Between(RangeTuning.AskLeast, RangeTuning.AskMost) : Between(FieldTuning.AskLeast, FieldTuning.AskMost));
        return ask >= open ? ask : open + Dice() * Math.Max(5, Math.Min(150, fly - 50 - open));
    }

    /// <summary>Mornings and late afternoons are busiest.</summary>
    double FlyingTime(double from, double to)
    {
        double u = Dice(), t = u < 0.3 ? 8 * 60 + Dice() * 180 : u < 0.6 ? 14.5 * 60 + Dice() * 150 : from + Dice() * (to - from);
        return Math.Clamp(t, from, to);
    }

    void StepRequests()
    {
        if (Ranges) StepLateCalls();
        for (int i = Coming.Count - 1; i >= 0; i--)
        {
            var c = Coming[i]; if (c.at > Now || !Ranges && Now < LastAsked + FieldTuning.AskApart && c.first > Now + 50) continue;      // one after the other, not all at once
            Coming.RemoveAt(i);
            if (c.visitor) Ask(null, c.first, c.stay, c.pilot == InAHurry);
            else if (Pilots.Find(p => p.Id == c.pilot) is { Home: not 0 } p && Crafts.Exists(x => x.Pilot == p.Id && x.State is CraftState.Parked or CraftState.Away) && !Trips.Exists(t => t.Pilot == p.Id && t.State != TripState.Over && t.Moves[^1].At + 40 > c.first && t.Moves[0].At < c.first + c.stay)) Ask(p, c.first, c.stay);
        }
        if (Ticks % 50 == 0) BreakSilence();
        foreach (var t in Asking.ToList())
        {
            if (t.Ranged && CanStart(t).from is var soonest && soonest > t.Moves[0].At) { double by = soonest - t.Moves[0].At; foreach (var m in t.Moves) m.At += by; }      // the time shown moves on with the clock
            if (Desk(t)) continue;
            if (Now < t.Deadline) continue;
            if (t.Ranged && t.Visitor) { End(t); Today.Declined++; continue; }      // one who didn't fit just goes elsewhere
            End(t); Today.Ignored++; Please(t, FieldTuning.Ignored);
            Tell($"{t.Name} never got an answer and gave up.", -1);
        }
    }

    /// <summary>The front desk takes a request that clashes with nothing, if it may.</summary>
    bool Desk(Trip t)
    {
        if (!Clerk || !(t.Jet ? AutoJets : t.Visitor ? AutoVisitors : AutoLocals)) return false;
        if (t.Ranged) { if (t.TakenOut || OneDrag(t, false, clear: true) is not { } way || Carry(way) is not null) return false; DeskBooked?.Invoke(t); return true; }
        if (Clashes(t).Count > 0) return false; if (Approve(t) is null) DeskBooked?.Invoke(t); return true;
    }
    /// <summary>Called for each flight the front desk takes by itself, so that the player can be told.</summary>
    [JsonIgnore] public Action<Trip>? DeskBooked;

    /// <summary>After a long quiet spell in daylight, someone at the field decides to go up, or someone nearby drops in. Never a request that couldn't be met.</summary>
    void BreakSilence()
    {
        if (Minute < FieldTuning.Dawn || Minute > FieldTuning.Dusk - 150) { LastAsked = Math.Max(LastAsked, Now - FieldTuning.QuietAtMost / 2); return; }
        if (Now < LastAsked + FieldTuning.QuietAtMost || Asking.Any(t => !t.Planned)) return;
        double first = Round(Now + Between(45, 80)); int stay = 40 + Dice(5) * 10; if (WeatherAt(first) is { Kind: not SkyKind.Rain } sky) first = Round(sky.To + 5); if (WeatherAt(first + stay) is { Kind: not SkyKind.Rain } late) stay = (int)(late.To + 5 - first); double latest = Math.Floor(Now / 1440) * 1440 + FieldTuning.Dusk - 25; if (first + stay > latest) return;
        var home = Locals.Where(p => !p.Jet && Crafts.Exists(c => c.Pilot == p.Id && c.State == CraftState.Parked) && !Trips.Exists(t => t.Pilot == p.Id && t.State != TripState.Over && t.Moves[0].At < first + stay + 60)).OrderByDescending(p => p.Keen).ToList();
        bool visit = Ground.Things.Exists(s => s.Kind == ThingKind.TieDown && !Going(s) && s.Pilot == 0 && Ground.Lacks(s) is null && !Trips.Exists(o => o.State == TripState.Booked && o.Spot == s.Id && o.Moves[0].At - 10 < first + stay && first < o.Moves[^1].At + 20));
        if (home.Count > 0 && (!visit || Dice() < 0.5)) Ask(home[Dice(home.Count)], first, stay); else if (visit) Ask(null, first, stay); else LastAsked = Now - FieldTuning.QuietAtMost + 15;
    }

    /// <summary>How long someone waits for an answer to a flight this many minutes away.</summary>
    static double AnswerTime(double until, double least) => Math.Clamp(until * FieldTuning.AnswerShare, least, FieldTuning.AnswerMost);

    void Ask(Pilot? p, double first, int stay, bool hurry = false)
    {
        LastAsked = Now;
        first = Round(first); double second = Round(first + stay);
        var t = new Trip { Id = NextId++, Asked = Now, State = TripState.Asking, DropIn = hurry };
        if (p is null)
        {
            t.Name = NewName(); t.Plane = AnyPlane(x => x.Visitor); t.Paint = Dice(300); t.Flex = 10 + Dice(10) * 6; t.WantsFuel = Dice() < 0.55; t.People = 1 + Dice(t.Plane == "guzzy-127" ? 3 : 7);
            // Leaves in daylight.
            double day = second % 1440; if (day > FieldTuning.Dusk - 20) second += FieldTuning.Dusk - 20 - day; if (day < FieldTuning.Dawn + 15) second += FieldTuning.Dawn + 15 - day;
            if (second < first + 30) return;
            if (stay < 1440 && Dice() < 0.12) t.Days = 2 + Dice(FieldTuning.MaxSeveralDays - 1);
        }
        else { t.Pilot = p.Id; t.Name = p.Name; t.Plane = p.Plane; t.Paint = p.Paint; t.Flex = p.Flex; t.Spot = p.Home; t.WantsFuel = Dice() < p.FuelShare; t.People = 1 + Dice(p.Friends + 1); if (Dice() < 0.1) t.Days = 2 + Dice(FieldTuning.MaxSeveralDays - 1); }
        t.Limit = FieldTuning.MoveSure + Dice() * (FieldTuning.MoveNever - FieldTuning.MoveSure); t.Ahead = first - Now > 5 * 60;
        t.Deadline = Now + AnswerTime(first - Now, FieldTuning.AnswerLeast); double cares = Dice(); if (t.Days == 1 && cares < 3 * FieldTuning.CareShare) t.Care = (Care)(1 + (int)(cares / FieldTuning.CareShare));
        t.Moves.Add(new Slot { Landing = p is null, At = first }); t.Moves.Add(new Slot { Landing = p is not null, At = second });
        GiveRange(t); Measure(t); Trips.Add(t); Today.Requests++;
    }

    // ---- The timetable ----

    /// <summary>Works out how long each move will keep the runway, with the taxiways as they are now.</summary>
    void Measure(Trip t) { foreach (var m in t.Moves) if (!m.Done) (m.Lead, m.Takes) = RunwayMinutes(t.Type, m.Landing, Ground.Find(t.Spot) ?? Ground.Things.Find(s => Suits(s, t.Type))); }

    static bool Overlap(Slot a, double at, Slot b, double wet = 0) => at - a.Lead < b.At + b.Takes + wet && b.At - b.Lead < at + a.Takes + wet;
    /// <summary>What rain adds between these two, if both are landings.</summary>
    double Wet(Slot a, double at, Slot b) => a.Landing && b.Landing ? Math.Max(WetGap(a, at), WetGap(b, b.At)) : 0;

    /// <summary>Booked flights that need the runway at the same time as this move would, not counting its own trip.</summary>
    public List<(Trip t, Slot m)> Meets(Trip t, Slot m, double at) => m.Guess ? [] : [.. Trips.Where(o => o != t && o.State == TripState.Booked).SelectMany(o => o.Moves.Where(x => !x.Done && !x.Guess && Overlap(m, at, x, Wet(m, at, x))).Select(x => (o, x)))];

    /// <summary>What stands in the way of this move at this time: another flight, the dark, or a closed runway.</summary>
    string? Clash(Trip t, Slot m, double at)
    {
        double day = at % 1440;
        if (day < Dawn || day > Dusk) return $"{(m.Landing ? "Landing" : "Taking off")} at {Planner.Clock(day)} would be in the dark.";
        if (!m.Guess && Stops(t.Type, m.Landing, at) is { } sky) return TooMuch(t.Type, sky);
        var open = Ground.Strips.Where(s => s.CantUse(t.Type) is null).ToList();
        if (open.Count == 0) return Ground.Strips.Count == 0 ? "There is no runway." : Ground.Strips.Select(s => s.CantUse(t.Type)).First();
        open.RemoveAll(s => s.DarkAt(day)); if (open.Count == 0) return $"The runway it needs has no lights, and {Planner.Clock(day)} is in the dark.";
        int free = open.Count(s => !s.ClosedAt(at));
        if (free == 0) return $"The runway is closed at {Planner.Clock(day)}.";
        var others = Meets(t, m, at);
        if (others.Count < free) return null;
        var (w, x) = others[0];
        return $"{w.Name} {(x.Landing ? "lands" : "takes off")} at {Planner.Clock(x.At % 1440)}, too close to {Planner.Clock(day)}{(Overlap(m, at, x) ? "" : " in the rain")}.";
    }

    /// <summary>
    /// Whether this booking needs its parking spot between two times. Planes aren't always on time, so a spot is normally kept free for a while before
    /// and after, and for as long as a jet's guests might stay. "Tight" leaves that out and looks only at the times given: if the plane before is late, the next one
    /// has to wait in the air.
    /// </summary>
    static bool Needs(Trip o, double from, double to, bool tight) => o.State == TripState.Booked && (tight ? o.Moves[0].At < to && from < About(o) : o.Moves[0].At - FieldTuning.HeldBefore < to && from < GoneBy(o) + FieldTuning.HeldAfter);
    IEnumerable<Thing> FreeSpots(Trip t, double from, double to, bool tight, int not = 0)
    {
        if (tight) to = Math.Max(from + 1, to - Unsure(t));
        return Ground.Things.Where(s => Suits(s, t.Type) && s.Pilot == 0 && s.Id != not && !Going(s) && Ground.Lacks(s) is null
        && !Trips.Exists(o => o != t && o.Spot == s.Id && Needs(o, from, to, tight)) && !(from < Now + 60 && Stranded(s)));
    }
    /// <summary>Of the places that are free if everyone is on time, the smallest that fits, and then the one that has been free for longest.</summary>
    Thing? RiskySpot(Trip t, double from, double to) => FreeSpots(t, from, to, true).MinBy(s => (!(Keeps(t, s) && t.Chosen == s.Id), s.Kind, Trips.Where(o => o != t && o.Spot == s.Id && o.State == TripState.Booked && o.Moves[0].At < from).Select(GoneBy).DefaultIfEmpty(0).Max()));
    /// <summary>Someone stands there who has no flight booked, so nobody knows when they leave.</summary>
    bool Stranded(Thing s) => Crafts.Exists(c => c.At == s.Id && Trips.Find(o => o.Id == c.Trip) is not { State: TripState.Booked });
    /// <summary>A free tie-down for a visitor between two times, or null.</summary>
    Thing? FreeSpot(Trip t, double from, double to, int not = 0) => FreeSpots(t, from, to, false, not).MinBy(s => (!Keeps(t, s), s.Kind));
    /// <summary>A visitor who is booked stays on the spot they have as long as it fits, because the player may have chosen it.</summary>
    static bool Keeps(Trip t, Thing s) => t.State == TripState.Booked && t.Spot == s.Id;
    /// <summary>The same, but if there is no safe one, one that is only free if everyone is on time.</summary>
    Thing? AnySpot(Trip t, double from, double to) => Picked(t, from, to) ?? FreeSpot(t, from, to) ?? RiskySpot(t, from, to) ?? Unfinished(t, from, to)?.Thing;
    /// <summary>The spot the player picked for this booking, if it can still be had between these times.</summary>
    Thing? Picked(Trip t, double from, double to) => t.Chosen == 0 || t.Chosen != t.Spot || t.State != TripState.Booked ? null
        : FreeSpots(t, from, to, true).FirstOrDefault(s => s.Id == t.Chosen) ?? Jobs.Find(j => j.Kind == JobKind.Build && j.Thing!.Id == t.Chosen && WillReach(j.Thing) && !Trips.Exists(o => o != t && o.Spot == t.Chosen && Needs(o, from, to, true)))?.Thing;

    /// <summary>What can go wrong with parking at these times if somebody is late, or null if there is time to spare. It is allowed: the later plane waits in the air.</summary>
    /// <param name="on">The spot to judge. Left out, it is the one this visitor has or would get.</param>
    public string? Tight(Trip t, double first, double second, Thing? on = null)
    {
        if (!t.Visitor || t.Next is not { } next || next.Started) return null; double to = second + Unsure(t); bool here = t.Moves[0].Done;
        if (!here && t.State == TripState.Booked) on ??= first == t.Moves[0].At && second == t.Moves[^1].At ? Spot(t.Spot) : AnySpot(t, first, to);
        if (!here && on is null) on = AnySpot(t, first, to); var spot = here ? Ground.Find(t.Spot) : on; if (spot is null) return null;
        bool spare = !here && FreeSpot(t, first, to, spot.Id) is not null;      // then nobody has to circle: the plane that comes later takes the other one
        if (Jobs.Find(j => j.Kind == JobKind.Build && j.Thing == spot) is { } job)
            return $"The {ParkingFor(t.Type)} is still being built, ready {When(ReadyAt(job))} at the earliest. If it isn't, {t.Name} {(spare ? "takes another one" : "circles and you lose goodwill")}.";
        string kind = ParkingFor(t.Type);
        if (!here && Trips.Where(o => o != t && o.Spot == spot.Id && Needs(o, first, to, false) && About(o) <= first).MaxBy(GoneBy) is { } before)
            return StillThere(before, first) is > 0 and var odds ? $"Risky: {Odds(odds)} chance the {kind} is still taken. {before.Name} should leave about {When(About(before)).Replace("at ", "")}. If not, {t.Name} {(spare ? "takes another one" : "circles")}."
                : $"Tight: {before.Name} leaves the {kind} {When(before.Moves[^1].At)}. If they're late, {t.Name} {(spare ? "takes another one" : "circles until it's free")}.";
        if (Trips.Where(o => o != t && o.Spot == spot.Id && !o.Moves[0].Done && o.Moves[0].At >= second && Needs(o, first, to, false) && (!here || FreeSpot(o, o.Moves[0].At, GoneBy(o), spot.Id) is null)).MinBy(o => o.Moves[0].At) is { } after)
            return StillThere(t, second, after.Moves[0].At) is > 0 and var odds2 ? $"Risky: {Odds(odds2)} chance {t.Name} is still on the {kind} when {after.Name} lands {When(after.Moves[0].At)}. If so, {after.Name} {(Other(after) ? "takes another one" : "circles")}."
                : $"Tight: {after.Name} lands {When(after.Moves[0].At)} for the same {kind}. If {t.Name} leaves late, they {(Other(after) ? "take another one" : "circle until it's free")}.";
        return null;
        bool Other(Trip o) => FreeSpot(o, o.Moves[0].At, GoneBy(o), spot.Id) is not null;
    }
    public string? Tight(Trip t) => Tight(t, t.Moves[0].At, t.Moves[^1].At);

    /// <summary>Everything wrong with approving this as asked. Empty means it fits.</summary>
    public List<string> Clashes(Trip t)
    {
        var list = t.Moves.Where(m => !m.Done && !m.Guess).Select(m => Clash(t, m, m.At)).Where(c => c is not null).Select(c => c!).ToList();
        if (t.Visitor && (NoParking(t) ?? Tight(t)) is { } none) list.Add(none);
        return list;
    }
    string? NoParking(Trip t) => AnySpot(t, t.Moves[0].At, GoneBy(t)) is null ? WhyFull(t, t.Moves[0].At, GoneBy(t)) : null;

    /// <summary>Says why no parking spot is free for this visit, and which landing time, or else which earlier takeoff, would change that.</summary>
    string WhyFull(Trip t, double from, double to)
    {
        string kind = ParkingFor(t.Type); double start = double.MaxValue, end = 0; Trip? before = null, after = null;
        foreach (var s in Ground.Things.Where(s => Suits(s, t.Type) && s.Pilot == 0 && !Going(s) && Ground.Lacks(s) is null))
        {
            var taken = Trips.Where(o => o != t && o.Spot == s.Id && Needs(o, from, to - Unsure(t), true)).ToList(); if (taken.Count == 0 || from < Now + 60 && Stranded(s)) continue;
            var last = taken.MaxBy(About)!; var next = taken.MinBy(o => o.Moves[0].At)!; double free = Math.Ceiling(About(last) / FieldTuning.SlotStep) * FieldTuning.SlotStep, until = next.Moves[0].At;
            if (free + FieldTuning.ShortestStay <= to && free < start) (start, before) = (free, last);
            if (until - FieldTuning.ShortestStay >= from && until > end) (end, after) = (until, next);
        }
        if (before is { } b) return b.Moves[^1].Guess ? $"No {kind} is free before about {Short(start)}, when {b.Name} plans to leave. You can take a later time at a risk, and from {Short(Math.Ceiling((GoneBy(b) + FieldTuning.HeldAfter) / FieldTuning.SlotStep) * FieldTuning.SlotStep)} it's safe."
            : $"No {kind} is free before {Short(start)}, when {b.Name} takes off. From {Short(start + FieldTuning.HeldAfter)} there is time to spare if they're late.";
        if (after is not null) return $"No {kind} is free for that long. One is free until {Short(end)}, when {after.Name} lands.";
        return $"No {kind} is free for the whole visit.";
        string Short(double at) => When(at).Replace("at ", "");
    }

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
            var again = new Trip { Id = NextId++, Pilot = t.Pilot, Name = t.Name, Plane = t.Plane, Paint = t.Paint, Flex = t.Flex, Limit = t.Limit, AgreedTo = t.AgreedTo, Refused = t.Refused, People = t.People, Spot = t.Spot, Care = t.Care, WantsFuel = Dice() < 0.5, State = TripState.Asking, Asked = Now, Ahead = true };
            foreach (var m in t.Moves) again.Moves.Add(new Slot { Landing = m.Landing, At = m.At + d * 1440, Wanted = m.Asked + d * 1440, Lead = m.Lead, Takes = m.Takes });
            if (Clashes(again).Count > 0) continue;
            Trips.Add(again); Book(again); fits++;
        }
        if (fits < t.Days) Tell($"{t.Name} can only come on {fits} of the {t.Days} days asked for.");
        return null;
    }
    void Book(Trip t)
    {
        if (t.Visitor) t.Spot = AnySpot(t, t.Moves[0].At, GoneBy(t))!.Id;
        t.State = TripState.Booked; Measure(t);
    }

    public void Decline(Trip t) { if (t.State != TripState.Asking) return; End(t); Today.Declined++; if (Pilots.Find(p => p.Id == t.Pilot) is { } p) p.Mood = Math.Max(0, p.Mood - 1.5f); }

    /// <summary>The nearest times at which everything fits, or null if there are none within a couple of hours.</summary>
    public OtherTime? NearestFree(Trip t, double after = 0)
    {
        double a = t.Moves[0].At, b = t.Moves[^1].At; after = Math.Max(after, Now + 25);
        if (t.Moves.Count < 2 || t.Moves[0].Done)
        {   // on the way in to stay, or flying already: only one half can move
            for (int d = 0; d <= 600; d += FieldTuning.SlotStep) if (b + d >= after && Clash(t, t.Moves[^1], b + d) is null && (d == 0 || MakeRoom(t, b + d + Unsure(t), false, tight: false) is null)) return t.Moves.Count < 2 ? new(b + d, b + d) : new(a, b + d);
            return null;
        }
        if (t.Ranged) { for (double x = Math.Max(Round(after), CanStart(t).from); x <= t.Late; x += FieldTuning.SlotStep) if (Clash(t, t.Moves[0], x) is null && Clash(t, t.Moves[1], x + t.Length) is null && (!t.Visitor || FreeSpot(t, x, x + t.Length) is not null)) return new(x, x + t.Length); return null; }
        for (int d = 0; d <= FieldTuning.OfferWithin; d += FieldTuning.SlotStep)
            foreach (int s in d == 0 ? new[] { 0 } : [d, -d])
            {
                if (a + s < after || Clash(t, t.Moves[0], a + s) is not null) continue;
                for (int e = 0; e <= 60; e += FieldTuning.SlotStep)
                    foreach (int s2 in e == 0 ? new[] { 0 } : [e, -e])
                    {
                        double back = b + s + s2; if (back < a + s + FieldTuning.ShortestStay || !t.Moves[1].Guess && Clash(t, t.Moves[1], back) is not null || t.Visitor && FreeSpot(t, a + s, back + Unsure(t)) is null) continue;
                        return new(a + s, back);
                    }
            }
        return null;
    }

    // ---- Asking someone to come at another time ----

    /// <summary>How far these times are from what the pilot had in mind, as a share of what they think nothing of.</summary>
    double Shift(Trip t, double first, double second) 
    {
        var (later, earlier) = Excuse(t); double Far(double by) => by > 0 ? Math.Max(0, by - later) : Math.Max(0, -by - earlier);
        double a = t.Moves[0].Done ? 0 : Far(first - t.Moves[0].Asked), b = Far(second - t.Moves[^1].Asked), less = FieldTuning.CareLess, more = FieldTuning.CareMore, lost = (t.Moves[^1].Asked - t.Moves[0].Asked) - (second - first);
        return (t.Moves[0].Done || t.Moves.Count < 2 || (later, earlier) != (0, 0) ? Math.Max(a, b) : t.Care switch
        {
            Care.First => Math.Max(a * more, b * less), Care.Last => Math.Max(a * less, b * (second > t.Moves[^1].Asked ? more : less)),
            Care.Length => Math.Max(Math.Max(a, b) * less, lost * more), _ => Math.Max(a, b),
        }) / t.Slack;
    }

    /// <summary>How likely they are to say yes, from 0 to 1. A few minutes is always fine, and further is less and less likely. What they answered before counts.</summary>
    public double Chance(Trip t, double first, double second)
    {
        if (t.MovingIn) return 1; if (t.Ranged) return InRange(t, first, second) ? 1 : 0;
        double f = Shift(t, first, second); return f <= t.AgreedTo ? 1 : f >= t.Refused ? 0 : (t.Refused - f) / (t.Refused - t.AgreedTo);
    }

    /// <summary>Why these times can't even be asked about, or null. Meeting another flight on the runway is allowed: one of the two will wait.</summary>
    public string? CantPropose(Trip t, double first, double second)
    {
        if (t.State == TripState.Over) return "That flight is over."; if (t.Ranged && !t.Moves[0].Done && !InRange(t, first, second)) return t.State == TripState.Booked && Fixed(t) ? $"{t.Name} can't change the time any more." : $"{t.Name} can only {(t.Visitor ? "land" : "take off")} between {Planner.Clock(t.Early % 1440)} and {Planner.Clock(t.Late % 1440)}.";
        if (t.Next is not { } next || next.Started) return $"{t.Name} is under way already.";
        if (t.State == TripState.Booked && t.Noes >= FieldTuning.MostNoes) return $"{t.Name} has said no twice and won't move again.";
        bool two = t.Moves.Count > 1, firstFlown = t.Moves[0].Done; double soonest = firstFlown ? second : first;
        if (next.Guess && firstFlown) return $"{t.Name} will call when the guests are done.";
        if (soonest < Now + FieldTuning.MoveNotice) return $"Too soon. {t.Name} needs {FieldTuning.MoveNotice} minutes.";
        if (two && second < first + FieldTuning.ShortestStay) return $"{t.Name} needs {FieldTuning.ShortestStay} minutes between the two.";
        foreach (var (m, at) in two ? new[] { (t.Moves[0], first), (t.Moves[1], second) } : [(t.Moves[0], first)])
        {
            if (m.Done || m.Guess) continue;
            if (at % 1440 < Dawn || at % 1440 > Dusk) return $"{(m.Landing ? "Landing" : "Taking off")} at {Planner.Clock(at % 1440)} would be in the dark.";
            if (at != m.At && Stops(t.Type, m.Landing, at) is { } sky) return TooMuch(t.Type, sky);
            if (!Ground.Strips.Exists(s => s.CantUse(t.Type) is null && !s.ClosedAt(at))) return Clash(t, m, at);
        }
        if (t.Visitor && !firstFlown && AnySpot(t, first, second + Unsure(t)) is null) return WhyFull(t, first, second + Unsure(t));
        if (firstFlown && second > t.Moves[^1].At && MakeRoom(t, second + Unsure(t), false) is { } next2) return Outstays(next2);
        if (t.Pilot != 0 && two && Trips.Exists(o => o != t && o.Pilot == t.Pilot && o.State == TripState.Booked && o.Moves[0].At < second + 20 && first < o.Moves[^1].At + 20)) return $"{t.Name} is flying another trip then.";
        return null;
    }

    /// <summary>
    /// Asks a pilot to fly at these times instead. A yes books them. After a no everything stays as it was: a booked flight keeps its time,
    /// and a request stays open. Someone who only asked goes elsewhere after the second no.
    /// </summary>
    public (bool yes, string words) Propose(Trip t, double first, double second)
    {
        if (CantPropose(t, first, second) is { } why) return (false, why);
        double f = Shift(t, first, second); bool booked = t.State == TripState.Booked; if (t.Limit < 0) t.Limit = FieldTuning.MoveSure + Dice() * (FieldTuning.MoveNever - FieldTuning.MoveSure);
        string what = Planner.Clock((t.Moves[0].Done || first == t.Moves[0].At ? second : first) % 1440);
        if (!t.MovingIn && !t.Ranged && f > t.Limit)
        {
            t.Refused = Math.Min(t.Refused, f); t.Noes++;
            if (booked) return (false, $"{t.Name} says no to {what} and keeps the time you promised.");
            if (t.Noes < FieldTuning.MostNoes) return (false, $"{t.Name} can't do {what}. You can suggest one more time.");
            End(t); Today.Declined++; return (false, $"{t.Name} can't do {what} either, and will try elsewhere.");
        }
        t.AgreedTo = Math.Max(t.AgreedTo, f); bool soon = booked && !t.Ranged && ShortNotice(t) && Excuse(t) is (0, 0);
        foreach (var (m, at) in new[] { (t.Moves[0], first), (t.Moves[^1], second) }) if (!m.Done && m.At != at) { m.Wanted ??= m.At; Agreed(t, m, at); m.At = at; }
        if (!booked) return Approve(t) is { } no ? (false, no) : (true, $"{t.Name} says yes to {what}.");
        if (soon) Please(t, FieldTuning.BrokenPromise / 2);
        if (t.Moves[0].Done) MakeRoom(t, second + Unsure(t), true);
        if (t.Visitor && !t.Moves[0].Done) t.Spot = AnySpot(t, first, second + Unsure(t))!.Id;
        ComeBackLater(t); Measure(t); return (true, $"{t.Name} says yes to {what}{(soon ? ", but doesn't love the short notice" : "")}.");
    }

    // ---- Changing what was promised ----

    /// <summary>Booked flights that would meet a closed runway between now and then.</summary>
    public List<Trip> Affected(Strip s, double from, double to) => [.. Trips.Where(t => t.State == TripState.Booked && t.Moves.Exists(m => !m.Done && !m.Started && m.At + m.Takes > from && m.At < to)
        && Ground.Strips.All(o => o.Id == s.Id || o.CantUse(t.Type) is not null || o.ClosedAt(from))).OrderBy(t => t.Next!.At)];

    bool ShortNotice(Trip t) => t.Next is { } m && m.At < Now + 180;

    /// <summary>Asks someone to come after a given moment instead, at the first time that fits. Never cancels anything: if they say no, their flight stays as it is.</summary>
    public string Postpone(Trip t, double after)
    {
        if (NearestFree(t, after) is not { } o) return $"There is no free time soon enough after that for {t.Name}. {(t.Moves[0].Done ? "Keep" : "Cancel the flight, or keep")} the runway open for it.";
        if (!t.Moves[0].Done || t.Moves.Count < 2) return Propose(t, o.First, o.Second).words;
        t.Moves[1].Wanted ??= t.Moves[1].At; Agreed(t, t.Moves[1], o.Second); t.Moves[1].At = o.Second; MakeRoom(t, o.Second + Unsure(t), true); ComeBackLater(t); return $"{t.Name} is here already, and will {(t.Visitor ? "leave" : "come back")} {When(o.Second)} instead.";      // no choice
    }

    /// <summary>Takes back a promise. People remember, more so at short notice. Someone already in the air can't be cancelled.</summary>
    public string? Cancel(Trip t)
    {
        if (t.State != TripState.Booked) return "It isn't booked.";
        if (t.Moves.Exists(m => m.Done || m.Started)) return $"{t.Name} is already under way.";
        Please(t, ShortNotice(t) ? FieldTuning.BrokenPromiseSoon : FieldTuning.BrokenPromise); End(t, "you cancelled it");
        return null;
    }

    void End(Trip t, string off = "")
    {
        t.State = TripState.Over; t.Off = off;
        if (t.MovingIn && !t.Moves[0].Done && Pilots.Find(p => p.Id == t.Pilot) is { } p) { t.MovingIn = false; Leave(p); }
        LetGo(t);
    }

    /// <summary>Starts landings, and moves flights that dusk has caught to the next morning.</summary>
    void StepBookings()
    {
        foreach (var t in Trips.Where(t => t.State == TripState.Booked).ToList())
        {
            if (t.Next is not { Started: false, Guess: false } m) continue;
            if (Now >= m.At - FieldTuning.HoldNotice && Stops(t.Type, m.Landing, Math.Max(m.At, m.Landing ? 0 : Now)) is { } sky) { WaitOut(t, m, sky); continue; }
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
        if (!t.Visitor) { Tell($"{t.Name} called off a flight: {why}.", -1); End(t, why); return; }
        foreach (var x in Parties) if (x.Trip == t.Id) GoHome(x);
        double at = Math.Floor(Now / 1440 + 1) * 1440 + FieldTuning.Dawn + 30;
        while (Clash(t, m, at) is not null && at % 1440 < Dusk) at += FieldTuning.SlotStep;
        m.At = at; m.Wanted = null; if (t.Jet) t.Wanted = Math.Min(t.Wanted, at); Earn(MoneyKind.VisitorParking, NightFee(t));
        Tell($"{t.Name} is staying the night: {why}.", -1);
        StaysOn(t, at);
    }
}
