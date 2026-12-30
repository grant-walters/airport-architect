using System.Numerics;

namespace AirportSim;

/// <summary>One step in a "why?" chain. Clicking it takes the camera to the place.</summary>
public sealed record Link(string Text, Vector2? At = null, int ObjectId = 0, int FlightIndex = -1);

/// <summary>Turns the state of the airport into plain sentences. Every problem should explain itself.</summary>
public sealed partial class Simulation
{
    static string Min(double m) => Math.Round(m) is var r && r == 1 ? "1 minute" : $"{r} minutes";
    static string S(int n, string one, string? many = null) => n == 1 ? $"1 {one}" : $"{n} {many ?? one + "s"}";

    public string Status(Flight f) => f.Phase switch
    {
        FlightPhase.Expected when Time < f.ArrivalTime => $"Arrives at {Planner.Clock(f.Plan.Arrives)}",
        FlightPhase.Expected when !FireCovered(f) => "Circling until fire cover is back",
        FlightPhase.Landing when BurningNow(f) => "Stopped on the runway with an engine fire",
        FlightPhase.AtStand when OnFire(f) => "Fuel spill, everything stopped",
        FlightPhase.TaxiOut when !FireCovered(f) => "Holding until fire cover is back",
        FlightPhase.Expected => "Circling, waiting to land",
        FlightPhase.Landing => "Landing",
        FlightPhase.TaxiIn => StandFree(f.Plan.Stand, f) ? "Taxiing to its stand" : $"Waiting for stand {f.Plan.Stand + 1} to empty",
        FlightPhase.AtStand when f.ReadyToPush => "Ready to leave",
        FlightPhase.AtStand when f.BoardingOpen && !f.DoorsClosed => $"Boarding, {f.Boarded} of {f.Expected}",
        FlightPhase.AtStand => "At its stand",
        FlightPhase.Pushback => "Pushing back",
        FlightPhase.TaxiOut => "Taxiing to the runway",
        FlightPhase.TakingOff => "Taking off",
        _ => f.OnTime ? "Left on time" : $"Left {Min(f.MinutesLate)} late",
    };

    /// <summary>The turnaround checklist, in the order shown to the player.</summary>
    public (string name, float progress, string detail)[] Checklist(Flight f)
    {
        bool here = f.OnStandAt >= 0;
        int bagTotal = f.BagsAccepted;
        float cleanTotal = Tuning.CleaningBase + f.Plan.Seats * Tuning.CleaningPerSeat;
        int off = f.Phase < FlightPhase.AtStand ? 0 : 1;
        (string, float, string)[] all =
        [
            ("Passengers off", !here ? 0 : f.Deplaned ? 1 : 1 - f.ArrivalsAboard / (float)f.Plan.Seats, f.Deplaned && here ? "Done" : $"{f.ArrivalsAboard} still aboard"),
            ("Bags off", !here ? 0 : f.ArrivalBags == 0 ? 1 : f.ArrivalBagsUnloaded / (float)f.ArrivalBags, $"{f.ArrivalBagsUnloaded} of {f.ArrivalBags}"),
            ("Cleaning", f.Cleaned ? 1 : !here || !f.Deplaned ? 0 : 1 - f.CleaningLeft / cleanTotal, f.Cleaned ? "Done" : off == 1 && f.Deplaned ? "Under way" : "After passengers are off"),
            ("Fuel", f.Fueled ? 1 : Vehicles.Find(v => v.Job == Job.Fuel && v.Flight == f && v.Working) is { } t ? 1 - t.Timer / MathF.Max(1, f.FuelLeft) : 0, f.Fueled ? "Done" : "Waiting or under way"),
            ("Bags on", bagTotal == 0 ? 0 : f.BagsLoaded / (float)bagTotal, $"{f.BagsLoaded} of {bagTotal} checked in"),
            ("Passengers on", f.Expected == 0 ? 0 : f.Boarded / (float)f.Expected, $"{f.Boarded} of {f.Expected}" + (f.Missed > 0 ? $", {f.Missed} missed it" : "")),
            ("Pushback", f.PushedAt >= 0 ? 1 : 0, f.PushedAt >= 0 ? $"Left at {Planner.Clock(f.PushedAt / Tuning.SecondsPerGameMinute)}" : $"Due {Planner.Clock(f.Plan.Departs)}"),
        ];
        // Small planes carry no checked bags and need no tug.
        return f.Plan.Private ? [.. all.Where((_, i) => i is not (1 or 4)).Select(r => r.Item1 == "Pushback" ? ("Leaving", r.Item2, r.Item3) : r)] : all;
    }

