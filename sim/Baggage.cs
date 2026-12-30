using System.Numerics;

namespace AirportSim;

public sealed partial class Simulation
{
    /// <summary>Two bags fit on each belt tile. Each entry is a flight index + 1, or 0 for empty.</summary>
    public short[] BeltBags = new short[Layout.W * Layout.H * 2];
    public short[] BeltPrev = new short[Layout.W * Layout.H * 2];
    float beltTimer;
    public float BeltPhase => 1 - beltTimer / Tuning.BeltStep;

    public sealed class SortState { public readonly Queue<int> Unsorted = new(); public readonly float[] Sorter = new float[4]; }
    public readonly Dictionary<int, SortState> SortRooms = [];

    void AcceptBag(Station desk, int flight)
    {
        var f = Flights[flight];
        if (f.DoorsClosed) return;
        f.BagsAccepted++;
        desk.PendingBags++; desk.PendingFlight = flight;
        TryDropBag(desk);
    }

    void TryDropBag(Station desk)
    {
        int belt = Map.BeltFor(desk.Obj);
        if (belt < 0)
        {   // carried by hand to the nearest sorting room
            var room = Layout.Objects.Find(o => o.Kind == Kind.SortRoom && o.Open);
            if (room is null || Sort(room.Id).Unsorted.Count >= Tuning.SortBuffer) { desk.Blocked = true; return; }
            Sort(room.Id).Unsorted.Enqueue(desk.PendingFlight);
        }
        else
        {
            if (BeltBags[belt * 2] != 0) { desk.Blocked = true; return; }
            BeltBags[belt * 2] = (short)(desk.PendingFlight + 1);
        }
        desk.PendingBags--; desk.Blocked = false;
    }

    public SortState Sort(int room)
    {
        if (!SortRooms.TryGetValue(room, out var s)) SortRooms[room] = s = new SortState();
        return s;
    }

    void StepBags()
    {
        beltTimer -= Tuning.Tick;
        if (beltTimer <= 0.001f)
        {
            beltTimer += Tuning.BeltStep;
            Array.Copy(BeltBags, BeltPrev, BeltBags.Length);
            // Nearest the sorting room first, so a full belt moves up like a real one.
            foreach (int t in Map.BeltOrder)
            {
                int a = t * 2, b = a + 1;
                if (BeltBags[b] != 0)
                {
                    int n = Map.Next(t);
                    if (Map.ObjectOn[n] == Map.BeltRoom[t])
                    {
                        var room = Sort(Map.BeltRoom[t]);
                        if (room.Unsorted.Count < Tuning.SortBuffer) { room.Unsorted.Enqueue(BeltBags[b] - 1); BeltBags[b] = 0; }
                    }
                    else if (BeltBags[n * 2] == 0) { BeltBags[n * 2] = BeltBags[b]; BeltBags[b] = 0; }
                }
                if (BeltBags[b] == 0 && BeltBags[a] != 0) { BeltBags[b] = BeltBags[a]; BeltBags[a] = 0; }
            }
        }
        foreach (var o in Layout.Objects)
        {
            if (o.Kind != Kind.SortRoom || !o.Open) continue;
            var room = Sort(o.Id);
            for (int k = 0; k < o.Workers; k++)
            {
                if (room.Sorter[k] > 0) { room.Sorter[k] -= Tuning.Tick; continue; }
                if (room.Unsorted.Count == 0) continue;
                Flights[room.Unsorted.Dequeue()].BagsSorted++;
                room.Sorter[k] = Tuning.SorterTime;
            }
        }
    }

    /// <summary>Bags left on a belt or in a room that was removed are put back into a sorting room by hand.</summary>
    void DropOrphanedBags()
    {
        var home = Layout.Objects.Find(o => o.Kind == Kind.SortRoom);
        if (home is null) return;
        for (int i = 0; i < BeltBags.Length; i++)
            if (BeltBags[i] != 0 && Map.BeltRoom[i / 2] == 0) { Sort(home.Id).Unsorted.Enqueue(BeltBags[i] - 1); BeltBags[i] = 0; }
        foreach (var (id, room) in SortRooms.ToList())
            if (Layout.Find(id) is null)
            {
                while (room.Unsorted.TryDequeue(out int b)) Sort(home.Id).Unsorted.Enqueue(b);
                SortRooms.Remove(id);
            }
    }

    public int BagsOnBelts(int flight)
    {
        int n = 0;
        foreach (var b in BeltBags) if (b == flight + 1) n++;
        foreach (var s in Stations.Values) if (s.PendingBags > 0 && s.PendingFlight == flight) n += s.PendingBags;
        return n;
    }

