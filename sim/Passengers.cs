using System.Numerics;

namespace AirportSim;

public enum PState : byte
{
    None, ToCheckIn, ToSecurity, InLine, BeingServed, Deciding, ToSeat, Seated, ToGateArea, WaitingAtGate,
    WalkingToPlane, LeavingPlane, ToClaim, AtClaim, ToExitLane, ThroughExit, ToCurb, Cleaning,
}

public enum PersonType : byte { Business, Family, Leisure, Arriving, Cleaner }

public struct Passenger
{
    public PState State;
    public PersonType Type;
    public short Flight;        // index, or -1
    public int Station;         // station being used or headed for
    public int Seat;
    public float Mood, Hunger, Toilet, Money;
    public float Timer, LineSince, LongestLine;
    public bool HasBag, Screened, Departing, GaveUp;
    public byte Leg;            // how far along the walk between gate and plane
    public int BagNumber;       // arrivals: leaves when this many bags are out
    public MissReason LineReason;
}

/// <summary>Anything people line up for.</summary>
public sealed class Station
{
    public required PlacedObject Obj;
    public required FlowField Route;        // the way here
    public required Vector2[] Slots;
    public readonly List<int> Line = [];
    public required float[] Busy;           // seconds left for each position
    public required int[] Serving;          // person at each position, or -1
    public int Inbound;                     // people walking here
    public int Served;
    public bool Blocked;                    // a bag is waiting for room on the belt
    public int PendingBags; public int PendingFlight;
    public float LastWait;                  // game minutes the last person waited
    public int Waiting => Line.Count + Inbound;
}

public sealed partial class Simulation
{
    public readonly Passenger[] P;
    public readonly Dictionary<int, Station> Stations = [];
    public readonly HashSet<int> SeatsTaken = [];   // object id * 4 + seat
    readonly List<(float time, int flight)> arrivals = [];
    int nextArrival;
    public int PeopleInside { get; private set; }
    public int TotalMissed, MissedOurFault;
    public float FoodIncome, MoodSum; public int MoodCount;
    public readonly Dictionary<MissReason, int> MissCount = [];
    public readonly List<(MissReason reason, int station, int flight, bool ourFault)> Misses = [];

    // ---- Curb: people arrive in cars, which need a free space ----
    public sealed class Car { public int Slot; public float X, Timer; public int People, Flight, Style; public byte Stage; }
    public readonly List<Car> Cars = [];
    public const int CurbSlots = 20;
    public readonly bool[] CurbTaken = new bool[CurbSlots];
    public int CarsWaiting { get; private set; }
    readonly Queue<(int flight, int people)> waitingCars = new();
    public static float CurbSlotX(int s) => 10 + s * 5.6f;
    int leftInCar;

    void SetUpPassengers()
    {
        foreach (var f in Flights) ExpectPassengers(f);
        SortArrivals();
    }

    /// <summary>Decides who comes for a flight and when.</summary>
    void ExpectPassengers(Flight f)
    {
        int n = (int)MathF.Round(f.Plan.Seats * (f.Plan.Owner.Full ? Range(0.98f, 1f) : f.Plan.Private ? Range(0.4f, 0.95f) : Range(0.9f, 1f)));
        f.Expected = n = Math.Max(1, n);
        f.ArrivalsAboard = (int)MathF.Round(f.Plan.Seats * (f.Plan.Private ? Range(0.3f, 0.9f) : Range(0.85f, 1f)));
        for (int i = 0; i < n; i++)
        {
            // Most people come about an hour and a half early, few at either end.
            float t = (float)(Rng.NextDouble() + Rng.NextDouble()) / 2f;
            float before = f.Plan.Private ? Tuning.LatestPrivate + t * (Tuning.EarliestPrivate - Tuning.LatestPrivate)
                : Tuning.LatestArrival + t * (Tuning.EarliestArrival - Tuning.LatestArrival);
            arrivals.Add((Math.Max((float)Time, f.DepartureTime - before * Tuning.SecondsPerGameMinute), f.Index));
        }
    }

    /// <summary>Puts everyone still to come in order.</summary>
    void SortArrivals() => arrivals.Sort(nextArrival, arrivals.Count - nextArrival, Comparer<(float time, int flight)>.Create((a, b) => a.time != b.time ? a.time.CompareTo(b.time) : a.flight.CompareTo(b.flight)));

