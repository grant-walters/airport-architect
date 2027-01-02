using System.Text.Json.Serialization;

namespace AirportSim;

// A trial. Requests name a range instead of a time: "land between 9:00 and 11:30, stay 2 hours". Anything inside is a yes, also later on, so flights that
// are booked already can still be slid about to make room for one more.

public sealed partial class Trip
{
    /// <summary>The first landing or takeoff may be anywhere between Early and Late. The time on the ground, or in the air for a local, stays the same.</summary>
    public bool Ranged; public double Early, Late;
    /// <summary>The time this pilot pays extra for, or 0.</summary>
    public double Best;
    /// <summary>In the air nearby already, and in a hurry. Pays more.</summary>
    public bool DropIn;
    /// <summary>Asked the day before, together with others, and waits for an answer until the evening.</summary>
    public bool Planned;
    /// <summary>Minutes they called to say they'd be late, or 0. Then they have called, or -1 if they never will.</summary>
    public int RunsLate;
    /// <summary>Has bought fuel.</summary>
    public bool Fueled;
    /// <summary>Talked into a time outside the range, for less money. That time is final.</summary>
    public bool Outside;
    /// <summary>The player took this booking back, so the front desk leaves it alone.</summary>
    public bool TakenOut;
    [JsonIgnore] public double Length => Moves[^1].At - Moves[0].At;
    public bool AtBest(double first) => Best > 0 && Math.Abs(first - Best) <= RangeTuning.BestWithin;
}

/// <summary>Where one flight would go: the time of its first landing or takeoff, and its parking place.</summary>
public readonly record struct Put(Trip Trip, double First, int Spot);

public sealed partial class Aerodrome
{
    /// <summary>This airport books flights inside time ranges.</summary>
    public bool Ranges;
    /// <summary>A field made for comparing ways to schedule. It keeps its few tie-downs for visitors and stays in the first stage.</summary>
    public bool Trial;

    /// <summary>Gives a new request its range. The stay always ends in daylight, wherever in the range it starts.</summary>
    void GiveRange(Trip t)
    {
        if (!Ranges || t.Jet || t.Moves.Count < 2) return;
        double first = t.Moves[0].At, stay = t.Length, midnight = Math.Floor(first / 1440) * 1440; t.Ranged = true; t.Days = 1; t.Care = Care.Nothing;
        double wide = t.DropIn ? RangeTuning.DropInTo - RangeTuning.DropInFrom : t.Visitor ? Between(RangeTuning.VisitorLeast, RangeTuning.VisitorMost) : Between(RangeTuning.LocalLeast, RangeTuning.LocalMost);
        double lo = first - (t.DropIn ? 0 : wide * Dice()), hi = lo + wide, leaves = (first + stay) % 1440 - first % 1440;      // how much later in the day it leaves than it comes
        double dawn = midnight + Dawn + Math.Max(0, -leaves) + 5, dusk = midnight + Dusk - Math.Max(0, leaves) - 10;
        t.Early = Math.Min(first, Round(Math.Max(Math.Max(lo, dawn), Now + (t.DropIn ? FieldTuning.MoveNotice : RangeTuning.FixedBefore)))); t.Late = Math.Max(first, Down(Math.Min(hi, dusk)));
        if (t.Visitor && !t.DropIn && Dice() < RangeTuning.BestShare) t.Best = first;
        t.Planned = t.Visitor && !t.DropIn && (first >= Math.Floor(Now / 1440 + 1) * 1440 || Ticks < 100);
        t.Deadline = t.Planned ? Math.Floor(Now / 1440) * 1440 + (Ticks < 100 ? RangeTuning.FirstUntil : RangeTuning.PlannedUntil) : t.DropIn ? Now + RangeTuning.DropInAnswer : Math.Min(Math.Max(t.Deadline, Now + AnswerTime(t.Late - Now, FieldTuning.AnswerLeast)), t.Late - FieldTuning.MoveNotice);
    }
    static double Down(double minute) => Math.Floor(minute / FieldTuning.SlotStep) * FieldTuning.SlotStep;

    /// <summary>What a flight in a range pays for landing, if it comes at this time.</summary>
    public float LandingPay(Trip t, double first)
    {
        float fee = t.Type.LandingFee; if (!t.Ranged) return fee;
        if (t.Outside || first < t.Early || first > t.Late) return MathF.Round(fee * (float)RangeTuning.OutsidePays);
        return MathF.Round(fee * (1 + (float)((t.AtBest(first) ? RangeTuning.BestPays : 0) + (t.DropIn ? RangeTuning.DropInPays : 0))));
    }