    /// <summary>"Why is this late?" from the plane back to the root problem.</summary>
    public List<Link> Why(Flight f)
    {
        var links = new List<Link>();
        var at = Airfield.Stand(f.Plan.Stand);
        double late = Minute - f.Plan.Departs;
        if (f.PushedAt >= 0)
        {
            if (f.OnTime) { links.Add(new($"{f.Plan.Code} left on time.", null)); return links; }
            links.Add(new($"{f.Plan.Code} left {Min(f.MinutesLate)} late.", at, 0, f.Index));
            foreach (var (minutes, i) in f.Delay.Select((d, i) => (d, i)).Where(d => d.d >= 0.8f).OrderByDescending(d => d.d))
                links.Add(new($"{Min(minutes)}: {CauseName((Cause)i)}.", at, 0, f.Index));
            return links;
        }
        links.Add(new(late >= 1 ? $"{f.Plan.Code} is {Min(late)} late." : $"{f.Plan.Code} is due out {(late > -1 ? "now" : "in " + Min(-late))}.", at, 0, f.Index));
        switch (f.Blocker)
        {
            case null: links.Add(new(f.Phase < FlightPhase.AtStand ? "Nothing is holding it up yet." : "Everything is on schedule.")); break;
            case Cause.LateArrival: WhyLateArrival(f, links); break;
            case Cause.Emergency: links.Add(new("Fuel has spilled round the plane, so all work on it has stopped.", at)); WhyFire(links); break;
            case Cause.Deplaning: links.Add(new($"Passengers are still getting off: {f.ArrivalsAboard} to go.", at)); AddLateStart(f, links); break;
            case Cause.Cleaning: links.Add(new("The cabin is being cleaned.", at)); AddLateStart(f, links); break;
            case Cause.Unloading: links.Add(new($"Arriving bags are still aboard: {f.ArrivalBags - f.ArrivalBagsUnloaded} to go.", at)); WhyVehicle(VehicleKind.BagCart, f, links); break;
            case Cause.Fuel: links.Add(new("It has not finished fueling.", at)); WhyVehicle(VehicleKind.FuelTruck, f, links); break;
            case Cause.Bags: WhyBags(f, links); break;
            case Cause.Boarding: links.Add(new(f.BoardingOpen ? $"Boarding is under way: {f.Boarded} of {f.Expected} aboard." : $"Boarding opens at {Planner.Clock(f.Plan.Departs - BoardingOpens(f))}.", at)); if (late > -15) AddLateStart(f, links); break;
            case Cause.HeldForPassengers: WhyPassengers(f, links); break;
            case Cause.Tug: links.Add(new("It is ready, but needs a tug.", at)); WhyVehicle(VehicleKind.Tug, f, links); break;
            case Cause.Taxiway:
                var other = Planes.Find(p => p.Flight != f && p.Flight.Phase is FlightPhase.TaxiIn or FlightPhase.TaxiOut or FlightPhase.Pushback);
                links.Add(new(other is null ? "It is waiting for the taxiway to clear." : $"It is ready, but {other.Flight.Plan.Code} is on the taxiway behind it.", other?.Pos ?? at, 0, other?.Flight.Index ?? -1));
                if (other is not null) links.Add(new("There is one taxiway, so only one plane can pass each stand at a time.", other.Pos));
                break;
        }
        return links;
    }