    void StepArrivingCars()
    {
        while (nextArrival < arrivals.Count && arrivals[nextArrival].time <= Time)
        {
            if (leftInCar == 0) leftInCar = 1 + Rng.Next(4);
            int flight = arrivals[nextArrival++].flight, people = 1;
            while (--leftInCar > 0 && nextArrival < arrivals.Count && arrivals[nextArrival].flight == flight
                && arrivals[nextArrival].time < Time + 20) { nextArrival++; people++; }
            leftInCar = 0;
            waitingCars.Enqueue((flight, people));
        }
        for (int s = 0; s < CurbSlots && waitingCars.Count > 0; s++)
        {
            if (CurbTaken[s]) continue;
            var (flight, people) = waitingCars.Dequeue();
            CurbTaken[s] = true;
            Cars.Add(new Car { Slot = s, X = -60, Flight = flight, People = people, Style = Rng.Next(6) });
        }
        CarsWaiting = waitingCars.Count;
        for (int i = Cars.Count - 1; i >= 0; i--)
        {
            var c = Cars[i];
            float goal = c.Stage == 0 ? CurbSlotX(c.Slot) : 230;
            if (c.Stage is 0 or 2)
            {
                float v = c.Stage == 0 ? Math.Clamp((goal - c.X) * 1.2f, 1.5f, 17f) : Math.Clamp((c.X - CurbSlotX(c.Slot)) * 0.8f + 1.5f, 1.5f, 13f);
                c.X = MathF.Min(goal, c.X + v * Tuning.Tick);
                if (c.X >= goal) { if (c.Stage == 2) { Cars.RemoveAt(i); continue; } c.Stage = 1; c.Timer = 1.2f; }
                continue;
            }
            c.Timer -= Tuning.Tick;
            if (c.Timer > 0) continue;
            if (c.People > 0) { SpawnDeparting(c.Flight, new(c.X + Range(-1, 1), 60.3f)); c.People--; c.Timer = 1.1f; }
            else { c.Stage = 2; CurbTaken[c.Slot] = false; }
        }
    }

    void SpawnDeparting(int flight, Vector2 at)
    {
        int i = Crowd.Add(at, Tuning.WalkSpeed + Range(-1, 1) * Tuning.WalkSpeedSpread);
        if (i < 0) return;
        PeopleInside++;
        double r = Rng.NextDouble();
        ref var p = ref P[i];
        p = new Passenger
        {
            Type = r < 0.3 ? PersonType.Business : r < 0.55 ? PersonType.Family : PersonType.Leisure,
            Flight = (short)flight, Station = -1, Seat = -1, Mood = 75, Departing = true,
            Hunger = Range(0, 0.75f), Toilet = Range(0, 0.7f),
        };
        if (p.Type == PersonType.Family) Crowd.Speed[i] *= 0.85f;
        if (p.Type == PersonType.Business) Crowd.Speed[i] *= 1.1f;
        p.HasBag = Rng.NextDouble() < (p.Type switch { PersonType.Business => 0.3, PersonType.Family => 0.9, _ => 0.65 });
        if (Flights[flight].Plan.Private) p.HasBag = false;     // small bags stay with their owners
        Redecide(i);
    }

    // ---- Which gates are behind security ----

    readonly HashSet<int> openStands = [];
    /// <summary>Private passengers walk straight to a gate that the public can reach. Everyone else is screened first.</summary>
    bool WalksUp(Flight f) => f.Plan.Private && openStands.Contains(f.Plan.Stand);
    bool OnPublicSide(int i) => !float.IsPositiveInfinity(DistanceFrom(Map.Nav.TileOf(Crowd.X[i], Crowd.Y[i]), Map.Field(SiteMap.CurbGoal)));

    // ---- The walk between a gate and its plane ----

    readonly Dictionary<(int gate, int stand), Vector2[]> walks = [];
    /// <summary>Turning points outdoors, from the gate to beside the plane's door. Gates on the north side go straight there.</summary>
    Vector2[] WalkOut(PlacedObject gate, int stand)
    {
        if (gate.Rot == 0 && gate.Y == 0) return [];
        if (walks.TryGetValue((gate.Id, stand), out var known)) return known;
        return walks[(gate.Id, stand)] = Outdoors.Way(Layout, gate, stand);
    }

    void WalkToPlane(int i)
    {
        ref var p = ref P[i]; var f = Flights[p.Flight];
        var way = Map.Find(p.Station) is { } gate ? WalkOut(gate, f.Plan.Stand) : [];
        Crowd.Script(i, p.Leg < way.Length ? way[p.Leg] : Airfield.PlaneDoor(f.Plan) + new Vector2(4.5f, 0));
        if (p.Leg++ >= way.Length) p.Leg = byte.MaxValue;
    }

    void WalkFromPlane(int i)
    {
        ref var p = ref P[i]; var f = Flights[p.Flight]; var gate = GateFor(f.Plan.Stand);
        var way = gate is null ? [] : WalkOut(gate, f.Plan.Stand);
        if (p.Leg < way.Length) { Crowd.Script(i, way[way.Length - 1 - p.Leg]); p.Leg++; return; }
        float gx = Layout.StandX(f.Plan.Stand);
        Crowd.Script(i, gate?.ToWorld(4.5f, -1.5f) ?? new(gx, -1.5f), gate?.ToWorld(4.5f, 2.5f) ?? new(gx, 2.5f));
        p.Leg = byte.MaxValue;
    }

    // ---- Stations ----

