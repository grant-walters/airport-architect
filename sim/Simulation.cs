using System.Numerics;

namespace AirportSim;

/// <summary>Something the player changed during a day: the layout, or a flight that joined or was dropped.</summary>
public sealed record DayChange(long Tick, Layout? Layout, FlightPlan? Join = null, int Drop = -1);

public enum Stage : byte { Cars, Crowd, Stations, Passengers, Bags, Planes, Vehicles, Comfort }

/// <summary>
/// One day at the airport. Time is seconds since midnight. Plain C# with no engine code, so a whole day can be tested in seconds.
/// Split into parts: this file is the clock and edits; the others are passengers, bags, planes
/// and explanations.
/// </summary>
public sealed partial class Simulation
{
    public Layout Layout { get; private set; }
    public SiteMap Map { get; private set; }
    public readonly Crowd Crowd;
    /// <summary>Today's flights by index. Flights can join during the day, and always go to the end.</summary>
    public Flight[] Flights { get; private set; }
    /// <summary>The same flights, earliest departure first.</summary>
    public Flight[] Due { get; private set; }
    public readonly Random Rng;
    public double Time { get; private set; }
    public long Ticks { get; private set; }
    public double Minute => Time / Tuning.SecondsPerGameMinute;
    /// <summary>The day is over. A single morning ends when everyone has gone, a whole day at midnight.</summary>
    public bool Finished { get; private set; }
    /// <summary>Every flight has gone and the building is empty.</summary>
    public bool Settled { get; private set; }
    readonly bool wholeDay;
    public readonly int StartMinute;
    public double LastStepMs { get; private set; }

    /// <param name="emergencies">Whether fires and fuel spills can happen.</param>
    /// <param name="from">The minute of the day at which to begin.</param>
    /// <param name="wholeDay">Keep going until midnight, even when nothing is happening.</param>
    public Simulation(Layout layout, IEnumerable<FlightPlan> plan, int seed = 1, bool emergencies = false, int from = Tuning.OpeningMinute, bool wholeDay = false)
    {
        StartMinute = from; Time = from * Tuning.SecondsPerGameMinute; this.wholeDay = wholeDay;
        Layout = layout.Copy();
        Rng = new Random(seed);
        Flights = [.. plan.OrderBy(f => f.Departs).ThenBy(f => f.Number).Select((f, i) => new Flight(f, i))];
        Due = [.. Flights];
        Map = new SiteMap(Layout);
        navWalk = Map.Nav;
        Crowd = new Crowd(navWalk, 6000);
        P = new Passenger[Crowd.Capacity];
        Crowd.SetSigns(Map.SeesSign);
        Map.Prebuild();
        BuildStations();
        SetUpNoise();
        SetUpPassengers();
        SetUpVehicles();
        SyncCleaners();
        SetUpEmergencies(seed, emergencies);
        wagesPerHour = Layout.WagesPerHour();
        if (wholeDay) CheckBroken();
    }

    public void Step()
    {
        if (Finished) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Time += Tuning.Tick; Ticks++;
        // In a whole day, staff come in at opening time and leave once the last flight has gone.
        if (!wholeDay || Minute >= Tuning.OpeningMinute && !Settled) wages += wagesPerHour * Tuning.Tick / 300;
        long mark = start;
        StepArrivingCars(); Lap(Stage.Cars);
        Crowd.Step(Tuning.Tick); Lap(Stage.Crowd);
        StepStations(); Lap(Stage.Stations);
        StepPassengers(); Lap(Stage.Passengers);
        StepBags(); Lap(Stage.Bags);
        StepPlanes(); StepFlights(); Lap(Stage.Planes);
        StepVehicles(); StepEmergencies(); Lap(Stage.Vehicles);
        if (Ticks % 10 == 0) { StepComfort(); Lap(Stage.Comfort); }
        CheckFinished();
        LastStepMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        void Lap(Stage s) { long now = System.Diagnostics.Stopwatch.GetTimestamp(); StageMs[(int)s] += System.Diagnostics.Stopwatch.GetElapsedTime(mark, now).TotalMilliseconds; mark = now; }
    }

    /// <summary>Total milliseconds spent on each part since the day began, for finding what is slow.</summary>
    public readonly double[] StageMs = new double[Enum.GetValues<Stage>().Length];

    void CheckFinished()
    {
        if (Ticks % 20 != 0) return;
        if (wholeDay && Minute >= 24 * 60 + Tuning.LatestNight) GiveUpOnStuckPlanes();
        Settled = false;
        foreach (var f in Flights) if (f.Phase != FlightPhase.Gone) return;
        // Settled once the terminal has emptied, or after half an hour if someone is still wandering.
        double lastGone = Flights.Length == 0 ? 0 : Flights.Max(f => f.TookOffAt);
        Settled = PeopleInside == 0 || Time - lastGone > 30 * Tuning.SecondsPerGameMinute;
        Finished = Settled && (!wholeDay || Minute >= 24 * 60);
    }