    public int BagsUnsorted(int flight) => SortRooms.Values.Sum(r => r.Unsorted.Count(b => b == flight));

    // ---- Vehicles ----

    public readonly List<Vehicle> Vehicles = [];

    void SetUpVehicles() => SyncVehicles();

    void SyncVehicles()
    {
        Sync(VehicleKind.FuelTruck, Layout.FuelTrucks);
        Sync(VehicleKind.BagCart, Layout.BagCarts);
        Sync(VehicleKind.Tug, Layout.Tugs);
        void Sync(VehicleKind kind, int want)
        {
            int have = Vehicles.Count(v => v.Kind == kind);
            for (; have < want; have++)
            {
                var home = new Vector2(-12 - 6.5f * (int)kind, 6 + have * 5.5f);
                Vehicles.Add(new Vehicle { Id = Vehicles.Count, Kind = kind, Home = home, Pos = home });
            }
            // Vehicles that were sold leave once their job is done.
            for (int i = Vehicles.Count - 1; i >= 0 && have > want; i--)
                if (Vehicles[i].Kind == kind && Vehicles[i].Idle) { Vehicles.RemoveAt(i); have--; }
        }
    }

    static Vector2 FuelSpot(int stand) => new(Layout.StandX(stand) - 12, -23);
    static Vector2 CartSpot(int stand, int k) => new(Layout.StandX(stand) - 5.5f, k % 2 == 0 ? -40 : -20);
    static Vector2 TugSpot(int stand) => new(Layout.StandX(stand), -7.5f);

    /// <summary>Where a cart stops outside a room that touches the service road.</summary>
    static Vector2 RoadSide(PlacedObject o) =>
        o.X == 0 ? new(-2f, o.Center.Y) : o.X + o.W == Layout.W ? new(Layout.W + 2f, o.Center.Y) : new(o.Center.X, -1.8f);

    Vehicle? FreeVehicle(VehicleKind kind, Vector2 near)
    {
        Vehicle? best = null; float d = float.MaxValue;
        foreach (var v in Vehicles)
            if (v.Kind == kind && v.Idle && Vector2.Distance(v.Pos, near) is var vd && vd < d) { d = vd; best = v; }
        return best;
    }

    static void Assign(Vehicle v, Job job, Flight? f, Vector2 to)
    {
        v.Job = job; v.Flight = f; v.Working = false;
        ServiceRoad.Drive(v, to);
    }

    /// <summary>Automatic dispatch: earliest departure first, nearest free vehicle.</summary>
    void Dispatch()
    {
        foreach (var f in Flights)
        {
            if (f.Phase != FlightPhase.AtStand) continue;
            int stand = f.Plan.Stand;
            if (!f.Fueled && !Vehicles.Exists(v => v.Job == Job.Fuel && v.Flight == f) && FreeVehicle(VehicleKind.FuelTruck, FuelSpot(stand)) is { } truck)
                Assign(truck, Job.Fuel, f, FuelSpot(stand));

            int incoming = f.ArrivalBags - f.ArrivalBagsPicked;
            int coming = Vehicles.Count(v => v.Flight == f && v.Job == Job.UnloadPlane && !v.Working);
            if (incoming > coming * Tuning.CartCapacity && FreeVehicle(VehicleKind.BagCart, CartSpot(stand, 0)) is { } cart)
                Assign(cart, Job.UnloadPlane, f, CartSpot(stand, cart.Id));

            int waiting = f.BagsSorted - f.BagsLoaded - f.BagsOnCarts;
            int fetching = Vehicles.Count(v => v.Flight == f && v.Job == Job.FetchBags && !v.Working);
            bool last = Time > f.DepartureTime - 18 * Tuning.SecondsPerGameMinute && f.BagsSorted == f.BagsAccepted
                || Time > f.DepartureTime - 6 * Tuning.SecondsPerGameMinute;
            if (f.Unloaded && (waiting >= Tuning.CartCapacity * (fetching + 1) || last && waiting > fetching * Tuning.CartCapacity)
                && Layout.Objects.Find(o => o.Kind == Kind.SortRoom && o.Open) is { } room
                && FreeVehicle(VehicleKind.BagCart, RoadSide(room)) is { } fetch)
                Assign(fetch, Job.FetchBags, f, RoadSide(room));

            if (f.DoorsClosed && !f.Plan.Private && !Vehicles.Exists(v => v.Job == Job.Push && v.Flight == f) && FreeVehicle(VehicleKind.Tug, TugSpot(stand)) is { } tug)
                Assign(tug, Job.Push, f, TugSpot(stand));
        }
    }