    // Looked up thousands of times a second in a busy airport, so worked out once for each layout.
    readonly List<Station>[] stationsOf = [.. Enum.GetValues<Kind>().Select(_ => new List<Station>())];
    readonly Dictionary<int, int[]> benches = [];

    void BuildStations()
    {
        var old = new Dictionary<int, Station>(Stations);
        Stations.Clear();
        foreach (var list in stationsOf) list.Clear();
        benches.Clear(); walks.Clear(); openStands.Clear();
        foreach (var o in Layout.Objects) if (o.Kind == Kind.Gate && o.Open && Map.GateZone(o) is Zone.Landside or Zone.Leak) openStands.Add(o.Stand);
        foreach (var o in Layout.Objects)
        {
            if (o.Def.QueueWidth == 0) continue;
            var st = new Station
            {
                Obj = o, Route = Map.Field(o.Id), Slots = Map.QueueSlots[o.Id], Busy = new float[o.Def.MaxServers],
                Serving = Enumerable.Repeat(-1, o.Def.MaxServers).ToArray(),
            };
            if (old.TryGetValue(o.Id, out var was) && was.Obj.X == o.X && was.Obj.Y == o.Y && was.Obj.Rot == o.Rot)
            {
                st.Line.AddRange(was.Line); st.Inbound = was.Inbound; st.Served = was.Served;
                Array.Copy(was.Busy, st.Busy, st.Busy.Length); Array.Copy(was.Serving, st.Serving, st.Serving.Length);
                st.PendingBags = was.PendingBags; st.PendingFlight = was.PendingFlight; st.LastWait = was.LastWait;
            }
            Stations[o.Id] = st;
            stationsOf[(int)o.Kind].Add(st);
        }
    }

    Vector2 ServeSpot(Station s, int k)
    {
        var o = s.Obj;
        return o.Kind switch
        {
            Kind.CheckIn => o.ToWorld(1f, 2.45f),
            Kind.Security => o.ToWorld(1.5f, 5.3f),
            Kind.Toilet => o.ToWorld(3f, 3.2f),
            Kind.Food => o.ToWorld(1f + k * 2f, 3.45f),
            _ => o.ToWorld(0.9f + k * 1.4f, 2.4f),
        };
    }

    void StepStations()
    {
        foreach (var s in Stations.Values)
        {
            int servers = s.Busy.Length;
            for (int k = 0; k < servers; k++)
            {
                if (s.Busy[k] > 0) { s.Busy[k] -= Tuning.Tick; if (s.Busy[k] <= 0) FinishService(s, k); }
            }
            if (s.PendingBags > 0) TryDropBag(s);
            if (!s.Obj.Open || s.Line.Count == 0 || s.PendingBags > 0) continue;
            if (s.Obj.Kind == Kind.Gate && !GateIsBoarding(s.Obj.Stand)) continue;
            for (int k = 0; k < servers && s.Line.Count > 0; k++)
            {
                if (s.Busy[k] > 0 || s.Serving[k] >= 0) continue;
                int i = s.Line[0];
                if (Vector2.DistanceSquared(Crowd.Pos(i), s.Slots[0]) > 2.2f) break;
                s.Line.RemoveAt(0);
                StartService(s, k, i);
                MoveLineUp(s);
            }
        }
    }

    void StartService(Station s, int k, int i)
    {
        ref var p = ref P[i];
        p.State = PState.BeingServed;
        float waited = (float)(Time - p.LineSince) / Tuning.SecondsPerGameMinute;
        s.LastWait = waited;
        if (p.Departing && s.Obj.Kind is Kind.CheckIn or Kind.Security && waited > p.LongestLine)
        {
            p.LongestLine = waited;
            p.LineReason = s.Obj.Kind == Kind.Security ? MissReason.SecurityLine : MissReason.CheckInLine;
        }
        Crowd.GoTo(i, ServeSpot(s, k));
        s.Serving[k] = i;
        s.Busy[k] = s.Obj.Kind switch
        {
            Kind.CheckIn => Tuning.CheckInTime * Range(0.7f, 1.3f) + (Map.BeltFor(s.Obj) < 0 ? Tuning.HandCarriedBagTime : 0),
            Kind.Security => Tuning.SecurityTime * Range(0.8f, 1.2f),
            Kind.Toilet => Tuning.ToiletTime * Range(0.7f, 1.4f),
            Kind.Food => Tuning.FoodTime * Range(0.8f, 1.3f),
            _ => Tuning.GateScanTime * Range(0.8f, 1.2f),
        };
        if (s.Obj.Kind == Kind.Security)
        {   // walks through the scanner while the next person steps up
            s.Serving[k] = -1;
            Crowd.Speed[i] = MathF.Max(Crowd.Speed[i], 1.4f);
            Crowd.Script(i, s.Obj.ToWorld(1.5f, 2.5f), s.Obj.ToWorld(1.5f, -0.5f));
        }
        if (s.Obj.Kind == Kind.Toilet) Crowd.Script(i, s.Obj.ToWorld(3f, 3.2f));
    }