    void AddLateStart(Flight f, List<Link> links)
    {
        double lateIn = f.OnStandAt < 0 ? 0 : (f.OnStandAt - f.ArrivalTime) / Tuning.SecondsPerGameMinute;
        if (lateIn > 8) links.Add(new($"It reached its stand {Min(lateIn)} after its arrival time, so everything started late.", Airfield.Stand(f.Plan.Stand)));
    }

    void WhyLateArrival(Flight f, List<Link> links)
    {
        if (f.Phase == FlightPhase.TaxiIn && !StandFree(f.Plan.Stand, f))
        {
            var before = Planes.Find(p => p.Flight != f && p.Flight.Plan.Stand == f.Plan.Stand && p.Flight.Phase is FlightPhase.AtStand or FlightPhase.Pushback or FlightPhase.TaxiIn)!.Flight;
            links.Add(new($"It has landed, but {before.Plan.Code} is still on stand {f.Plan.Stand + 1}.", Airfield.Stand(f.Plan.Stand), 0, before.Index));
            if (links.Count < 10) links.AddRange(Why(before).Skip(1));
        }
        else if (EmergencyNow && (f.Phase == FlightPhase.Expected || BurningNow(f)))
        {
            if (BurningNow(f)) links.Add(new("An engine caught fire as it landed.", FireAt));
            else links.Add(new(runwayUser is { } b && BurningNow(b.Flight) ? $"It is circling, because {b.Flight.Plan.Code} is on fire on the runway." : "It is circling, because the fire trucks are busy and it may not land without cover.", FireAt));
            WhyFire(links);
        }
        else if (f.Phase == FlightPhase.Expected)
        {
            links.Add(new($"It is circling, because {(runwayUser is null ? "the way off the runway is blocked" : runwayUser.Flight.Plan.Code + " is using the runway")}.", new Vector2(0, Airfield.RunwayY)));
            links.Add(new($"{S(LandingQueue, "plane")} waiting to land and {Planes.Count(p => p.AtHold)} to take off share one runway.", new Vector2(Airfield.WestLink, Airfield.HoldY)));
        }
        else links.Add(new("It landed late and is taxiing in.", Planes.Find(p => p.Flight == f)?.Pos));
    }

    void WhyVehicle(VehicleKind kind, Flight f, List<Link> links)
    {
        string name = VehicleName(kind);
        var mine = Vehicles.Find(v => v.Flight == f && v.Kind == kind);
        if (mine is not null)
        {
            links.Add(new(mine.Working ? $"A {name} is working on it now." : $"A {name} is on its way.", mine.Pos));
            if (f.OnStandAt >= 0 && (Time - f.OnStandAt) / Tuning.SecondsPerGameMinute is var here && here > 35 && kind != VehicleKind.Tug)
                links.Add(new($"It started late, because {S(Vehicles.Count(v => v.Kind == kind), name)} served {S(Planes.Count(p => p.Flight.Phase == FlightPhase.AtStand), "plane")} at once.", mine.Pos));
            else AddLateStart(f, links);
            return;
        }
        var all = Vehicles.Where(v => v.Kind == kind).ToList();
        if (all.Count == 0) { links.Add(new($"There are no {name}s. Buy one under Ground vehicles.")); return; }
        links.Add(new(all.Count == 1 ? $"The only {name} is busy." : $"All {all.Count} {name}s are busy.", all.FirstOrDefault()?.Pos));
        foreach (var v in all.Take(4)) links.Add(new($"{Cap(name)} {all.IndexOf(v) + 1}: {v.Describe()}.", v.Pos, 0, v.Flight?.Index ?? -1));
    }