    void StepVehicles()
    {
        if (Ticks % 5 == 0) Dispatch();
        for (int n = Vehicles.Count - 1; n >= 0; n--)
        {
            var v = Vehicles[n];
            if (v.Route.Count > 0) { DriveOn(v); if (v.Route.Count > 0) continue; }
            if (v.Job == Job.None) continue;
            if (!v.Working) { v.Working = true; StartWork(v); }
            else if (v.Job is Job.Fuel or Job.UnloadPlane or Job.LoadPlane && OnFire(v.Flight!)) continue;
            else if ((v.Timer -= Tuning.Tick) <= 0) FinishWork(v);
        }
        if (Ticks % 50 == 0) SyncVehicles();
    }

    void DriveOn(Vehicle v)
    {
        var d = v.Route[0] - v.Pos;
        float left = d.Length(), step = Tuning.VehicleSpeed * Tuning.Tick;
        if (left <= step) { v.Pos = v.Route[0]; v.Route.RemoveAt(0); return; }
        d /= left;
        foreach (var o in Vehicles)
        {   // keep a gap behind whoever is driving ahead in the same direction
            if (o == v || o.Route.Count == 0 || Vector2.Dot(o.Face, d) < 0.7f) continue;
            var gap = o.Pos - v.Pos;
            float ahead = Vector2.Dot(gap, d), side = MathF.Abs(gap.X * d.Y - gap.Y * d.X);
            if (ahead > 0.1f && ahead < 6.5f && side < 1.2f) { step *= ahead < 5f ? 0 : 0.5f; break; }
        }
        v.Pos += d * step;
        v.Face = Vector2.Normalize(v.Face * 0.7f + d * 0.3f + new Vector2(1e-4f, 0));
    }

    void StartWork(Vehicle v)
    {
        var f = v.Flight;
        switch (v.Job)
        {
            case Job.Fuel: v.Timer = f!.FuelLeft; MaybeSpill(f); break;
            case Job.UnloadPlane:
                v.Bags = Math.Min(Tuning.CartCapacity, f!.ArrivalBags - f.ArrivalBagsPicked);
                f.ArrivalBagsPicked += v.Bags;
                v.Timer = v.Bags * Tuning.CartLoadPerBag; break;
            case Job.BagsToClaim: v.Timer = Tuning.CarouselPerBag; break;
            case Job.FetchBags:
                v.Bags = Math.Clamp(f!.BagsSorted - f.BagsLoaded - f.BagsOnCarts, 0, Tuning.CartCapacity);
                f.BagsOnCarts += v.Bags;
                v.Timer = v.Bags * Tuning.CartLoadPerBag * 0.6f; break;
            case Job.LoadPlane: v.Timer = v.Bags * Tuning.CartLoadPerBag; break;
            case Job.Push: v.Timer = 1.5f; break;
            case Job.Return: v.Job = Job.None; v.Working = false; break;
        }
    }

    void FinishWork(Vehicle v)
    {
        var f = v.Flight!;
        switch (v.Job)
        {
            case Job.Fuel: f.Fueled = true; SendHome(v); break;
            case Job.UnloadPlane:
                f.ArrivalBagsUnloaded += v.Bags;
                if (Layout.Find(f.ClaimId) is { } claim) Assign(v, Job.BagsToClaim, f, RoadSide(claim));
                else { f.ArrivalBagsOnCarousel += v.Bags; v.Bags = 0; SendHome(v); }
                break;
            case Job.BagsToClaim:
                if (v.Bags > 0) { v.Bags--; f.ArrivalBagsOnCarousel++; v.Timer += Tuning.CarouselPerBag; }
                if (v.Bags <= 0) SendHome(v);
                break;
            case Job.FetchBags:
                if (v.Bags == 0 || f.Phase != FlightPhase.AtStand) { f.BagsOnCarts -= v.Bags; v.Bags = 0; SendHome(v); }
                else Assign(v, Job.LoadPlane, f, CartSpot(f.Plan.Stand, v.Id));
                break;
            case Job.LoadPlane:
                f.BagsOnCarts -= v.Bags;
                if (f.Phase == FlightPhase.AtStand) f.BagsLoaded += v.Bags;
                v.Bags = 0; SendHome(v); break;
            case Job.Push:
                // The tug waits at the nose until the taxiway behind is clear, then moves with the plane.
                if (f.Phase == FlightPhase.AtStand) { v.Timer = 0.2f; TryPush(f); }
                else if (f.Phase == FlightPhase.Pushback) v.Timer = 0.1f;
                else SendHome(v);
                break;
        }
    }

    static void SendHome(Vehicle v) { v.Flight = null; Assign(v, Job.Return, null, v.Home); }
}