    void FinishService(Station s, int k)
    {
        int i = s.Serving[k];
        s.Served++;
        s.Serving[k] = -1;
        if (i < 0) return;
        ref var p = ref P[i];
        switch (s.Obj.Kind)
        {
            case Kind.CheckIn:
                p.HasBag = false;
                AcceptBag(s, p.Flight);
                ChooseLandside(i);
                break;
            case Kind.Toilet:
                Crowd.Hidden[i] = false;
                p.Toilet = 0; p.Mood = MathF.Min(100, p.Mood + 4);
                Crowd.Script(i, s.Obj.ToWorld(3f + Range(-0.5f, 0.5f), 4.6f));
                Next(i);
                break;
            case Kind.Food:
                p.Hunger = 0;
                float spend = Tuning.FoodSale * (0.6f + p.Mood / 125f) * (p.Type == PersonType.Business ? 1.3f : 1f);
                FoodIncome += spend; p.Money += spend; p.Mood = MathF.Min(100, p.Mood + 8);
                Next(i);
                break;
            case Kind.Gate:
                p.State = PState.WalkingToPlane;
                Crowd.Speed[i] = MathF.Max(Crowd.Speed[i], 2.1f); p.Leg = 0;
                Crowd.Script(i, s.Obj.ToWorld(1.5f + k, -1.5f));
                break;
        }
        void Next(int who) { P[who].State = PState.Deciding; P[who].Timer = 0; P[who].Station = -1; }
    }

    bool IsScripted(int i) => Crowd.Mode[i] == Move.Scripted;

    void MoveLineUp(Station s)
    {
        for (int n = 0; n < s.Line.Count; n++)
        {
            int i = s.Line[n];
            // People beyond the end of the marked line crowd round its tail.
            Vector2 at = n < s.Slots.Length ? s.Slots[n] : s.Slots[^1] + new Vector2((i % 7 - 3) * 0.4f, (i % 5 - 2) * 0.4f);
            if (Crowd.Mode[i] != Move.Point || Crowd.Target[i] != at) Crowd.GoTo(i, at);
        }
    }

    void HeadFor(int i, Station s)
    {
        ref var p = ref P[i];
        LeaveStation(i);
        p.Station = s.Obj.Id;
        s.Inbound++;
        p.State = s.Obj.Kind == Kind.Security ? PState.ToSecurity : PState.ToCheckIn;
        Crowd.Follow(i, s.Route);
    }

    /// <summary>Takes someone out of whatever line or walk they are in.</summary>
    void LeaveStation(int i)
    {
        ref var p = ref P[i];
        if (p.Seat >= 0) { SeatsTaken.Remove(p.Seat); p.Seat = -1; }
        if (p.Station < 0) return;
        if (Stations.TryGetValue(p.Station, out var s))
        {
            if (p.State == PState.InLine) { s.Line.Remove(i); MoveLineUp(s); }
            else if (p.State is PState.ToCheckIn or PState.ToSecurity) s.Inbound--;
            for (int k = 0; k < s.Serving.Length; k++) if (s.Serving[k] == i) { s.Serving[k] = -1; s.Busy[k] = 0; }
        }
        p.Station = -1;
    }

    /// <summary>The open station with the shortest wait and walk that this person can reach.</summary>
    Station? Best(Kind kind, int i, float maxMinutes = float.MaxValue)
    {
        int tile = Map.Nav.TileOf(Crowd.X[i], Crowd.Y[i]);
        Station? best = null; float cost = float.MaxValue;
        foreach (var s in stationsOf[(int)kind])
        {
            if (!s.Obj.Open) continue;
            float d = DistanceFrom(tile, s.Route);
            if (float.IsPositiveInfinity(d)) continue;
            float each = kind switch { Kind.CheckIn => Tuning.CheckInTime, Kind.Security => Tuning.SecurityTime,
                Kind.Food => Tuning.FoodTime / 2, Kind.Toilet => Tuning.ToiletTime / 8, _ => 1 };
            float t = d / Tuning.WalkSpeed + s.Waiting * each;
            if (t < cost) { cost = t; best = s; }
        }
        return cost / Tuning.SecondsPerGameMinute <= maxMinutes ? best : null;
    }

    float DistanceFrom(int tile, FlowField f)
    {
        if (f.DistFrom(tile) is var here && !float.IsPositiveInfinity(here)) return here;
        // Standing against a counter or in a doorway: look at the tiles around.
        int x = tile % Layout.W, y = tile / Layout.W; float best = float.PositiveInfinity;
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (Map.Nav.CanWalk(x + dx, y + dy)) best = MathF.Min(best, f.DistFrom(Layout.At(x + dx, y + dy)));
        return best;
    }