    /// <summary>Whether this booked flight can't be moved any more: it is under way, close, or its pilot was talked into this very time.</summary>
    public bool Fixed(Trip t) => !t.Ranged || t.Outside || t.Moves[0].Done || t.Moves[0].Started || t.State == TripState.Booked && t.Moves[0].At < Now + Notice(t);
    static int Notice(Trip t) => t.Visitor ? RangeTuning.FixedBefore : RangeTuning.LocalFixedBefore;
    /// <summary>The first and last time this flight can still be given.</summary>
    public (double from, double to) CanStart(Trip t) => t.State == TripState.Booked && Fixed(t) ? (t.Moves[0].At, t.Moves[0].At) : (Math.Max(t.Early, Round(Now + (t.State == TripState.Booked ? Notice(t) : FieldTuning.MoveNotice))), t.Late);

    /// <summary>Makes a new airport the small field of the trial.</summary>
    internal void FillSmallField()
    {
        Trial = true; var g = Ground; for (int x = 50; x <= 71; x++) g[Grounds.At(x, 15)] = Cover.DirtTaxiway; for (int y = 12; y <= 14; y++) g[Grounds.At(71, y)] = Cover.DirtTaxiway;
        Thing Add(ThingKind k, int x, int y, int rot = 0) { var t = new Thing { Id = NextId++, Kind = k, X = x, Y = y, Rot = rot }; g.Things.Add(t); return t; }
        Settle(Waiting.First(p => p.WantsHangar), Add(ThingKind.Hangar, 50, 16)); Settle(MakePilot(true), Add(ThingKind.Hangar, 52, 16)); Settle(Waiting.First(p => !p.WantsHangar), Add(ThingKind.TieDown, 66, 16)); Add(ThingKind.Pump, 56, 13, 2);
        while (g.Things.Count(t => t.Kind == ThingKind.TieDown && t.Pilot == 0) is var free && free != RangeTuning.TrialSpots) if (free < RangeTuning.TrialSpots) Add(ThingKind.TieDown, 58 + 2 * free, 16); else g.Things.Remove(g.Things.Last(t => t.Kind == ThingKind.TieDown && t.Pilot == 0));
        Shed.Desk = true; Hire(true); Money = RangeTuning.TrialMoney; Goodwill = RangeTuning.TrialGoodwill; Today.Goodwill = Goodwill; Coming.Clear(); PlanDay(first: false); GroundVersion++;
        if (!Ranges) return;
        // Today's share of the planned visitors is waiting for an answer already.
        float busy = VisitorsToday(); for (int i = 0; i < (int)Math.Round(busy * RangeTuning.PlannedShare); i++) { double land = FlyingTime(RangeTuning.FirstLanding, FieldTuning.Dusk - 90); int stay = StayFor(); Coming.Add((Now, true, 0, (int)(stay > RangeTuning.StayMost ? LandsForNight(0, stay) : land), stay)); }
        StepRequests();
    }

    /// <summary>Whether these times keep to the pilot's range and length, and the flight can still be moved.</summary>
    bool InRange(Trip t, double first, double second) => !t.Moves[0].Done && CanStart(t) is var (from, to) && first >= from && first <= to && Math.Abs(second - first - t.Length) < 1;

    // ---- Fitting a flight in ----