    void WhyBags(Flight f, List<Link> links)
    {
        int left = f.BagsAccepted - f.BagsLoaded, belts = BagsOnBelts(f.Index), unsorted = BagsUnsorted(f.Index);
        int sorted = Math.Max(0, f.BagsSorted - f.BagsLoaded - f.BagsOnCarts);
        links.Add(new($"It is waiting for {S(left, "bag")}.", Airfield.Stand(f.Plan.Stand)));
        var roomObj = Layout.Objects.Find(o => o.Kind == Kind.SortRoom);
        if (roomObj is null) { links.Add(new("There is no sorting room.")); return; }
        if (belts + unsorted >= sorted + f.BagsOnCarts)
        {
            int inRoom = Sort(roomObj.Id).Unsorted.Count;
            if (inRoom >= Tuning.SortBuffer - 2)
            {
                links.Add(new($"{belts} are stuck on the belt, because the sorting room is full.", roomObj.Center, roomObj.Id));
                links.Add(new($"{S(roomObj.Workers, "sorter")} can handle {(int)(roomObj.Workers * 60 / Tuning.SorterTime * 5)} bags an hour, and {S(SharingBelt(), "flight")} share the room.", roomObj.Center, roomObj.Id));
            }
            else links.Add(new($"{belts} are on the belt and {unsorted} are waiting to be sorted.", roomObj.Center, roomObj.Id));
        }
        else if (f.BagsOnCarts > 0) links.Add(new($"{f.BagsOnCarts} are on a cart heading for the plane.", Vehicles.Find(v => v.Flight == f && v.Kind == VehicleKind.BagCart)?.Pos));
        else { links.Add(new($"{sorted} are sorted and waiting for a cart.", roomObj.Center, roomObj.Id)); WhyVehicle(VehicleKind.BagCart, f, links); }
    }

    int SharingBelt() => Flights.Count(g => g.BagsAccepted > g.BagsSorted);

    void WhyPassengers(Flight f, List<Link> links)
    {
        var where = Whereabouts(f);
        int missing = f.Expected - f.Missed - f.Boarded;
        links.Add(new($"The doors are held for {S(missing, "passenger")}.", Airfield.Stand(f.Plan.Stand)));
        if (where.Count > 0) links.Add(new(string.Join(", ", where.Take(3).Select(w => $"{w.count} {w.label}")) + ".", where[0].at, where[0].id));
        // They may be hurrying now but have lost the time earlier, in a line that was too long.
        var slowed = Enumerable.Range(0, Crowd.High).Where(i => Crowd.Mode[i] != Move.None && P[i].Departing && !P[i].GaveUp
            && P[i].Flight == f.Index && P[i].LongestLine > Tuning.QueueTargetMinutes).ToList();
        if (slowed.Count > 0)
        {
            var reason = slowed.GroupBy(i => P[i].LineReason).MaxBy(g => g.Count())!;
            var kind = reason.Key == MissReason.SecurityLine ? Kind.Security : Kind.CheckIn;
            var st = Stations.Values.Where(s => s.Obj.Kind == kind && s.Obj.Open).MaxBy(s => s.Waiting);
            links.Add(new($"{reason.Count()} of them had already waited up to {Min(reason.Max(i => P[i].LongestLine))} in the {(kind == Kind.Security ? "security" : "check-in")} line.", st?.Obj.Center, st?.Obj.Id ?? 0));
            return;
        }
        var sec = where.Find(w => w.label.Contains("security"));
        if (sec.count > 0) AddLineReason(Kind.Security, links);
        else if (where.Find(w => w.label.Contains("check-in")).count > 0) AddLineReason(Kind.CheckIn, links);
        else if (f.BoardingOpenedAt > 0 && f.BoardingOpenedAt / Tuning.SecondsPerGameMinute - (f.Plan.Departs - BoardingOpens(f)) is var lateBy && lateBy > 3)
        {
            links.Add(new($"Boarding opened {Min(lateBy)} late, because the cabin wasn't ready.", Airfield.Stand(f.Plan.Stand)));
            links.Add(new($"{f.Plan.Owner.Name} allows only {f.Plan.Turnaround} minutes from arriving to leaving."));
            AddLateStart(f, links);
        }
    }

