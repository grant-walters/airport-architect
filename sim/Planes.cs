using System.Numerics;

namespace AirportSim;

public sealed partial class Simulation
{
    public readonly List<Plane> Planes = [];
    Plane? runwayUser;
    double runwayFreeAt;
    public bool RunwayBusy => runwayUser is not null;
    public int LandingQueue { get; private set; }

    const float ApproachStart = -900;
    float EastLink => Airfield.EastLink(Layout.LongRunway);
    static float FlySpeed(Flight f) => f.Plan.Type.LongRunway ? Tuning.JetSpeed : Tuning.SmallPlaneSpeed;

    void StepPlanes()
    {
        ClearRunway();
        LandingQueue = 0;
        foreach (var f in Due)
        {
            // Planes appear a few minutes before their arrival time and wait in the air if they must.
            if (f.Phase != FlightPhase.Expected || Time < f.ArrivalTime - (f.Plan.Type.LongRunway ? 64 : 76)) continue;
            LandingQueue++;
            bool departureFirst = Planes.Exists(p => p.AtHold && p.WaitTime > 35);
            bool holdFree = !Planes.Exists(p => p.Flight.Phase == FlightPhase.Landing || p.Flight.Phase == FlightPhase.TaxiIn && p.Leg == 0 && p.Waiting);
            if (runwayUser is null && Time >= runwayFreeAt && holdFree && !departureFirst && FireCovered(f)) StartLanding(f);
        }
        for (int i = Planes.Count - 1; i >= 0; i--) StepPlane(Planes[i]);
        Planes.RemoveAll(p => p.Flight.Phase == FlightPhase.Gone);
    }

    void StartLanding(Flight f)
    {
        f.Phase = FlightPhase.Landing;
        f.ArrivalBags = f.Plan.Private ? 0 : (int)MathF.Round(f.ArrivalsAboard * Tuning.BagShare);
        var p = new Plane
        {
            Flight = f, Pos = new(ApproachStart, Airfield.RunwayY), Speed = FlySpeed(f), OnRunway = true,
            Path = Airfield.Smooth(30, new(ApproachStart, Airfield.RunwayY), new(EastLink, Airfield.RunwayY), new(EastLink, Airfield.HoldY)),
        };
        Planes.Add(p);
        runwayUser = p;
    }

    void ClearRunway()
    {
        if (runwayUser is null) return;
        var p = runwayUser;
        bool clear = p.Flight.Phase is FlightPhase.Gone
            || p.Flight.Phase is FlightPhase.Landing or FlightPhase.TaxiIn && p.Pos.Y > Airfield.RunwayY + 22
            || p.Flight.Phase == FlightPhase.TakingOff && p.Height > 25;
        if (clear) { runwayUser = null; runwayFreeAt = Time + 2; p.OnRunway = false; }
    }

    bool StandFree(int stand, Flight me) =>
        !Planes.Exists(p => p.Flight != me && p.Flight.Plan.Stand == stand
            && p.Flight.Phase is FlightPhase.TaxiIn or FlightPhase.AtStand or FlightPhase.Pushback);