    /// <summary>
    /// Puts a flight on a parking place at a time, and slides the visits already there aside, each within its own range. Returns everything that moves, the
    /// flight itself first, or null and the reason. Nothing changes until <see cref="Carry"/>.
    /// </summary>
    /// <param name="moved">Moves to take as made already.</param>
    public List<Put>? Squeeze(Trip t, double first, int spot, out string why, List<Put>? moved = null)
    {
        why = ""; double stay = t.Length, second = first + stay;
        if (t.State == TripState.Over) { why = "That request is gone."; return null; }
        if (t.State == TripState.Booked && Fixed(t) && (first != t.Moves[0].At || spot == t.Spot || t.Moves[0].Done || t.Moves[0].Started)) { why = t.Outside ? $"{t.Name} can't come at any other time." : t.Moves[0].Done || t.Moves[0].Started ? $"{t.Name} is under way already." : $"{t.Name} is on the way. Only the parking can change."; return null; }
        var (from, to) = CanStart(t); double beyond = t.State == TripState.Asking ? RangeTuning.OutsideMost : first == t.Moves[0].At ? double.MaxValue : 0;      // who keeps the time may always change places
        if (first < Now + FieldTuning.MoveNotice && first != t.Moves[0].At) { why = "Too soon."; return null; }
        if (first < t.Early - beyond) { why = $"{t.Name} can't come before {Planner.Clock((t.Early - beyond) % 1440)}."; return null; }
        if (first > t.Late + beyond) { why = $"{t.Name} can't come after {Planner.Clock((t.Late + beyond) % 1440)}."; return null; }
        if (first >= t.Early && first < from && first != t.Moves[0].At) { why = "Too soon."; return null; }
        if (Blocked(t, first) is { } no) { why = no; return null; }
        if (!t.Visitor)
        {
            if (Trips.Exists(o => o != t && o.Pilot == t.Pilot && o.State == TripState.Booked && At(o, moved).first < second + 20 && first < At(o, moved).first + o.Length + 20)) { why = $"{t.Name} is flying another trip then."; return null; }
            return [new(t, first, t.Spot)];
        }
        if (Spot(spot) is not { } place || CantHold(t, place, first) is not null) { why = Spot(spot) is { } s ? CantHold(t, s, first)! : "There is no parking there."; return null; }
        var there = Trips.Where(o => o != t && o.State == TripState.Booked && o.Visitor && At(o, moved).spot == spot).Select(o => (o, at: At(o, moved).first)).OrderBy(x => x.at).ToList();
        string told = ""; bool done = Ground.Things.Contains(place);
        for (int room = RangeTuning.Room; room >= 0; room -= FieldTuning.SlotStep)
        {
            var list = new List<Put> { new(t, first, spot) };
            double edge = second, last; bool Push(Trip o, double at, bool later)
            {
                double len = Math.Max(o.Length, o.Moves[0].Done ? Now + 5 - at : 0), want = later ? Round(edge) : Down(edge - len);
                if (later ? at >= edge : at + len <= edge) return true;
                var (a, b) = CanStart(o); double? plain = null, clear = null;
                if (Fixed(o)) { told = o.Moves[0].Done ? $"{o.Name} is parked there until {Planner.Clock((at + len) % 1440)}." : $"{o.Name} is there {Planner.Clock(at % 1440)} to {Planner.Clock((at + len) % 1440)} and can't move any more."; return false; }
                for (double x = want; clear is null && x >= a && x <= b && Math.Abs(x - want) <= 30; x += later ? FieldTuning.SlotStep : -FieldTuning.SlotStep) if (Blocked(o, x) is null && (done || CantHold(o, place, x) is null)) { plain ??= x; if (RunwayFree(o, x, moved, list)) clear = x; }
                if ((clear ?? plain) is not { } put) { told = !done && CantHold(o, place, a) is { } unfinished ? unfinished : later ? $"{o.Name} can't land after {Planner.Clock(b % 1440)}." : $"{o.Name} can't land before {Planner.Clock(a % 1440)}."; return false; }
                list.Add(new(o, put, spot)); return true;
            }
            double Gap(double now) => Math.Clamp(now, 0, room);      // visits that are already close together may stay so
            double middle = first + stay / 2; bool ok = true; edge = second + room; last = double.NaN;
            foreach (var (o, at) in there.Where(x => x.at + x.o.Length / 2 > middle))
            {
                if (!double.IsNaN(last)) edge = list[^1].First + list[^1].Trip.Length + Gap(at - last); last = at + o.Length;
                int n = list.Count; if (!(ok = Push(o, at, true))) break; if (list.Count == n) break;      // it had room, so everything behind it has
            }
            edge = first - room; last = double.NaN;
            if (ok) foreach (var (o, at) in there.Where(x => x.at + x.o.Length / 2 <= middle).Reverse())
            {
                if (!double.IsNaN(last)) edge = list[^1].First - Gap(last - at - o.Length); last = at;
                int n = list.Count; if (!(ok = Push(o, at, false))) break; if (list.Count == n) break;
            }
            if (ok) return list;
        }
        why = told; return null;
    }
    static (double first, int spot) At(Trip o, List<Put>? moved) { if (moved is not null) foreach (var p in moved) if (p.Trip == o) return (p.First, p.Spot); return (o.Moves[0].At, o.Spot); }

