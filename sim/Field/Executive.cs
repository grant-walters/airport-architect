using System.Numerics;
using System.Text.Json.Serialization;

namespace AirportSim;

public sealed partial class Slot
{
    /// <summary>Only a guess. A visiting jet leaves when its guests are done, so this doesn't hold the runway for anyone.</summary>
    public bool Guess;
}

public sealed partial class Trip
{
    [JsonIgnore] public bool Jet => Type.Size > 0;
    /// <summary>When the guests of a visiting jet will really want to leave. The player isn't told.</summary>
    public double CallAt;
    /// <summary>The time they asked for, once they have called.</summary>
    public double Wanted;
    /// <summary>They wanted to leave at a time that was taken. Until then they can still be let go first.</summary>
    public double DecideBy;
    public float LateLanding; public bool NoFuel, NoSeat, Dark;
    /// <summary>The guests waited in a room that was too full, or in a spacious one of their own.</summary>
    public bool Packed, Spacious;
}

public sealed partial class Pilot
{
    [JsonIgnore] public bool Jet => Type.Size > 0;
    /// <summary>First of the spaces it has in a jet hangar.</summary>
    public int Bay;
    /// <summary>The day it leaves if comfort isn't put right, or 0.</summary>
    public int LeavesOn;
}

/// <summary>A jet that will ask to come, later today or for tomorrow.</summary>
public sealed record JetCall(double At, string Plane, int Pilot, int First, int Stay);

/// <summary>What guests said when they left.</summary>
public sealed record GuestNote(double At, string Name, string Plane, int Stars, string Text);

/// <summary>What one kind of private plane needs before it comes, and what is still in the way.</summary>
public sealed record JetWish(FieldPlane Plane, bool Curious, List<string> Lacks, bool Shed = false) { public bool Comes => Lacks.Count == 0; }

/// <summary>
/// The second stage: fewer customers than on the small airfield, who pay far more and are hard to please. Goodwill decides how many come,
/// and comfort decides which. It all runs on the same field, so small planes can stay.
/// </summary>
public sealed partial class Aerodrome
{
    /// <summary>1 is the recreational airfield, 2 the executive airport.</summary>
    public int Stage = 1;
    public bool AutoJets;
    /// <summary>Flights by private jets and the Jack Air so far, counting landings and takeoffs.</summary>
    public int JetFlights;
    public bool JetLanded;
    public List<JetCall> JetCalls = [];
    public List<GuestNote> Reviews = [];
    /// <summary>Happy visits by each kind of plane, at four stars or more.</summary>
    public Dictionary<string, int> HappyJets = [];

    [JsonIgnore] public IEnumerable<Trip> Impatient => Trips.Where(t => t.State == TripState.Booked && t.DecideBy > Now && t.Next is { Started: false });

    /// <summary>Goes up when a jet wants to leave and can't, so the clock can slow down for it. Not saved.</summary>
    [JsonIgnore] public int JetTrouble { get; private set; }

    public void BeginExecutive()
    {
        if (Stage >= 2) return;
        Stage = 2; StageDone = false; PlanJets(Math.Floor(Now / 1440) * 1440);
        Tell("Private jets have heard of you. See Guests for what each of them expects.", 1);
    }

    /// <summary>Starts straight in this stage, on a field like the one a first stage ends with.</summary>
    public static Aerodrome NewExecutive(string name, string code, int seed = 1, string title = "field")
    {
        var a = New(name, code, seed, title); a.Money = ExecutiveTuning.StartingMoney; a.Goodwill = ExecutiveTuning.StartingGoodwill; a.Handled = FieldTuning.GoalFlights; a.Today.Goodwill = a.Goodwill;
        var g = a.Ground; var s = g.Strips[0]; s.Length = FieldTuning.GoalRunway; s.Paved = [.. Enumerable.Repeat((byte)1, s.Length)];
        for (int x = 40; x <= 71; x++) g[Grounds.At(x, 15)] = Cover.Taxiway;
        foreach (int x in new[] { 43, 71 }) for (int y = 12; y <= 14; y++) g[Grounds.At(x, y)] = Cover.Taxiway;
        Thing Put(ThingKind k, int x, int y, int rot = 0) { var t = new Thing { Id = a.NextId++, Kind = k, X = x, Y = y, Rot = rot }; g.Things.Add(t); return t; }
        Pilot? big = a.Waiting.FirstOrDefault(p => !p.WantsHangar);
        foreach (int x in new[] { 50, 52, 54, 56 }) a.Settle(x == 50 ? a.Waiting.First(p => p.WantsHangar) : a.MakePilot(true), Put(ThingKind.Hangar, x, 16));
        if (big is not null) a.Settle(big, g.Things.First(t => t.Kind == ThingKind.TieDown && t.Pilot == 0));
        Put(ThingKind.TieDown, 58, 16); Put(ThingKind.TieDown, 60, 16); Put(ThingKind.Pump, 50, 13, 2);
        a.Trucks.Add(new Truck { Id = a.NextId++, Pos = a.TruckHome(1) });
        a.Shed.Desk = true; a.Clerk = a.AutoLocals = a.AutoVisitors = true;
        a.Coming.Clear(); a.PlanDay(first: true); a.BeginExecutive();
        return a;
    }