    void ChooseLandside(int i)
    {
        ref var p = ref P[i];
        LeaveStation(i);
        if (p.HasBag && Best(Kind.CheckIn, i) is { } desk) { HeadFor(i, desk); return; }
        if (Best(Kind.Security, i) is { } lane) { HeadFor(i, lane); return; }
        p.State = PState.Deciding; p.Timer = 2; Crowd.Stop(i);
    }

    float MinutesLeft(in Passenger p) => (float)(Flights[p.Flight].Plan.Departs - Minute);

    PlacedObject? GateFor(int stand)
    {
        foreach (var s in stationsOf[(int)Kind.Gate]) if (s.Obj.Open && s.Obj.Stand == stand) return s.Obj;
        return null;
    }
    bool GateIsBoarding(int stand)
    {
        foreach (var f in Flights) if (f.Plan.Stand == stand && f.BoardingOpen && !f.DoorsClosed && !OnFire(f)) return true;
        return false;
    }

    /// <summary>What a screened passenger does next: toilet, food, a seat, or the gate.</summary>
    void ChooseAirside(int i)
    {
        ref var p = ref P[i];
        LeaveStation(i);
        var f = Flights[p.Flight];
        if (f.DoorsClosed) { MissFlight(i); return; }
        var gate = GateFor(f.Plan.Stand);
        if (gate is null) { p.State = PState.Deciding; p.Timer = 3; Crowd.Stop(i); return; }
        int tile = Map.Nav.TileOf(Crowd.X[i], Crowd.Y[i]);
        float toGate = DistanceFrom(tile, Map.Field(gate.Id)) / Tuning.WalkSpeed / Tuning.SecondsPerGameMinute;
        if (float.IsPositiveInfinity(toGate))
        {   // the gate is on the other side of security, perhaps because a wall went up or this is a later flight
            if (!WalksUp(f) && OnPublicSide(i)) { p.Screened = false; ChooseLandside(i); }
            else if (WalksUp(f) && !OnPublicSide(i)) ChooseExit(i);
            else { p.State = PState.Deciding; p.Timer = 3; Crowd.Stop(i); }
            return;
        }
        float spare = MinutesLeft(p) - Tuning.DoorsCloseMinutes - 12 - toGate;
        bool boarding = f.BoardingOpen;
        Crowd.Hurry[i] = spare < 0;
        if (boarding && spare < 14) { HeadFor(i, Stations[gate.Id]); return; }
        if (p.Toilet > 0.55f && Best(Kind.Toilet, i, spare) is { } wc) { HeadFor(i, wc); return; }
        if (p.Hunger > 0.45f && Best(Kind.Food, i, spare - 3) is { } food) { HeadFor(i, food); return; }
        if (boarding) { HeadFor(i, Stations[gate.Id]); return; }
        if (FindSeat(gate, tile) is { } seat)
        {
            p.Seat = seat; SeatsTaken.Add(seat);
            p.State = PState.ToSeat;
            Crowd.Follow(i, Map.Field(seat / 4));
            return;
        }
        p.State = PState.ToGateArea;
        p.Timer = Range(5, 15);     // how near the gate this person likes to stand
        Crowd.Follow(i, Map.Field(gate.Id));
    }

    /// <summary>The nearest bench to the gate that has a free seat and can be reached from here.</summary>
    int? FindSeat(PlacedObject gate, int from)
    {
        if (!benches.TryGetValue(gate.Id, out var near)) benches[gate.Id] = near = BenchesNear(gate);
        foreach (int bench in near)
            for (int k = 0; k < 4; k++)
                if (!SeatsTaken.Contains(bench * 4 + k))
                {
                    if (float.IsPositiveInfinity(DistanceFrom(from, Map.Field(bench)))) break;
                    return bench * 4 + k;
                }
        return null;
    }

    /// <summary>Benches within sight of a gate, nearest first. Benches equally far away keep the order they were built in.</summary>
    int[] BenchesNear(PlacedObject gate)
    {
        var way = Map.Field(gate.Id);
        return [.. Layout.Objects.Where(o => o.Kind == Kind.Seats && Map.Goals[o.Id].Length > 0)
            .Select(o => (o.Id, away: way.DistFrom(Map.Goals[o.Id][0]))).Where(b => b.away < 26).OrderBy(b => b.away).Select(b => b.Id)];
    }