    /// <summary>A plane that could never leave, for want of fuel or a gate, must not hold up every day after.</summary>
    void GiveUpOnStuckPlanes()
    {
        foreach (var f in Flights)
        {
            if (f.Phase == FlightPhase.Gone) continue;
            if (f.PushedAt < 0) f.PushedAt = Time;
            f.Phase = FlightPhase.Gone; f.TookOffAt = Time - 3600;
        }
        Planes.Clear(); runwayUser = null;
    }

    // ---- Flights that join or leave today's plan ----

    static int FirstPassenger(FlightPlan f) => f.Departs - (f.Private ? Tuning.EarliestPrivate : Tuning.EarliestArrival);

    /// <summary>Null if this flight can still fly today, or the reason it has to wait until tomorrow.</summary>
    public string? CantJoin(FlightPlan f)
    {
        if (Minute + 5 > Math.Min(f.Arrives - 20, FirstPassenger(f))) return "It is too late for today.";
        if (Flights.Any(o => o.Phase != FlightPhase.Gone && o.Plan.Stand == f.Stand && o.Plan.Arrives < f.Departs + 5 && f.Arrives < o.Plan.Departs + 5)) return $"Stand {f.Stand + 1} is taken today.";
        return null;
    }

    public void Join(FlightPlan plan)
    {
        var f = new Flight(plan, Flights.Length);
        Changes.Add(new(Ticks, null, plan));
        Flights = [.. Flights, f];
        Due = [.. Flights.OrderBy(x => x.Plan.Departs).ThenBy(x => x.Plan.Number)];
        ExpectPassengers(f);
        SortArrivals();
        Settled = false;
        CheckBroken();
    }

    /// <summary>Whether nothing has happened for this flight yet, so it can be taken off today's plan.</summary>
    public bool CanDrop(Flight f) => f.Phase == FlightPhase.Expected && Minute + 5 < Math.Min(f.Plan.Arrives - 20, FirstPassenger(f.Plan));

    public void Drop(Flight f)
    {
        if (!CanDrop(f)) return;
        Changes.Add(new(Ticks, null, null, f.Index));
        arrivals.RemoveAll(a => a.flight == f.Index);
        f.Dropped = true; f.Phase = FlightPhase.Gone; f.Expected = f.ArrivalsAboard = 0;
        CheckBroken();
    }

    /// <summary>Changes the airport while people are in it. Everyone affected picks a new route.</summary>
    public void ApplyLayout(Layout changed)
    {
        Layout = changed.Copy();
        Changes.Add(new(Ticks, Layout));
        Map = new SiteMap(Layout, Map);
        Array.Copy(Map.Nav.Walk, navWalk.Walk, navWalk.Walk.Length);
        Crowd.SetSigns(Map.SeesSign);
        Map.Prebuild();
        BuildStations();
        SetUpNoise();
        RerouteEveryone();
        DropOrphanedBags();
        SyncVehicles();
        SyncCleaners();
        wagesPerHour = Layout.WagesPerHour();
        SyncFireTrucks();
        CheckBroken();
    }

    void CheckBroken()
    {
        if (Broken.Count > 0) brokenUntil = Time;
        Broken = [.. Map.Check([.. Flights.Where(f => f.PushedAt < 0).Select(f => f.Plan)]).Where(i => i.Blocks)];
    }

    /// <summary>
    /// Every change made during the day. The simulation is deterministic, so the start of the day plus
    /// this list is enough to save and restore any moment.
    /// </summary>
    public readonly List<DayChange> Changes = [];

    double wages; float wagesPerHour;

    /// <summary>What stops today's remaining flights from working, such as a walled-off entrance.</summary>
    public List<Issue> Broken { get; private set; } = [];
    double brokenUntil = -1e9;
    /// <summary>The way through is cut off now, or was within the last game hour.</summary>
    bool CutOff => Broken.Count > 0 || Time - brokenUntil < 60 * Tuning.SecondsPerGameMinute;

    /// <summary>Nothing is happening, and nothing will for a while.</summary>
    public bool Quiet => !Finished && PeopleInside == 0 && Planes.Count == 0 && Cars.Count == 0 && !EmergencyNow
        && Flights.All(f => f.Phase == FlightPhase.Gone || f.ArrivalTime - 80 > Time) && (nextArrival >= arrivals.Count || arrivals[nextArrival].time > Time + 5);

    /// <summary>No plane is moving, so the runway can be worked on.</summary>
    public bool AirfieldClear => runwayUser is null && Planes.All(p => p.Flight.Phase == FlightPhase.AtStand);

    /// <summary>Runs through empty stretches in one go. Returns how many game minutes passed.</summary>
    public double SkipQuiet()
    {
        double from = Minute;
        while (Quiet && !(wholeDay && Settled)) Step();
        return Minute - from;
    }

    /// <summary>The walkable map the crowd holds on to. Its contents are replaced when the layout changes.</summary>
    readonly NavGrid navWalk;

    float Range(float a, float b) => a + (float)Rng.NextDouble() * (b - a);
}