    // ---- Who comes ----

    static bool Lands(ThingKind k, FieldPlane p) => k == ThingKind.LargeStand || k == ThingKind.JetStand && p.Size == 1;
    /// <summary>Whether a visitor in this plane can park here.</summary>
    static bool Suits(Thing s, FieldPlane p) => p.Size == 0 ? s.Kind == ThingKind.TieDown : Lands(s.Kind, p);
    static string ParkingFor(FieldPlane p) => p.Size == 0 ? "tie-down" : p.Size == 1 ? "jet stand" : "large jet stand";

    /// <summary>What a kind of plane still needs before it visits, or before it leases hangar space.</summary>
    public JetWish Wish(FieldPlane p, bool toStay = false)
    {
        var lacks = new List<string>();
        if (!Ground.Strips.Exists(s => s.CantUse(p) is null)) lacks.Add(Ground.Strips.Count == 0 ? "There is no runway." : Ground.Strips.OrderByDescending(s => s.AllPaved ? s.Length : 0).First().CantUse(p)!);
        bool house = TerminalOpen, shed = !house && !toStay && p.Expects == 1;      // only the plane that expects least, and seldom
        if (!house && !shed) lacks.Add(Terminal is { } shut ? $"Private terminal closed: {Ground.Lacks(shut)}" : "Needs a private terminal.");
        if (!toStay && !Ground.Things.Exists(t => Suits(t, p) && Ground.Lacks(t) is null)) lacks.Add($"Needs a {ParkingFor(p)}.");
        bool curious = !toStay && Comfort == p.Expects - 1;
        if (house && Comfort < p.Expects && !curious) lacks.Add($"Needs comfort {p.Expects - (toStay ? 0 : 1)}{(Misses(p.Expects - (toStay ? 0 : 1)) is { } m ? $" ({m})" : "")}.");
        return new(p, curious, lacks, shed);
    }
    public static IEnumerable<FieldPlane> Jets => FieldPlane.All.Where(p => p.Size > 0);

    void PlanJets(double midnight)
    {
        if (Stage < 2) return;
        double busy = ExecutiveTuning.JetsPerDay * (0.4 + Goodwill * 0.012) * (Weekend ? ExecutiveTuning.WeekendFactor : 1);
        foreach (var p in Jets)
        {
            var wish = Wish(p); if (!wish.Comes) continue;
            for (double n = busy * p.Calls * (wish.Shed ? ExecutiveTuning.ShedShare : wish.Curious ? ExecutiveTuning.CuriousShare : 1); Dice() < n; n--)
            {
                double land = midnight + FlyingTime(FieldTuning.Dawn + 30, Dusk - 150); bool nights = Dice() < 0.3; if (Dice() < 0.4) land += 1440;
                double ask = land > midnight + 1440 ? midnight + 14 * 60 + Dice() * 300 : land - Between(45, 110); if (ask < Now + 1) continue;
                JetCalls.Add(new(ask, p.Id, 0, (int)land, nights ? 1440 * (1 + Dice(2)) + (int)Between(-300, 200) : 90 + Dice(22) * 10));
            }
        }
        foreach (var o in Locals.Where(o => o.Jet && Dice() < o.Keen))
        {   // owners who keep a jet here call the same morning, and not long before
            double off = midnight + FlyingTime(FieldTuning.Dawn + 45, Dusk - 240); int away = 120 + Dice(30) * 10; away = (int)Math.Min(away, midnight + Dusk - 30 - off);
            if (off - 45 > Now && away >= 60) JetCalls.Add(new(off - Between(35, 55), o.Plane, o.Id, (int)off, away));
        }
    }