    void StepPlane(Plane p)
    {
        var f = p.Flight;
        switch (f.Phase)
        {
            case FlightPhase.Landing:
            {
                float along = p.Pos.X, fly = FlySpeed(f);
                p.Height = MathF.Max(0, (Airfield.RunwayWest + 40 - along) * 0.055f);
                float target = p.Height > 0 ? fly : along < EastLink - 60 && p.Pos.Y < Airfield.RunwayY + 1 ? MathF.Max(12, MathF.Sqrt(MathF.Max(0, 2 * 4.6f * (EastLink - 50 - along)) + 144)) : 12;
                target = MathF.Min(target, fly);
                target = BurnsOnRunway(p) ? MathF.Max(0, p.Speed - 7 * Tuning.Tick) : MathF.Min(target, p.Speed + 4 * Tuning.Tick);
                p.Speed = target;
                Advance(p);
                if (AtEnd(p)) { p.Speed = 0; p.Waiting = true; f.LandedAt = Time; f.Phase = FlightPhase.TaxiIn; p.Path = [p.Pos]; p.Leg = 0; }
                break;
            }
            case FlightPhase.TaxiIn:
                if (p.Waiting)
                {
                    p.WaitTime += Tuning.Tick;
                    // Hold off the taxiway until the stand is empty, so late planes don't trap each other.
                    if (!StandFree(f.Plan.Stand, f)) break;
                    if (Planes.Exists(o => o != p && o.Pos.Y > Airfield.HoldY + 5 && o.Pos.Y < Airfield.TaxiwayY + 25 && MathF.Abs(o.Pos.X - EastLink) < Tuning.PlaneSpacing)) break;
                    p.Waiting = false; p.WaitTime = 0;
                    float x = Layout.StandX(f.Plan.Stand);
                    p.Path = Airfield.Smooth(26, p.Pos, new(EastLink, Airfield.TaxiwayY), new(x, Airfield.TaxiwayY), new(x, Airfield.StandY));
                    p.Leg = 0;
                    break;
                }
                Taxi(p, Tuning.TaxiSpeed);
                if (AtEnd(p)) ArriveAtStand(p);
                break;
            case FlightPhase.AtStand: p.Speed = 0; break;
            case FlightPhase.Pushback:
                p.Backward = true;
                p.Speed = Tuning.PushSpeed;
                Advance(p);
                if (AtEnd(p))
                {
                    p.Backward = false; p.Speed = 0; p.WaitTime += Tuning.Tick;
                    if (p.WaitTime < 4) break;  // engine start
                    p.WaitTime = 0;
                    f.Phase = FlightPhase.TaxiOut;
                    p.Path = Airfield.Smooth(26, p.Pos, new(Airfield.WestLink, Airfield.TaxiwayY), new(Airfield.WestLink, Airfield.HoldY));
                    p.Leg = 0;
                }
                break;
            case FlightPhase.TaxiOut:
                if (!AtEnd(p)) { Taxi(p, Tuning.TaxiSpeed); break; }
                p.Speed = 0; p.AtHold = true; p.WaitTime += Tuning.Tick;
                if (runwayUser is not null || Time < runwayFreeAt || !FireCovered(f)) break;
                p.AtHold = false; p.OnRunway = true; p.WaitTime = 0; runwayUser = p;
                f.Phase = FlightPhase.TakingOff;
                p.Path = Airfield.Smooth(26, p.Pos, new(Airfield.WestLink, Airfield.RunwayY), new(1500, Airfield.RunwayY));
                p.Leg = 0;
                break;
            case FlightPhase.TakingOff:
                bool lined = p.Pos.Y < Airfield.RunwayY + 0.5f;
                float lift = FlySpeed(f);
                p.Speed = lined ? MathF.Min(lift * 1.25f, p.Speed + 4.2f * Tuning.Tick) : MathF.Min(9, p.Speed + 2 * Tuning.Tick);
                Advance(p);
                if (p.Speed > lift) p.Height += (p.Speed - lift + 8) * 0.35f * Tuning.Tick * MathF.Min(1, 0.3f + p.Height / 10);
                if (p.Pos.X > 1200) { f.Phase = FlightPhase.Gone; f.TookOffAt = Time; }
                break;
        }
    }

    static bool AtEnd(Plane p) => p.Leg >= p.Path.Length - 1;