    /// <summary>Darkness, weather or a closed runway at one of the two times, whoever else flies.</summary>
    string? Blocked(Trip t, double first)
    {
        foreach (var (m, at) in new[] { (t.Moves[0], first), (t.Moves[^1], first + t.Length) })
        {
            double day = at % 1440; if (day < Dawn || day > Dusk) return $"{(m.Landing ? "Landing" : "Taking off")} at {Planner.Clock(day)} would be in the dark.";
            if (Stops(t.Type, m.Landing, at) is { } sky) return TooMuch(t.Type, sky);
            if (!Ground.Strips.Exists(s => s.CantUse(t.Type) is null && !s.ClosedAt(at) && !s.DarkAt(day))) return Clash(t, m, at);
        }
        return null;
    }
    /// <summary>Why this visitor can't have this parking place at all, whoever else is booked there.</summary>
    string? CantHold(Trip t, Thing s, double first)
    {
        if (!Suits(s, t.Type)) return s.Kind is ThingKind.Hangar or ThingKind.JetHangar ? "Hangars are only for leases." : $"Doesn't fit a {t.Type.Type.Model}.";
        if (Pilots.Find(p => p.Id == s.Pilot) is { } owner) return $"Leased to {owner.Name}."; if (Going(s)) return "It's being removed.";
        if (Ground.Things.Contains(s)) return Ground.Lacks(s) ?? (first < Now + 60 && Stranded(s) ? "Someone is still parked there." : null);
        return !WillReach(s) ? "It won't have taxiway access." : Jobs.Find(j => j.Thing == s) is { } job && ReadyAt(job) is var ready && ready > first ? $"Still being built, ready {When(ready)} at the earliest." : null;
    }
    /// <summary>Whether the runway is free for both halves of a flight that starts at this time.</summary>
    public bool RunwayFree(Trip t, double first, List<Put>? moved = null, List<Put>? more = null)
    {
        foreach (var (m, at) in new[] { (t.Moves[0], first), (t.Moves[^1], first + t.Length) })
        {
            int free = Ground.Strips.Count(s => s.CantUse(t.Type) is null && !s.ClosedAt(at) && !s.DarkAt(at % 1440)), met = 0;
            foreach (var o in Trips) if (o != t && o.State == TripState.Booked)
            {
                double by = o.Moves[0].Done ? 0 : (more is not null && more.Exists(p => p.Trip == o) ? At(o, more) : At(o, moved)).first - o.Moves[0].At;
                foreach (var x in o.Moves) if (!x.Done && !x.Guess && Overlap(m, at, new Slot { At = x.At + by, Lead = x.Lead, Takes = x.Takes, Landing = x.Landing }, m.Landing && x.Landing ? Math.Max(WetGap(m, at), WetGap(x, x.At + by)) : 0)) met++;
            }
            if (met >= Math.Max(1, free)) return false;
        }
        return true;
    }

    /// <summary>The closest time to this one, inside the range, at which the runway is free. Or the time itself, if there is none near.</summary>
    public double Snap(Trip t, double first)
    {
        first = Math.Round(first / FieldTuning.SlotStep) * FieldTuning.SlotStep; bool inside = first >= t.Early && first <= t.Late;
        for (int d = 0; d <= 15; d += FieldTuning.SlotStep) foreach (double x in d == 0 ? new[] { first } : [first + d, first - d]) if ((!inside || x >= CanStart(t).from && x <= t.Late) && RunwayFree(t, x)) return x;
        return first;
    }