    /// <summary>Kinds of plane that could come when last looked. When something new makes room for another kind, one of them calls soon.</summary>
    public List<string> CouldCome = [];
    void NewsTravels()
    {
        var can = Jets.Where(p => Wish(p) is { Comes: true, Shed: false }).Select(p => p.Id).ToList();
        foreach (string id in can.Except(CouldCome))
        {
            double ask = Now + Between(8, 35), land = ask + Between(50, 80), midnight = Math.Floor(Now / 1440) * 1440; if (land - midnight > Dusk - 170) { ask = midnight + 1440 + Dawn + Between(0, 40); land = ask + 75; } else if (land - midnight < Dawn + 60) { ask += Dawn + 60 - (land - midnight); land = midnight + Dawn + 60; }
            JetCalls.Add(new(ask, id, 0, (int)land, 90 + Dice(12) * 10)); Tell($"Word gets around: a {FieldPlane.Get(id).Type.Name} can come here now.", 1);
        }
        CouldCome = can;
    }

    void AskForJet(JetCall c)
    {
        var owner = Pilots.Find(p => p.Id == c.Pilot); if (c.Pilot != 0 && (owner is not { Home: not 0 } || Trips.Exists(t => t.Pilot == c.Pilot && t.State != TripState.Over) || !Crafts.Exists(x => x.Pilot == c.Pilot && x.State == CraftState.Parked))) return;
        double first = Round(Math.Max(c.First, Now + 25)), second = Round(first + c.Stay), day = second % 1440;
        if (owner is null) { if (day > Dusk - 45) second += Dusk - 45 - day; if (day < Dawn + 60) second += Dawn + 60 - day; if (second < first + 60) return; }
        var type = FieldPlane.Get(c.Plane);
        var t = new Trip { Id = NextId++, Asked = Now, State = TripState.Asking, Plane = c.Plane, Name = owner?.Name ?? NewName(), Pilot = c.Pilot, Paint = owner?.Paint ?? Dice(300), Flex = owner is null ? 15 + Dice(4) * 10 : 15, Spot = owner?.Home ?? 0, WantsFuel = Dice() < 0.85, People = 1 + Dice(type.Size == 2 ? 10 : type.Jet ? 6 : 5) };
        t.Ahead = first - Now > 5 * 60; t.Deadline = Now + AnswerTime(first - Now, ExecutiveTuning.AnswerMinutes);
        t.Moves.Add(new Slot { Landing = owner is null, At = first }); t.Moves.Add(new Slot { Landing = owner is not null, At = second, Guess = owner is null });
        if (owner is null) t.CallAt = second + Between(-ExecutiveTuning.EarlierBy, ExecutiveTuning.LaterBy) - ExecutiveTuning.NoticeLeast; else t.Wanted = first;
        Measure(t); Trips.Add(t); Today.Requests++; LastAsked = Now; Desk(t);
    }

    /// <summary>What one night costs a visitor.</summary>
    public static float NightFee(Trip t) => t.Jet ? t.Type.Night : FieldTuning.VisitorNight;
    /// <summary>When a visitor plans to leave. A jet may leave earlier or later than that.</summary>
    static double About(Trip o) => o.Moves[^1].At;
    /// <summary>
    /// How likely a visiting jet is still on its stand at a time after it said it would leave, from 0 to 1. Nobody knows when its guests are done, but the longer
    /// they stay without calling, the later they will be.
    /// </summary>
    public double StillThere(Trip o, double at) => StillThere(o, About(o), at);
    double StillThere(Trip o, double about, double at)
    {
        if (o.State == TripState.Over || o.Moves[^1] is not { Guess: true, Done: false }) return 0;
        double last = about + ExecutiveTuning.LaterBy + 5 * ExecutiveTuning.NoticeSteps, first = about - ExecutiveTuning.EarlierBy; if (o.Moves[0].Done) first = Math.Max(first, Now + ExecutiveTuning.NoticeLeast);
        return first >= last ? at < last ? 1 : 0 : Math.Clamp((last - at) / (last - first), 0, 1);
    }
    static string Odds(double chance) => $"about {Math.Clamp((int)Math.Round(chance * 10), 1, 9)} in 10";
    /// <summary>The latest moment a visitor may still be on its parking place.</summary>
    static double GoneBy(Trip o) => o.Moves.Count < 2 ? o.Moves[0].At : o.Moves[1].At + Unsure(o);
    static double Unsure(Trip o) => o.Moves[^1].Guess ? ExecutiveTuning.LaterBy + 10 : 0;
    /// <summary>A jet that moves its visit also calls later, and one that agrees to leave later doesn't hold it against anyone.</summary>
    static void Agreed(Trip t, Slot m, double at) { if (!t.Jet || m.Landing == t.Visitor) return; if (m.Guess) t.CallAt += at - m.At; else { t.Wanted = at; t.DecideBy = 0; } }