    void Taxi(Plane p, float top)
    {
        var ahead = new Vector2(MathF.Cos(p.Heading), MathF.Sin(p.Heading));
        float limit = top;
        foreach (var o in Planes)
        {
            if (o == p || o.OnRunway || o.Flight.Phase is FlightPhase.AtStand or FlightPhase.Landing) continue;
            if (o.Flight.Phase == FlightPhase.TaxiIn && o.Waiting) continue;
            // All taxiway traffic runs west, so a small plane leaving its stand goes first and planes to the east give way.
            if (p.Flight.Plan.Private && p.Flight.Phase == FlightPhase.TaxiOut && p.Pos.Y > Airfield.TaxiwayY + 3 && o.Flight.Phase == FlightPhase.TaxiIn && o.Pos.X > p.Pos.X) continue;
            var d = o.Pos - p.Pos; float dist = d.Length();
            // A plane being pushed back is coming toward us, so keep clear of where it will end up.
            if (o.Flight.Phase == FlightPhase.Pushback && Vector2.Distance(o.Path[^1], p.Pos) is var end && end < dist) { d = o.Path[^1] - p.Pos; dist = end; }
            if (dist > Tuning.PlaneSpacing + 30 || Vector2.Dot(d, ahead) < 0.45f * dist) continue;
            limit = MathF.Min(limit, MathF.Max(0, (dist - Tuning.PlaneSpacing) * 0.5f));
        }
        // Two planes should never wait for each other, but if they do, one eases past.
        if (p.WaitTime > 90) p.creep = 14;
        if (p.creep > 0) { p.creep -= Tuning.Tick; limit = MathF.Max(limit, 4); }
        // Slow for the end of the path: a stand or the holding line.
        float left = Vector2.Distance(p.Pos, p.Path[^1]);
        if (left < 40) limit = MathF.Min(limit, 2.2f + left * 0.25f);
        p.Speed = p.Speed < limit ? MathF.Min(limit, p.Speed + 2f * Tuning.Tick) : MathF.Max(limit, p.Speed - 5f * Tuning.Tick);
        p.WaitTime = limit < 0.5f ? p.WaitTime + Tuning.Tick : 0;
        Advance(p);
    }

    static void Advance(Plane p)
    {
        float left = p.Speed * Tuning.Tick;
        while (left > 0 && p.Leg < p.Path.Length - 1)
        {
            var d = p.Path[p.Leg + 1] - p.Pos; float len = d.Length();
            if (len > 0.01f)
            {
                float h = MathF.Atan2(d.Y, d.X) + (p.Backward ? MathF.PI : 0);
                float turn = MathF.IEEERemainder(h - p.Heading, MathF.Tau);
                p.Heading += Math.Clamp(turn, -0.12f, 0.12f);
            }
            if (len <= left) { p.Pos = p.Path[p.Leg + 1]; p.Leg++; left -= len; }
            else { p.Pos += d / len * left; left = 0; }
        }
    }

    void ArriveAtStand(Plane p)
    {
        var f = p.Flight;
        p.Speed = 0; p.Heading = MathF.PI / 2;
        f.Phase = FlightPhase.AtStand;
        f.OnStandAt = Time;
        f.CleaningLeft = Tuning.CleaningBase + f.Plan.Seats * Tuning.CleaningPerSeat;
        f.FuelLeft = Tuning.FuelBase + f.Plan.Seats * Tuning.FuelPerSeat;
        f.DeplaneTimer = 4;
        // The claim with the fewest bags still to come.
        var claims = Layout.Objects.Where(o => o.Kind == Kind.Claim && o.Open).ToList();
        f.ClaimId = claims.Count == 0 ? 0 : claims.MinBy(c => Flights.Where(g => g.ClaimId == c.Id).Sum(g => g.ArrivalBags - g.ArrivalBagsOnCarousel))!.Id;
    }

    bool TaxiwayClearBehind(int stand)
    {
        float x = Layout.StandX(stand);
        return !Planes.Exists(o => o.Flight.Phase is FlightPhase.TaxiIn or FlightPhase.TaxiOut or FlightPhase.Pushback
            && !(o.Flight.Phase == FlightPhase.TaxiIn && o.Waiting) && o.Pos.Y > Airfield.HoldY + 5
            && o.Pos.X > x - 62 && o.Pos.X < x + 105);
    }

    void TryPush(Flight f)
    {
        if (!f.ReadyToPush || !TaxiwayClearBehind(f.Plan.Stand)) return;
        var p = Planes.Find(q => q.Flight == f)!;
        float x = Layout.StandX(f.Plan.Stand);
        f.Phase = FlightPhase.Pushback; f.PushedAt = Time; f.Blocker = null;
        p.Path = Airfield.Smooth(24, p.Pos, new(x, Airfield.TaxiwayY), new(x + 32, Airfield.TaxiwayY));
        p.Leg = 0; p.WaitTime = 0;
    }