    void StepPassengers()
    {
        for (int i = 0; i < Crowd.High; i++)
        {
            if (Crowd.Mode[i] == Move.None) continue;
            ref var p = ref P[i];
            bool arrived = Crowd.Arrived[i];
            switch (p.State)
            {
                case PState.ToCheckIn or PState.ToSecurity:
                    if (!Stations.TryGetValue(p.Station, out var s) || !s.Obj.Open) { p.Timer = 0; Redecide(i); break; }
                    if (arrived || NearTail(i, s)) { JoinLine(i, s); break; }
                    // Look again on the way: a shorter line may have opened up.
                    if ((Ticks + i) % 60 == 0 && s.Obj.Kind is Kind.CheckIn or Kind.Security && Best(s.Obj.Kind, i) is { } b
                        && b != s && b.Waiting + 4 < s.Waiting) HeadFor(i, b);
                    break;
                case PState.InLine:
                    if ((Ticks + i) % 40 != 0) break;
                    var line = Stations[p.Station];
                    if (!line.Obj.Open) { Redecide(i); break; }
                    // Leave the food or toilet line when the flight is boarding and time is short.
                    if (line.Obj.Kind is Kind.Food or Kind.Toilet && p.Departing && MinutesLeft(p) < Tuning.DoorsCloseMinutes + 14) { ChooseAirside(i); break; }
                    if (line.Obj.Kind is Kind.CheckIn or Kind.Security && Best(line.Obj.Kind, i) is { } other
                        && other != line && other.Waiting + 8 < line.Line.IndexOf(i)) HeadFor(i, other);
                    break;
                case PState.BeingServed:
                    if (!arrived) break;
                    if (Stations.TryGetValue(p.Station, out var at))
                    {
                        if (at.Obj.Kind == Kind.Toilet) Crowd.Hidden[i] = true;
                        if (at.Obj.Kind == Kind.Security) { p.Screened = true; p.Station = -1; p.State = PState.Deciding; p.Timer = 0; Crowd.Stop(i); }
                    }
                    break;
                case PState.Deciding:
                    if (IsScripted(i) && !arrived) break;
                    p.Timer -= Tuning.Tick;
                    if (p.Timer <= 0) Redecide(i);
                    break;
                case PState.ToSeat:
                    if (!arrived) break;
                    if (Map.Find(p.Seat / 4) is not { } bench) { Redecide(i); break; }
                    p.State = PState.Seated;
                    Crowd.Script(i, bench.ToWorld(p.Seat % 4 + 0.5f, 0.5f));
                    p.Timer = Range(1, 4);
                    break;
                case PState.Seated:
                    if (arrived && Crowd.Mode[i] == Move.Scripted)
                    {
                        Crowd.Stop(i);
                        if (Map.Find(p.Seat / 4) is { } b2) { var d = b2.ToWorld(2, 5) - b2.ToWorld(2, 0); Crowd.FaceX[i] = d.X / 5; Crowd.FaceY[i] = d.Y / 5; }
                    }
                    WaitAirside(i, ref p);
                    break;
                case PState.ToGateArea:
                    var fld = Crowd.Field[i];
                    if (arrived || fld is not null && fld.DistFrom(Map.Nav.TileOf(Crowd.X[i], Crowd.Y[i])) < p.Timer)
                    { p.State = PState.WaitingAtGate; p.Timer = Range(1, 4); Crowd.GoTo(i, Crowd.Pos(i)); }
                    break;
                case PState.WaitingAtGate: WaitAirside(i, ref p); break;
                case PState.WalkingToPlane:
                    if (!arrived) break;
                    if (p.Leg < byte.MaxValue) { WalkToPlane(i); break; }
                    Flights[p.Flight].Boarded++;
                    CountMood(p); Leave(i);
                    break;
                case PState.LeavingPlane:
                    if (!arrived) break;
                    if (p.Leg < byte.MaxValue) WalkFromPlane(i); else ChooseExit(i);
                    break;
                case PState.ToExitLane:
                    if (!arrived) break;
                    if (Map.Find(p.Station) is not { } lane) { ChooseExit(i); break; }
                    p.State = PState.ThroughExit;
                    Crowd.Script(i, lane.ToWorld(0.5f + i % 2, 0.5f), lane.ToWorld(0.5f + i % 2, 3.5f));
                    break;
                case PState.ThroughExit:
                    if (!arrived) break;
                    p.Screened = false; p.Station = -1;
                    if (p.Departing && !p.GaveUp) Redecide(i); else GoToClaimOrCurb(i);
                    break;
                case PState.ToClaim:
                    if (arrived || Crowd.Field[i] is { } cf && cf.DistFrom(Map.Nav.TileOf(Crowd.X[i], Crowd.Y[i])) < 1 + i % 4)
                    { p.State = PState.AtClaim; Crowd.GoTo(i, Crowd.Pos(i)); }
                    break;
                case PState.AtClaim:
                    if (Flights[p.Flight].ArrivalBagsOnCarousel >= p.BagNumber || Map.Find(Flights[p.Flight].ClaimId) is null)
                    { p.HasBag = false; GoToCurb(i); }
                    break;
                case PState.ToCurb:
                    if (arrived) { CountMood(p); Leave(i); }
                    break;
                case PState.Cleaning: StepCleaner(i, ref p); break;
            }
        }
    }

    bool NearTail(int i, Station s)
    {
        int n = Math.Min(s.Line.Count, s.Slots.Length - 1);
        return Vector2.DistanceSquared(Crowd.Pos(i), s.Slots[n]) < 2.5f;
    }