    // ---- Short notice ----

    void StepJets()
    {
        if (Stage < 2) return; if (Ticks % 300 == 0) NewsTravels();
        foreach (var t in Trips) if (t.DecideBy > 0 && Now >= t.DecideBy)
        {   // nobody chose in time, so it waits
            bool now = Now < t.DecideBy + 5; t.DecideBy = 0; if (!now || t.State != TripState.Booked || t.Next is not { Started: false } m) continue;
            Tell($"{t.Name} leaves at {Planner.Clock(m.At % 1440)} instead of {Planner.Clock(t.Wanted % 1440)}: {(InFrontOf(t) is [var o, ..] ? $"{o.trip.Name} has the runway" : "the runway was taken")}, and you didn't choose who waits.", -1, Ground.Find(t.Spot)?.Center);
        }
        for (int i = JetCalls.Count - 1; i >= 0; i--) if (JetCalls[i].At <= Now) { var c = JetCalls[i]; JetCalls.RemoveAt(i); AskForJet(c); }
        foreach (var t in Trips.Where(t => t.State == TripState.Booked && t.Jet && t.Moves[0].Done && Now >= t.CallAt && t.Next is { Guess: true }).ToList())
            if (Crafts.Exists(c => c.Id == t.Craft && c.State == CraftState.Parked) && Now > t.Moves[0].At + 40) CallForPlane(t, t.Next!);
    }