    /// <summary>Makes the moves, and books the flight if it was only asking. Null if it worked.</summary>
    public string? Carry(List<Put> moves)
    {
        var t = moves[0].Trip; if (Squeeze(t, moves[0].First, moves[0].Spot, out var why) is not { } now || !now.SequenceEqual(moves)) return why.Length > 0 ? why : "Something changed. Try again.";
        foreach (var (o, first, spot) in moves)
        {
            double by = first - o.Moves[0].At; foreach (var m in o.Moves) m.At += by; if (o.Visitor) o.Spot = o.Chosen = spot;
            if (o.State == TripState.Asking) { o.Outside = first < o.Early || first > o.Late; o.State = TripState.Booked; }
            Measure(o);
        }
        return null;
    }
    /// <summary>Everything this flight brings in if it starts at this time.</summary>
    public float WorthAt(Trip t, double first) => Worth(t) - LandingPay(t, t.Moves[0].At) + LandingPay(t, first) + (t.Fueled ? t.Type.FuelProfit : 0);
    /// <summary>Whether a booking can still be taken back for nothing: while the evening's planning goes on.</summary>
    public bool CanUnbook(Trip t) => t is { Ranged: true, Planned: true, State: TripState.Booked } && Now < t.Deadline && t.Moves[0].At >= Now + Notice(t) && !t.Moves[0].Started && !t.Moves[0].Done;
    /// <summary>Puts a flight that was planned a moment ago back among the requests.</summary>
    public bool Unbook(Trip t) { if (!CanUnbook(t)) return false; t.State = TripState.Asking; t.TakenOut = true; t.Outside = false; t.Spot = t.Chosen = 0; var (from, to) = CanStart(t); double by = (t.Best > 0 && t.Best >= from ? t.Best : Math.Clamp(t.Moves[0].At, from, Math.Max(from, to))) - t.Moves[0].At; foreach (var m in t.Moves) m.At += by; Measure(t); return true; }
    /// <summary>Puts a flight there, or says why not.</summary>
    public string? Fit(Trip t, double first, int spot) => Squeeze(t, first, spot, out var why) is { } moves ? Carry(moves) : why;

    // ---- When the plan goes wrong ----

    /// <summary>Some visitors call to say they are late. Their booking moves, whatever stands there then.</summary>
    void StepLateCalls()
    {
        if (Minute >= RangeTuning.PlannedUntil && !Today.Summed) { Today.Summed = true; if (Today.Visits > 0) Tell($"Today: {Today.Visits} {(Today.Visits == 1 ? "visit" : "visits")}, {Today.BestVisits} of {Today.BestAsked} best times, ${Today.Sums[(int)MoneyKind.Landing] + Today.Sums[(int)MoneyKind.Fuel] + Today.Sums[(int)MoneyKind.VisitorParking]:N0} in fees.", 1); }
        foreach (var t in Trips)
        {
            if (!t.Ranged || !t.Visitor || t.DropIn || t.RunsLate != 0 || t.State != TripState.Booked || t.Moves[0].Started || t.Moves[0].Done || Now < t.Moves[0].At - RangeTuning.LateCall) continue;
            t.RunsLate = -1; if (Dice() >= RangeTuning.LateShare) continue;
            int by = RangeTuning.LateLeast + Dice((RangeTuning.LateMost - RangeTuning.LateLeast) / FieldTuning.SlotStep + 1) * FieldTuning.SlotStep; double first = t.Moves[0].At + by, second = t.Nights > 0 ? t.Moves[^1].At : t.Moves[^1].At + by;
            if (first % 1440 > Dusk - 15 || second % 1440 > Dusk - 5) continue;
            t.RunsLate = by; if (t.AtBest(t.Moves[0].At)) t.Best = first; t.Early = first; t.Late = Math.Max(t.Late, first); t.Moves[0].At = first; t.Moves[^1].At = second;
            var clash = ParkingClashes().Find(x => x.a == t || x.b == t); Tell($"{t.Name} is running {by} min late and lands {When(first)}.{(clash.a is null ? "" : clash.a == t ? $" Overlaps {clash.b.Name} on {PlaceName(Spot(t.Spot)!)}." : $" {clash.a.Name} is still on {PlaceName(Spot(t.Spot)!)} then.")}", clash.a is null ? 0 : -1);
            if (clash.a is not null) PlanBroken++;
        }
    }
    /// <summary>Goes up when somebody who is late meets another booking.</summary>
    public int PlanBroken;
    /// <summary>Visits that overlap on one parking place, the earlier one first.</summary>
    public List<(Trip a, Trip b)> ParkingClashes()
    {
        var list = new List<(Trip, Trip)>(); if (!Ranges) return list;
        foreach (var b in Trips) if (b.Visitor && Spot(b.Spot) is not null && b.State == TripState.Booked && !b.Moves[0].Done && !b.Moves[0].Started)
            foreach (var o in Trips) if (o != b && o.Visitor && o.State == TripState.Booked && o.Spot == b.Spot && (o.Moves[0].At < b.Moves[0].At || o.Moves[0].At == b.Moves[0].At && o.Id < b.Id) && Math.Max(o.Moves[^1].At, o.Moves[0].Done ? Now : 0) > b.Moves[0].At) list.Add((o, b));
        return list;
    }