    /// <summary>Small planes need no tug. They turn on the spot and taxi out forward.</summary>
    void TaxiAway(Flight f)
    {
        if (!TaxiwayClearBehind(f.Plan.Stand)) return;
        var p = Planes.Find(q => q.Flight == f)!;
        float x = Layout.StandX(f.Plan.Stand);
        f.Phase = FlightPhase.TaxiOut; f.PushedAt = Time; f.Blocker = null;
        p.Path = Airfield.Smooth(8, p.Pos, new(x, Airfield.StandY + 8), new(x + 13, Airfield.StandY + 8), new(x + 13, Airfield.TaxiwayY), new(Airfield.WestLink, Airfield.TaxiwayY), new(Airfield.WestLink, Airfield.HoldY));
        p.Leg = 0; p.WaitTime = 0;
    }

    static int BoardingOpens(Flight f) => Math.Min(Tuning.BoardingOpensMinutes, f.Plan.Turnaround - 10);

    // ---- Turnaround ----

    void StepFlights()
    {
        foreach (var f in Due)
        {
            if (f.Dropped) continue;
            float minutesLeft = (float)(f.Plan.Departs - Minute);
            if (f.Phase == FlightPhase.AtStand)
            {
                if (f.ArrivalsAboard > 0 && !OnFire(f))
                {
                    f.DeplaneTimer -= Tuning.Tick;
                    if (f.DeplaneTimer <= 0) { Deplane(f); f.DeplaneTimer += Tuning.DeplanePerPerson; }
                }
                else if (f.CleaningLeft > 0 && !OnFire(f)) f.CleaningLeft -= Tuning.Tick;
                if (f.Deplaned && f.CleaningLeft <= 0) f.Cleaned = true;
                if (!f.BoardingOpen && f.Cleaned && minutesLeft <= BoardingOpens(f)) { f.BoardingOpen = true; f.BoardingOpenedAt = Time; }

                if (f.BoardingOpen && !f.DoorsClosed && Ticks % 5 == 0)
                {
                    int close = CloseToGate(f);
                    bool everyone = f.Boarded >= f.Expected - f.Missed;
                    bool hold = close > 0 && minutesLeft > -Tuning.MaxDoorHoldMinutes;
                    if (everyone || minutesLeft <= Tuning.DoorsCloseMinutes && !hold)
                    {
                        f.DoorsClosed = true; f.DoorsClosedAt = Time;
                        DoorsClosed(f);
                    }
                }
                bool bagsDone = f.BagsLoaded >= f.BagsAccepted;
                if (f.DoorsClosed && !bagsDone && minutesLeft < -Tuning.MaxBagHoldMinutes)
                { f.BagsLost = f.BagsAccepted - f.BagsLoaded; bagsDone = true; }
                if (f.Plan.Private && f.ReadyToPush) { TaxiAway(f); if (f.PushedAt >= 0) continue; }
                f.ReadyToPush = !OnFire(f) && f.DoorsClosed && f.Boarded >= f.Expected - f.Missed && f.Fueled && f.Unloaded && bagsDone;
            }
            if (f.PushedAt >= 0) continue;
            f.Blocker = CurrentBlocker(f);
            if (minutesLeft < 0 && f.Blocker is { } c) f.Delay[(int)c] += Tuning.Tick / Tuning.SecondsPerGameMinute;
        }
    }

    /// <summary>The one job this plane is waiting for right now. Order follows what unlocks what.</summary>
    Cause? CurrentBlocker(Flight f)
    {
        if (OnFire(f)) return Cause.Emergency;
        if (f.Phase is FlightPhase.Expected or FlightPhase.Landing or FlightPhase.TaxiIn)
            return Time > f.ArrivalTime + 15 ? Cause.LateArrival : null;
        if (f.ReadyToPush) return TaxiwayClearBehind(f.Plan.Stand) ? f.Plan.Private ? null : Cause.Tug : Cause.Taxiway;
        if (!f.Deplaned) return Cause.Deplaning;
        if (!f.Cleaned) return Cause.Cleaning;
        if (!f.DoorsClosed) return f.Plan.Departs - Minute < Tuning.DoorsCloseMinutes && f.Boarded < f.Expected ? Cause.HeldForPassengers : Cause.Boarding;
        if (f.Boarded < f.Expected - f.Missed) return Cause.Boarding;
        if (!f.Unloaded) return Cause.Unloading;
        if (!f.Fueled) return Cause.Fuel;
        return Cause.Bags;
    }
}