    /// <summary>The guests are done and want to leave soon. If that time is taken they wait for the next free one, unless the player lets them go first.</summary>
    void CallForPlane(Trip t, Slot m)
    {
        double want = Round(Now + ExecutiveTuning.NoticeLeast + 5 * Dice(ExecutiveTuning.NoticeSteps)), day = want % 1440; var at = Ground.Find(t.Spot)?.Center;
        m.Guess = false; t.Wanted = want; Measure(t);
        if (day > Dusk || day < Dawn)
        {   // nobody can leave in the dark
            t.Dark = day > Dusk; m.At = Math.Floor(want / 1440 + (day > Dusk ? 1 : 0)) * 1440 + Dawn + 45; while (Clash(t, m, m.At) is not null && m.At % 1440 < Dusk) m.At += FieldTuning.SlotStep;
            t.Wanted = m.At; Earn(MoneyKind.VisitorParking, NightFee(t)); Tell($"{t.Name} can't leave at {Planner.Clock(day)}: {(Ground.Strips.Exists(s => s.Lit) ? "the airport is closed for the night" : "there are no runway lights")}. They stay the night{(t.Dark ? " and aren't happy about it" : "")}.", -1, at); JetTrouble++; StaysOn(t, m.At); return;
        }
        if (Stops(t.Type, false, want) is { } sky) { m.At = want; WaitOut(t, m, sky); return; }      // nobody's fault, so they don't hold it against you
        m.At = FirstFree(t, m, want, 240) ?? want; StaysOn(t, m.At);
        if (m.At <= want) return;      // nothing to decide, and the schedule shows it
        JetTrouble++; t.DecideBy = Math.Min(Now + ExecutiveTuning.DecideWithin, want - 15);
        Spell? past = null; for (double at2 = want; at2 < m.At && past is null; at2 += FieldTuning.SlotStep) past = Stops(t.Type, false, at2);      // the wait may be longer because of the weather
        Tell($"{t.Name} wants to leave at {Planner.Clock(day)}, but the runway is taken{(past is null ? "" : $", and then comes the {past.Word}")}. They'll wait until {Planner.Clock(m.At % 1440)} unless you let them go first.", -1, at);
    }

    double? FirstFree(Trip t, Slot m, double from, int within)
    {
        for (int d = 0; d <= within; d += FieldTuning.SlotStep) if (Clash(t, m, from + d) is null) return from + d;
        return null;
    }

    /// <summary>Booked moves that would be in the way if this jet left when it wants to.</summary>
    public List<(Trip trip, Slot move)> InFrontOf(Trip t)
    {
        if (t.Next is not { } m) return [];
        return [.. Trips.Where(o => o != t && o.State == TripState.Booked).SelectMany(o => o.Moves.Where(x => !x.Done && !x.Guess && Overlap(m, t.Wanted, x)).Select(x => (o, x)))];
    }

    /// <summary>Moves whoever is in the way to later, so an impatient jet can leave when it wants. They don't love it. Null if it worked.</summary>
    public string? LetFirst(Trip t)
    {
        if (t.State != TripState.Booked || t.Next is not { Started: false, Landing: false } m || Now >= t.DecideBy) return "It's too late for that.";
        var others = InFrontOf(t); if (others.Find(o => o.move.Started) is { trip: { } busy }) return $"{busy.Name} is already under way.";
        double had = m.At; m.At = t.Wanted; var undo = new List<(Slot s, double at, double? wanted)>(); var spots = others.Select(o => (o.trip, o.trip.Spot)).ToList();
        string Undo(string why) { foreach (var (s, at, w) in undo) (s.At, s.Wanted) = (at, w); foreach (var (o, spot) in spots) if (o.Spot != spot) { o.Spot = spot; Measure(o); } m.At = had; return why; }
        foreach (var (o, x) in others)
        {
            undo.AddRange(o.Moves.Select(y => (y, y.At, y.Wanted))); double from = x.At; x.At = double.MinValue / 4;
            var free = FirstFree(o, x, Round(Math.Max(from, m.At + m.Takes + x.Lead)), ExecutiveTuning.MoveOthersWithin);
            var next = o.Moves.Find(y => y != x && !y.Done && !y.Guess && y.At > from); double? later = free is { } f && next is not null && next.At < f + 30 ? FirstFree(o, next, Round(f + 30), ExecutiveTuning.MoveOthersWithin) : next?.At;
            if (free is null || next is not null && later is null || o.Moves[0].Done && MakeRoom(o, free.Value, false, tight: false) is not null) return Undo($"There is no room to move {o.Name} within an hour.");
            x.Wanted ??= from; x.At = free.Value; if (next is not null && next.At != later) { next.Wanted ??= next.At; next.At = later!.Value; }
            if (o.Moves[0].Done) MakeRoom(o, x.At, true);
            else if (o.Visitor && Taken(o))
            {   // someone else has the same place soon after, so this visit needs another one
                if (FreeSpot(o, o.Moves[0].At, GoneBy(o)) is not { } other) { if (!Trips.Exists(p => p != o && p.Spot == o.Spot && Needs(p, o.Moves[0].At, About(o), true))) continue; return Undo($"{o.Name} would have nowhere to park after making way."); }
                o.Spot = other.Id; Measure(o);
            }
        }
        if (Clash(t, m, m.At) is { } still) return Undo(still);
        t.DecideBy = 0;
        foreach (var (o, x) in others) { Please(o, ExecutiveTuning.MovedForJet); Tell($"{o.Name} made way for {t.Name}, and now {(x.Landing ? "lands" : "takes off")} at {Planner.Clock(x.At % 1440)}."); }
        return null;
    }
    /// <summary>Whether another booking needs this visitor's parking place at the same time.</summary>
    bool Taken(Trip t) => Trips.Exists(o => o != t && o.Spot == t.Spot && Needs(o, t.Moves[0].At, GoneBy(t), false));
    public void LetWait(Trip t) => t.DecideBy = 0;

    // ---- What they thought of it ----

    /// <summary>Takes the place of the plain goodwill for a flight. Visitors and owners rate the whole visit when they leave.</summary>
    void JudgeJet(Trip t, Slot m)
    {
        JetFlights++; double late = Now - (m.Landing ? m.At : Math.Min(m.At, t.Wanted)) - (m.Landing ? 0 : 6);
        if (m.Landing)
        {
            if (t.Type.Jet && !JetLanded) { JetLanded = true; Tell("Your first private jet has landed. You can now use the title Executive Airport (see Office).", 1); }
            t.LateLanding = (float)late; if (t.Visitor) return;
        }
        int stars = 5; string? worst = null; void Off(int n, string why) { stars -= n; worst ??= why; }
        if (t.Dark) Off(2, "We had to stay a night because there are no runway lights.");
        if (!m.Landing && late > ExecutiveTuning.LateLeaving) Off(late > ExecutiveTuning.VeryLateLeaving ? 2 : 1, $"We left {late:F0} minutes later than we wanted.");
        if (Misses(t.Type.Expects) is { } miss) { if (Felt(t) < t.Type.Expects) Off(1, $"There was {miss}."); } else if (t.Packed && !t.NoSeat && Felt(t) < t.Type.Expects) Off(1, "The lounge was packed.");
        if (t.LateLanding > ExecutiveTuning.LateLanding) Off(1, $"We circled for {t.LateLanding:F0} minutes before landing.");
        if (t.NoFuel) Off(1, "Nobody came to fuel the plane."); if (t.NoSeat) Off(1, "We had to stand while we waited.");
        stars = Math.Max(1, stars); Please(t, ExecutiveTuning.StarGoodwill[stars]);
        if (stars == 5) { float tip = MathF.Round(t.Type.LandingFee * ExecutiveTuning.Tip); Earn(MoneyKind.Landing, tip); Paid?.Invoke(Crafts.Find(c => c.Trip == t.Id)?.Pos ?? default, tip); }
        if (t.Visitor && LoungeBill(t) is > 0 and var bill) { Earn(MoneyKind.VisitorParking, bill); Paid?.Invoke(Terminal!.Center, bill); }
        if (stars >= 4) HappyJets[t.Plane] = HappyJets.GetValueOrDefault(t.Plane) + 1;
        worst ??= (t.Id % 4) switch { 0 => "Quick, quiet and friendly. We'll be back.", 1 => "Everything was ready when we were.", 2 => "The best small airport around.", _ => "Nobody made us wait." };
        Reviews.Add(new(Now, t.Name, t.Plane, stars, worst)); if (Reviews.Count > 40) Reviews.RemoveAt(0);
        var (cause, where) = !m.Landing && late > ExecutiveTuning.LateLeaving ? BlameFor(t, m) : ("", null);
        if (t.Visitor && stars < 4) Tell($"{t.Name} gave you {stars} of 5 stars: \"{worst}\"{(worst!.StartsWith("We left") ? cause : "")}", stars < 3 ? -1 : 0, where);
        t.LateLanding = 0; t.NoFuel = t.NoSeat = t.Dark = t.Packed = t.Spacious = false;
    }

    // ---- Owners who lease ----

    public const int Bays = 3;
    IEnumerable<int> BaysOf(FieldPlane p, int first) => Enumerable.Range(first, p.Size);
    /// <summary>The first free space for this plane in a jet hangar, or -1. The largest take two side by side.</summary>
    public int FreeBay(Thing hangar, FieldPlane p)
    {
        var taken = Pilots.Where(o => o.Home == hangar.Id).SelectMany(o => BaysOf(o.Type, o.Bay)).ToHashSet();
        for (int b = Bays - p.Size; b >= 0; b--) if (!BaysOf(p, b).Any(taken.Contains)) return b;
        return -1;
    }
    /// <summary>For jets and jet hangars, null if this owner can have a space, or why not. False if the ordinary rules apply.</summary>
    bool CantLeaseJet(Pilot p, Thing home, out string? why)
    {
        why = null; if (!p.Jet && home.Kind != ThingKind.JetHangar) return false;
        why = !p.Jet ? "It's too expensive for a small plane." : home.Kind != ThingKind.JetHangar ? $"{p.Name} wants space in a jet hangar." : Ground.Lacks(home) ?? (FreeBay(home, p.Type) < 0 ? $"There isn't enough space left for a {p.Type.Type.Model}." : Ground.Strips.Exists(s => s.CantUse(p.Type) is null) ? null : Ground.Strips[0].CantUse(p.Type));
        return true;
    }

    void JetMidnight()
    {
        if (Stage < 2) return;
        foreach (var p in Locals.Where(p => p.Jet).ToList())
        {
            if (Comfort >= p.Type.Expects) { if (p.LeavesOn > 0) Tell($"{p.Name} is glad that's been put right, and stays.", 1); p.LeavesOn = 0; }
            else if (p.LeavesOn == 0) { p.LeavesOn = Day + ExecutiveTuning.DaysToFix; Tell($"{p.Name} expects comfort {p.Type.Expects}, and there is {Misses(p.Type.Expects)}. They leave in {ExecutiveTuning.DaysToFix} days unless that changes.", -1); }
            else if (Day >= p.LeavesOn && CantEvict(p) is null) { Tell($"{p.Name} took their {p.Type.Type.Model} elsewhere. There was {Misses(p.Type.Expects)}.", -1); Leave(p); }
        }
        var can = Jets.Where(p => Wish(p, true).Comes).ToList(); if (can.Count > 0 && Waiting.Count(p => p.Jet) < ExecutiveTuning.MostOwnersWaiting && Dice() < ExecutiveTuning.OwnersPerDay * Goodwill / 50)
        {
            double r = Dice() * can.Sum(p => p.Calls); var type = can[^1]; foreach (var p in can) if ((r -= p.Calls) < 0) { type = p; break; }
            var o = MakePilot(true, type.Id, Between(0.3f, 0.65f)); o.Rent = MathF.Round(type.Rent * Between(0.85f, 1.2f) / 5) * 5; o.FuelShare = 0.9f; o.Until = Day + 5 + Dice(4);
            Tell($"{o.Name} would like to keep a {type.Type.Model} in a jet hangar for ${o.Rent:N0} a day.", 1);
        }
    }

    // ---- What it costs, and what needs attention ----

    float JetWages => TerminalWages + FuelTrucks.Count * ExecutiveTuning.TruckWage;

    void JetAlerts(List<Alert> list)
    {
        if (Stage < 2) return;
        foreach (var t in Impatient.Reverse()) list.Insert(0, new($"{t.Name} wants to leave at {Planner.Clock(t.Wanted % 1440)}, but the runway is taken.", Ground.Find(t.Spot)?.Center, t.Craft));
        if (Terminal is null) list.Add(new("No private terminal: only the odd Jack Air will visit.", null, 0, false));
        else if (Crowded) list.Add(new($"Terminal overcrowded: comfort {Comfort} instead of {BuiltComfort} until {When(CrowdedUntil)}.", Terminal.Center));
        if (FuelTrucks.Count == 0 && Trips.Exists(t => t.State == TripState.Booked && t.Type.Jet && t.WantsFuel)) list.Add(new("No fuel trucks: jets can't refuel. Build a fuel depot.", null));
        foreach (var p in Locals.Where(p => p.LeavesOn > 0)) list.Add(new($"{p.Name} leaves {(p.LeavesOn - Day <= 0 ? "tonight" : p.LeavesOn - Day == 1 ? "tomorrow night" : $"in {p.LeavesOn - Day} days")}: there is {Misses(p.Type.Expects) ?? "nothing wrong any more"}.", Ground.Find(p.Home)?.Center));
        int n = Waiting.Count(p => p.Jet); bool free = Waiting.Any(p => p.Jet && Ground.Things.Exists(h => h.Kind == ThingKind.JetHangar && CantLease(p, h) is null));
        if (n > 0) list.Add(new($"{n} jet {(n == 1 ? "owner wants" : "owners want")} hangar space{(free ? ". There is room." : ".")}", null, 0, false));
    }

    List<Requirement> AfterExecutive()
    {
        string best = Jets.MaxBy(p => p.Expects)!.Id; int happy = HappyJets.GetValueOrDefault(best), based = Locals.Count(p => p.Jet);
        return
        [
            new($"Happy {AircraftType.Get(best).Model} visit", happy > 0, $"{Math.Min(happy, 1)} / 1"),
            new("Terminal comfort", BuiltComfort >= ExecutiveTuning.GoalComfort, $"{Math.Min(BuiltComfort, ExecutiveTuning.GoalComfort)} / {ExecutiveTuning.GoalComfort}"),
            new("Private plane flights", JetFlights >= ExecutiveTuning.GoalJets, $"{Math.Min(JetFlights, ExecutiveTuning.GoalJets)} / {ExecutiveTuning.GoalJets}"),
            new("Jets based here", based >= ExecutiveTuning.GoalBased, $"{based} / {ExecutiveTuning.GoalBased}"),
            new("Runway lights", Ground.Strips.Exists(s => s.Lit), $"{(Ground.Strips.Exists(s => s.Lit) ? 1 : 0)} / 1"),
            new("Goodwill", Goodwill >= ExecutiveTuning.GoalGoodwill, $"{MathF.Floor(Goodwill):F0} / {ExecutiveTuning.GoalGoodwill:F0}"),
        ];
    }
}