    void AddLineReason(Kind kind, List<Link> links)
    {
        var st = Stations.Values.Where(s => s.Obj.Kind == kind).ToList();
        var open = st.Where(s => s.Obj.Open).ToList();
        if (open.Count == 0) return;
        int people = open.Sum(s => s.Line.Count);
        var busiest = open.MaxBy(s => s.Line.Count)!;
        string name = kind == Kind.Security ? "security lane" : "check-in desk";
        string closed = st.Count > open.Count ? $" {st.Count - open.Count} more {(st.Count - open.Count == 1 ? "is" : "are")} closed." : "";
        links.Add(new($"{people} people are in line for {S(open.Count, "open " + name)}, about {Min(WaitMinutes(busiest))} at the longest.{closed}", busiest.Obj.Center, busiest.Obj.Id));
        if (kind == Kind.CheckIn && open.Count(s => s.Blocked) is var b && b > 0)
            links.Add(new($"{S(b, "desk")} can't take bags, because the belt is full.", open.Find(s => s.Blocked)!.Obj.Center));
    }

    public float WaitMinutes(Station s)
    {
        float each = s.Obj.Kind switch
        {
            Kind.CheckIn => Tuning.CheckInTime + (Map.BeltFor(s.Obj) < 0 ? Tuning.HandCarriedBagTime : 0) + 1, Kind.Security => Tuning.SecurityTime,
            Kind.Food => Tuning.FoodTime / 2, Kind.Toilet => Tuning.ToiletTime / 8, _ => Tuning.GateScanTime / 2,
        };
        return s.Line.Count * each / Tuning.SecondsPerGameMinute;
    }

    /// <summary>Where a flight's passengers are, largest group first.</summary>
    public List<(string label, int count, Vector2? at, int id)> Whereabouts(Flight f)
    {
        var groups = new Dictionary<string, (int n, Vector2 at, int id)>();
        for (int i = 0; i < Crowd.High; i++)
        {
            if (Crowd.Mode[i] == Move.None || !P[i].Departing || P[i].GaveUp || P[i].Flight != f.Index) continue;
            var p = P[i];
            var kind = p.Station >= 0 && Stations.TryGetValue(p.Station, out var s) ? s.Obj.Kind : (Kind?)null;
            bool line = p.State is PState.InLine or PState.BeingServed;
            string label = (kind, line) switch
            {
                (Kind.CheckIn, true) => "in line for check-in", (Kind.CheckIn, _) => "walking to check-in",
                (Kind.Security, true) => "in line for security", (Kind.Security, _) => "walking to security",
                (Kind.Food, _) => "getting food", (Kind.Toilet, _) => "at the toilets",
                (Kind.Gate, true) => "in line at the gate", (Kind.Gate, _) => "walking to the gate",
                _ => p.State switch { PState.WalkingToPlane => "walking out to the plane", PState.Seated or PState.WaitingAtGate => "waiting near the gate", _ => "walking" },
            };
            var g = groups.GetValueOrDefault(label);
            groups[label] = (g.n + 1, g.n == 0 ? Crowd.Pos(i) : g.at, p.Station);
        }
        return [.. groups.Select(g => (g.Key, g.Value.n, (Vector2?)g.Value.at, g.Value.id)).OrderByDescending(g => g.n)];
    }