    void JoinLine(int i, Station s)
    {
        ref var p = ref P[i];
        s.Inbound--;
        s.Line.Add(i);
        p.State = PState.InLine;
        p.LineSince = (float)Time;
        MoveLineUp(s);
    }

    void WaitAirside(int i, ref Passenger p)
    {
        p.Timer -= Tuning.Tick;
        if (p.Timer > 0) return;
        p.Timer = Range(2, 4);
        var f = Flights[p.Flight];
        if (f.DoorsClosed) { MissFlight(i); return; }
        bool restless = p.State == PState.WaitingAtGate && GateFor(f.Plan.Stand) is { } g && FindSeat(g, Map.Nav.TileOf(Crowd.X[i], Crowd.Y[i])) is not null;
        float spare = MinutesLeft(p) - Tuning.DoorsCloseMinutes - 12;
        if (f.BoardingOpen)
        {   // Come up in groups instead of all at once.
            var gate = GateFor(f.Plan.Stand);
            if (gate is not null && (Stations[gate.Id].Waiting < 26 || spare < 0)) { HeadFor(i, Stations[gate.Id]); return; }
        }
        else if (restless || p.Toilet > 0.55f && spare > 6 && Best(Kind.Toilet, i, spare) is not null
            || p.Hunger > 0.45f && spare > 9 && Best(Kind.Food, i, spare - 3) is not null) ChooseAirside(i);
    }

    void Redecide(int i)
    {
        ref var p = ref P[i];
        if (p.Type == PersonType.Cleaner) return;
        if (!p.Departing || p.GaveUp) { if (p.Screened) ChooseExit(i); else GoToCurb(i); return; }
        if (!p.Screened && WalksUp(Flights[p.Flight])) p.Screened = true;
        if (Flights[p.Flight].DoorsClosed) MissFlight(i);
        else if (p.Screened) ChooseAirside(i);
        else ChooseLandside(i);
    }

    void ChooseExit(int i)
    {
        ref var p = ref P[i];
        LeaveStation(i);
        if (OnPublicSide(i)) { p.Screened = false; if (p.Departing && !p.GaveUp) Redecide(i); else GoToClaimOrCurb(i); return; }
        p.Screened = true;
        int tile = Map.Nav.TileOf(Crowd.X[i], Crowd.Y[i]);
        PlacedObject? best = null; float d = float.PositiveInfinity;
        foreach (var o in Layout.Objects)
        {
            if (o.Kind != Kind.ExitLane || !o.Open) continue;
            float od = DistanceFrom(tile, Map.Field(o.Id));
            if (od < d) { d = od; best = o; }
        }
        if (best is null) { p.State = PState.Deciding; p.Timer = 2; Crowd.Stop(i); return; }
        p.State = PState.ToExitLane; p.Station = best.Id;
        Crowd.Follow(i, Map.Field(best.Id));
    }

    void GoToClaimOrCurb(int i)
    {
        ref var p = ref P[i];
        if (p.HasBag && !p.Departing && Map.Find(Flights[p.Flight].ClaimId) is { } claim && Map.Goals[claim.Id].Length > 0)
        { p.State = PState.ToClaim; Crowd.Follow(i, Map.Field(claim.Id)); }
        else GoToCurb(i);
    }

    void GoToCurb(int i)
    {
        P[i].State = PState.ToCurb;
        Crowd.Follow(i, Map.Field(SiteMap.CurbGoal));
    }

    void Leave(int i)
    {
        LeaveStation(i);
        P[i].State = PState.None;
        Crowd.Remove(i);
        PeopleInside--;
    }

    void CountMood(in Passenger p) { if (p.Departing) { MoodSum += p.Mood; MoodCount++; } }

    // ---- Missing a flight ----