    // ---- Looking for a way ----

    /// <summary>Times worth trying on a parking place: the ends of the range, the best time, and right beside each visit that is there.</summary>
    IEnumerable<(double first, int spot)> Places(Trip t, bool outside = false, List<Put>? moved = null)
    {
        var (from, to) = CanStart(t); if (outside) { from = Math.Max(Round(Now + FieldTuning.MoveNotice), t.Early - RangeTuning.OutsideMost); to = t.Late + RangeTuning.OutsideMost; }
        if (!t.Visitor) { for (double x = from; x <= to; x += FieldTuning.SlotStep) yield return (x, t.Spot); yield break; }
        foreach (var s in Ground.Things.Where(s => s.Pilot == 0 && Suits(s, t.Type)).Concat(Jobs.Where(j => j.Kind == JobKind.Build && Suits(j.Thing!, t.Type)).Select(j => j.Thing!)))
        {
            var times = new SortedSet<double> { from, to, t.Moves[0].At }; if (t.Best > 0) times.Add(t.Best);
            foreach (var o in Trips) if (o != t && o.State == TripState.Booked && o.Visitor && At(o, moved) is var at && at.spot == s.Id) foreach (int room in new[] { 0, RangeTuning.Room }) foreach (int nudge in new[] { 0, 5, 10 }) { times.Add(Round(at.first + o.Length + room + nudge)); times.Add(Down(at.first - t.Length - room - nudge)); }
            foreach (double x in times) if (x >= from && x <= to) yield return (x, s.Id);
        }
    }
    /// <summary>What these moves change in landing fees.</summary>
    public double Gain(List<Put> moves) => moves.Sum(p => LandingPay(p.Trip, p.First) - (p.Trip.State == TripState.Asking ? 0 : LandingPay(p.Trip, p.Trip.Moves[0].At)));
    /// <summary>What these moves change in landing fees, with a little taken off for each flight that moves and for times too close together.</summary>
    double Score(List<Put> moves, List<Put>? moved) { double sum = 0; foreach (var p in moves) { sum += LandingPay(p.Trip, p.First) - (p.Trip.State == TripState.Asking ? 0 : LandingPay(p.Trip, At(p.Trip, moved).first)); if (p.Trip != moves[0].Trip) sum -= 4; } return RunwayFree(moves[0].Trip, moves[0].First, moved, moves) ? sum : sum - 40; }

    /// <summary>The best way to fit a flight in with one drag, or null.</summary>
    /// <param name="push">Whether other visits may be slid aside.</param>
    public List<Put>? OneDrag(Trip t, bool push = true, bool outside = false, List<Put>? moved = null, bool clear = false)
    {
        List<Put>? best = null; double most = double.MinValue;
        foreach (var (first, spot) in Places(t, outside, moved))
        {
            if (Squeeze(t, first, spot, out _, moved) is not { } moves || !push && moves.Count > 1 || clear && !RunwayFree(t, first, moved, moves)) continue;
            double score = Score(moves, moved); if (score > most) (best, most) = (moves, score);
        }
        return best;
    }
    /// <summary>A way that first takes one other visit elsewhere, or null: that first move, then the flight itself.</summary>
    public (List<Put> first, List<Put> then)? TwoDrags(Trip t)
    {
        if (!t.Visitor) return null;
        foreach (var o in Trips.Where(o => o != t && o.State == TripState.Booked && o.Visitor && !Fixed(o)).ToList())
        {
            if (OneDrag(t, moved: [new(o, o.Moves[0].At, -1)]) is null) continue;      // it isn't this one that is in the way
            foreach (var (x, spot) in Places(o)) if (!(x == o.Moves[0].At && spot == o.Spot) && Squeeze(o, x, spot, out _) is { } one && OneDrag(t, moved: one) is { } two) return (one, two);
        }
        return null;
    }
    /// <summary>How many drags it takes to fit a request inside its range: 0 if it fits without moving anyone, 1 if others slide aside, 2 if one has to go elsewhere first, 3 if no way was found.</summary>
    public int Drags(Trip t) => OneDrag(t, false) is not null ? 0 : OneDrag(t) is not null ? 1 : TwoDrags(t) is not null ? 2 : 3;
}