    /// <summary>A sentence or two about any object the player clicks.</summary>
    public List<string> Describe(PlacedObject o)
    {
        var list = new List<string>();
        if (!o.Open) list.Add("Closed.");
        if (Stations.TryGetValue(o.Id, out var s))
        {
            list.Add($"{s.Line.Count} in line, about {Min(WaitMinutes(s))} to the front. {s.Served} served today.");
            if (s.Line.Count > s.Slots.Length) list.Add($"The line has outgrown its space, which holds {s.Slots.Length}.");
            if (s.Blocked && s.PendingBags > 0) list.Add("Stopped: there is no room on the belt for the next bag.");
            if (o.Kind == Kind.CheckIn && Map.BeltFor(o) < 0) list.Add("No belt reaches a sorting room, so staff carry each bag by hand.");
        }
        switch (o.Kind)
        {
            case Kind.Gate:
                list.Add($"Serves stand {o.Stand + 1}.");
                if (Due.FirstOrDefault(f => f.Plan.Stand == o.Stand && f.Phase != FlightPhase.Gone) is { } next)
                    list.Add($"Next out: {next.Plan.Code} to {next.Plan.City} at {Planner.Clock(next.Plan.Departs)}.");
                break;
            case Kind.SortRoom:
                var r = Sort(o.Id);
                list.Add($"{r.Unsorted.Count} of {Tuning.SortBuffer} spaces full. {S(o.Workers, "sorter")}, up to {(int)(o.Workers * 60 / Tuning.SorterTime * 5)} bags an hour.");
                if (r.Unsorted.Count >= Tuning.SortBuffer) list.Add("Full, so the belt has stopped. Add a sorter.");
                break;
            case Kind.Claim:
                int wait = 0; for (int i = 0; i < Crowd.High; i++) if (Crowd.Mode[i] != Move.None && P[i].State == PState.AtClaim) wait++;
                list.Add($"{S(wait, "person", "people")} waiting for bags."); break;
            case Kind.Seats: list.Add($"{Enumerable.Range(0, 4).Count(k => SeatsTaken.Contains(o.Id * 4 + k))} of 4 taken."); break;
        }
        return list;
    }

    /// <summary>What is wrong right now, grouped by cause and worst first.</summary>
    public List<(float weight, string text, Vector2? at, int flight, int obj)> Alerts()
    {
        var list = new List<(float, string, Vector2?, int, int)>();
        if (EmergencyNow) list.Add((1000, FireHeadline(), FireAt, Emergency!.Flight, 0));
        if (Flights.Any(f => f.PushedAt < 0)) foreach (var i in Broken.DistinctBy(i => i.Text)) list.Add((900, i.Text, i.At, -1, 0));
        foreach (var g in Flights.Where(f => f.PushedAt < 0 && f.Blocker is not null && Minute > f.Plan.Departs + 1).GroupBy(f => f.Blocker!.Value))
        {
            var worst = g.MinBy(f => f.Plan.Departs)!;
            list.Add(((float)g.Sum(f => Minute - f.Plan.Departs), $"{string.Join(", ", g.Select(f => f.Plan.Code))} late: {CauseName(g.Key)}", Airfield.Stand(worst.Plan.Stand), worst.Index, 0));
        }
        foreach (var kind in new[] { Kind.CheckIn, Kind.Security, Kind.Toilet, Kind.Food })
        {
            var open = Stations.Values.Where(s => s.Obj.Kind == kind && s.Obj.Open && s.Line.Count > 0).ToList();
            if (open.Count == 0) continue;
            var worst = open.MaxBy(WaitMinutes)!;
            float w = WaitMinutes(worst);
            if (w > (kind is Kind.CheckIn or Kind.Security ? 10 : 6)) list.Add((w, $"{Cap(worst.Obj.Def.Name.ToLowerInvariant())} line: {Min(w)} wait", worst.Obj.Center, -1, worst.Obj.Id));
        }
        foreach (var o in Layout.Objects)
            if (o.Kind == Kind.SortRoom && Sort(o.Id).Unsorted.Count >= Tuning.SortBuffer) list.Add((14, "The bag sorting room is full and the belt has stopped", o.Center, -1, o.Id));
        if (Stranded() is { Count: > 0 } lost) list.Add((800, $"{S(lost.Count, "person", "people")} can't get out: no open exit lane leads from the secure area to the public area", Crowd.Pos(lost[0]), -1, 0));
        if (CarsWaiting > 4) list.Add((CarsWaiting, $"The curb is full: {CarsWaiting} cars waiting", new Vector2(50, 61), -1, 0));
        list.Sort((a, b) => b.Item1.CompareTo(a.Item1));
        return list;
    }