    /// <summary>Called for everyone still in the building when their plane's doors close.</summary>
    void MissFlight(int i)
    {
        ref var p = ref P[i];
        if (p.State == PState.WalkingToPlane || p.GaveUp) return;
        // Someone whose pass is being scanned as the doors close still gets on.
        if (p.State == PState.BeingServed && Stations.TryGetValue(p.Station, out var desk) && desk.Obj.Kind == Kind.Gate) return;
        var f = Flights[p.Flight];
        var kind = p.Station >= 0 && Stations.TryGetValue(p.Station, out var s) ? s.Obj.Kind : (Kind?)null;
        bool inLine = p.State is PState.InLine or PState.BeingServed;
        float lineNow = p.State == PState.InLine ? (float)(Time - p.LineSince) / Tuning.SecondsPerGameMinute : 0;
        int station = p.Station;
        MissReason why = kind switch
        {
            Kind.CheckIn => MissReason.CheckInLine,
            Kind.Security => MissReason.SecurityLine,
            Kind.Food or Kind.Toilet => MissReason.InShopOrToilet,
            Kind.Gate when inLine => MissReason.GateLine,
            _ => p.LongestLine > Tuning.QueueTargetMinutes ? p.LineReason : MissReason.SlowWalk,
        };
        bool ourFault = MathF.Max(lineNow, p.LongestLine) > Tuning.QueueTargetMinutes || why == MissReason.GateLine;
        if (!ourFault && why is MissReason.CheckInLine or MissReason.SecurityLine) why = ourFault ? why : MissReason.ArrivedLate;
        if (CutOff && !ourFault && why is not MissReason.InShopOrToilet) { ourFault = true; why = MissReason.NoRoute; }
        f.Missed++; TotalMissed++;
        if (ourFault) MissedOurFault++;
        MissCount[why] = MissCount.GetValueOrDefault(why) + 1;
        Misses.Add((why, station, f.Index, ourFault));
        // Someone inside a scanner or a cubicle finishes there first, then finds out.
        bool busy = p.State == PState.BeingServed || IsScripted(i);
        if (!busy) LeaveStation(i);
        p.Mood = MathF.Max(0, p.Mood - 45);
        // Rebooked if a later flight has a seat, otherwise they go home.
        foreach (var later in Due)
            if (later.Plan.Private == f.Plan.Private && later.Plan.Departs > Minute + 30 && !later.DoorsClosed && later.Expected < later.Plan.Seats)
            {
                later.Expected++; p.Flight = (short)later.Index; p.LongestLine = 0;
                if (!busy) { p.State = PState.Deciding; p.Timer = Range(0.5f, 3); Crowd.Stop(i); }
                return;
            }
        p.GaveUp = true;
        if (!busy) { p.State = PState.Deciding; p.Timer = Range(0.5f, 3); Crowd.Stop(i); }
    }

    void DoorsClosed(Flight f)
    {
        // People still in cars miss it too: send them home as they step out.
        for (int i = 0; i < Crowd.High; i++)
            if (Crowd.Mode[i] != Move.None && P[i].Departing && P[i].Flight == f.Index && !P[i].GaveUp
                && P[i].State != PState.WalkingToPlane) MissFlight(i);
    }

    /// <summary>People past security but not aboard yet.</summary>
    int CloseToGate(Flight f)
    {
        int n = 0;
        for (int i = 0; i < Crowd.High; i++)
            if (Crowd.Mode[i] != Move.None && P[i].Departing && !P[i].GaveUp && P[i].Flight == f.Index
                && (P[i].Screened || P[i].State == PState.WalkingToPlane)) n++;
        return n;
    }

    // ---- Arrivals ----

    void Deplane(Flight f)
    {
        var door = Airfield.PlaneDoor(f.Plan);
        int i = Crowd.Add(door + new Vector2(4.5f, 0), MathF.Max(1.5f, Tuning.WalkSpeed + Range(-1, 1) * Tuning.WalkSpeedSpread));
        if (i < 0) return;
        f.ArrivalsAboard--;
        PeopleInside++;
        bool bag = Rng.NextDouble() < Tuning.BagShare && f.ArrivalBags > f.bagsClaimed;
        P[i] = new Passenger
        {
            Type = PersonType.Arriving, Flight = (short)f.Index, Station = -1, Seat = -1, Mood = 70,
            State = PState.LeavingPlane, HasBag = bag, BagNumber = bag ? ++f.bagsClaimed : 0, Screened = true,
        };
        WalkFromPlane(i);
    }

    // ---- After a layout change ----

    void RerouteEveryone()
    {
        foreach (var s in Stations.Values) { s.Inbound = 0; }
        for (int i = 0; i < Crowd.High; i++)
        {
            if (Crowd.Mode[i] == Move.None) continue;
            ref var p = ref P[i];
            if (Crowd.Mode[i] == Move.Scripted && p.State is PState.WalkingToPlane or PState.LeavingPlane or PState.ThroughExit) continue;
            bool here = p.Station >= 0 && Stations.TryGetValue(p.Station, out _);
            switch (p.State)
            {
                case PState.InLine when here && Stations[p.Station].Line.Contains(i): continue;
                case PState.BeingServed when here: continue;
                case PState.ToCheckIn or PState.ToSecurity when here:
                    Stations[p.Station].Inbound++; Crowd.Follow(i, Map.Field(p.Station)); continue;
                case PState.Seated when Map.Find(p.Seat / 4) is not null: continue;
                case PState.Cleaning: p.Timer = 0; Crowd.Stop(i); continue;
                case PState.ToCurb: GoToCurb(i); continue;
                case PState.AtClaim: continue;
            }
            Crowd.Hidden[i] = false;
            if (p.State is PState.InLine or PState.BeingServed or PState.ToCheckIn or PState.ToSecurity) p.Station = -1;
            if (p.State == PState.ToClaim) { p.State = PState.ThroughExit; Crowd.Script(i, Crowd.Pos(i)); continue; }
            LeaveStation(i);
            p.State = PState.Deciding; p.Timer = Range(0, 0.5f); Crowd.Stop(i);
        }
        foreach (var s in Stations.Values) MoveLineUp(s);
    }
}