    /// <summary>People who want to leave but have no way to.</summary>
    List<int> Stranded()
    {
        var list = new List<int>();
        for (int i = 0; i < Crowd.High; i++)
            if (Crowd.Mode[i] == Move.Still && P[i].State == PState.Deciding && P[i].Type != PersonType.Cleaner && (!P[i].Departing || P[i].GaveUp) && !OnPublicSide(i)) list.Add(i);
        return list;
    }

    /// <summary>The person standing nearest to a place, or -1.</summary>
    public int PersonAt(Vector2 at, float within = 1.1f)
    {
        int best = -1;
        for (int i = 0; i < Crowd.High; i++)
            if (Crowd.Mode[i] != Move.None && !Crowd.Hidden[i] && Vector2.Distance(Crowd.Pos(i), at) is var d && d < within) { within = d; best = i; }
        return best;
    }

    /// <summary>Who someone is and what they are doing.</summary>
    public (string who, List<string> about, int flight) DescribePerson(int i)
    {
        ref var p = ref P[i]; var about = new List<string>();
        if (p.Type == PersonType.Cleaner) return ("Cleaner", ["On your staff, so not counted among the passengers. Walks round the area you drew and cleans the dirtiest spots."], -1);
        var f = Flights[p.Flight].Plan;
        string station = p.Station >= 0 && Map.Find(p.Station) is { } o ? o.Def.Name.ToLowerInvariant() : "";
        about.Add(p.State switch
        {
            PState.ToCheckIn or PState.ToSecurity => $"Walking to the {station}.", PState.InLine => $"In line at the {station} for {Min((Time - p.LineSince) / Tuning.SecondsPerGameMinute)}.",
            PState.BeingServed => $"Being served at the {station}.", PState.ToSeat => "Looking for a seat.", PState.Seated => "Sitting until boarding starts.",
            PState.ToGateArea => "Walking to the gate.", PState.WaitingAtGate => "Waiting by the gate.", PState.WalkingToPlane => "Walking out to the plane.", PState.LeavingPlane => "Coming in from the plane.",
            PState.ToClaim => "Walking to baggage claim.", PState.AtClaim => "Waiting for a bag.", PState.ToExitLane or PState.ThroughExit => "On the way out through the exit lane.", PState.ToCurb => "Leaving the airport.",
            _ => !OnPublicSide(i) && (!p.Departing || p.GaveUp) ? "Can't find a way out. No open exit lane leads to the public area." : p.Departing && !p.GaveUp && GateFor(f.Stand) is null ? "Has no gate to go to." : "Deciding where to go.",
        });
        if (p.GaveUp) about.Add($"Missed {f.Code} and is going home.");
        about.Add($"Mood {p.Mood:F0} of 100.");
        return (p.Departing ? $"Passenger to {f.City}, {f.Code} at {Planner.Clock(f.Departs)}" : $"Arrived on {f.Code}", about, p.Flight);
    }

    static string Cap(string s) => char.ToUpperInvariant(s[0]) + s[1..];
    public static string VehicleName(VehicleKind k) => k switch { VehicleKind.FuelTruck => "fuel truck", VehicleKind.BagCart => "bag cart", _ => "tug" };
    public static string CauseName(Cause c) => c switch
    {
        Cause.LateArrival => "the plane arrived late", Cause.Deplaning => "passengers still getting off", Cause.Unloading => "arriving bags not unloaded",
        Cause.Cleaning => "cabin not cleaned", Cause.Fuel => "waiting for fuel", Cause.Bags => "waiting for bags", Cause.Boarding => "boarding not finished",
        Cause.HeldForPassengers => "doors held for passengers", Cause.Tug => "waiting for a tug", Cause.Emergency => "fuel spill", _ => "taxiway blocked",
    };
    public static string MissName(MissReason r) => r switch
    {
        MissReason.CheckInLine => "stuck in the check-in line", MissReason.SecurityLine => "stuck in the security line",
        MissReason.ArrivedLate => "came too late to make it", MissReason.SlowWalk => "still walking to the gate",
        MissReason.InShopOrToilet => "in line for food or toilets", MissReason.GateLine => "still in line at the gate", _ => "found no way through",
    };

    /// <summary>The end-of-day report. Works at any moment, so it can also show progress.</summary>
    public Review MakeReview()
    {
        var r = Totals();
        foreach (Cause c in Enum.GetValues<Cause>())
        {
            var hit = Flights.Where(f => f.Delay[(int)c] >= 1 && !f.OnTime && f.PushedAt >= 0).ToList();
            if (hit.Count == 0) continue;
            float minutes = hit.Sum(f => f.Delay[(int)c]);
            var worst = hit.MaxBy(f => f.Delay[(int)c])!;
            r.Lines.Add(new($"{Cap(CauseName(c))}: {Min(minutes)} of delay across {S(hit.Count, "flight")}, worst {worst.Plan.Code}",
                minutes * Tuning.DelayCostPerMinute, Airfield.Stand(worst.Plan.Stand), worst.Index));
        }
        foreach (var g in Misses.GroupBy(m => m.reason))
        {
            int fault = g.Count(m => m.ourFault);
            var station = g.GroupBy(m => m.station).MaxBy(x => x.Count())!.Key;
            r.Lines.Add(new($"{S(g.Count(), "passenger")} missed a flight: {MissName(g.Key)}" + (fault == 0 ? ". Not the airport's fault" : ""),
                fault * Tuning.MissedFlightCost, Map.Find(station)?.Center, g.First().flight));
        }
        if (Emergency is { Stage: not FireStage.Coming } fire)
        {
            r.Lines.Add(new(FireReport(), fire.Cost, fire.At, fire.Flight));
        }
        if (r.Drivers > r.Spaces) r.Lines.Add(new($"The car park was full: {S(r.Drivers - r.Spaces, "driver")} parked elsewhere", (r.Drivers - r.Spaces) * Tuning.ParkingFee, new Vector2(Layout.W / 2f, 90)));
        if (r.BagsLost > 0) r.Lines.Add(new($"{S(r.BagsLost, "bag")} left behind", r.BagCosts, Layout.Objects.Find(o => o.Kind == Kind.SortRoom)?.Center));
        r.Lines = [.. r.Lines.OrderByDescending(l => l.Cost)];
        return r;
    }

    /// <summary>Money and counts so far. Each part is settled the moment it happens: a flight's fees when it leaves its stand.</summary>
    public Review Totals()
    {
        var r = new Review
        {
            Flights = Flights.Count(f => !f.Dropped), OnTime = Flights.Count(f => f.OnTime), Passengers = arrivals.Count,
            Boarded = Flights.Sum(f => f.Boarded), Missed = TotalMissed, MissedOurFault = MissedOurFault,
            BagsLost = Flights.Sum(f => f.BagsLost), Food = FoodIncome, MoodAverage = MoodCount == 0 ? 0 : MoodSum / MoodCount,
        };
        r.Fees = Flights.Where(f => f.PushedAt >= 0).Sum(f => f.Boarded * f.Plan.Fee);
        r.Landing = Flights.Where(f => f.LandedAt >= 0).Sum(f => f.Plan.Type.LandingFee);
        r.Fuel = Flights.Where(f => f.Fueled).Sum(f => f.Plan.Type.FuelProfit);
        r.Drivers = (int)(arrivals.Count(a => a.time <= Time) * Tuning.DriversShare); r.Spaces = Layout.CarParks * Tuning.CarParkSpaces;
        r.Parking = Math.Min(r.Drivers, r.Spaces) * Tuning.ParkingFee;
        r.Wages = (float)wages;
        r.DelayCosts = (float)Flights.Sum(f => Math.Max(0, f.MinutesLate - Tuning.OnTimeGraceMinutes)) * Tuning.DelayCostPerMinute;
        r.MissedCosts = MissedOurFault * Tuning.MissedFlightCost;
        r.BagCosts = r.BagsLost * Tuning.LostBagCost;
        if (Emergency is { Stage: not FireStage.Coming } fire) r.EmergencyCosts = fire.Cost;
        return r;
    }
}
