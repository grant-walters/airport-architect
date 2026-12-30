using System.Numerics;

namespace AirportSim;

public enum Stage : byte { Cars, Crowd, Stations, Passengers, Bags, Planes, Vehicles, Comfort }

/// <summary>
/// One day at the airport. Plain C# with no engine code, so a whole day can be tested in seconds.
/// Split into parts: this file is the clock and edits; the others are passengers, bags, planes
/// and explanations.
/// </summary>
public sealed partial class Simulation
{
    public Layout Layout { get; private set; }
    public SiteMap Map { get; private set; }
    public readonly Crowd Crowd;
    public readonly Flight[] Flights;
    public readonly Random Rng;
    public double Time { get; private set; }
    public long Ticks { get; private set; }
    public double Minute => Tuning.DayStartMinute + Time / Tuning.SecondsPerGameMinute;
    public bool Finished { get; private set; }
    public double LastStepMs { get; private set; }

    /// <param name="emergencies">Whether fires and fuel spills can happen.</param>
    public Simulation(Layout layout, IEnumerable<FlightPlan> plan, int seed = 1, bool emergencies = false)
    {
        Layout = layout.Copy();
        Rng = new Random(seed);
        Flights = [.. plan.OrderBy(f => f.Departs).ThenBy(f => f.Number).Select((f, i) => new Flight(f, i))];
        Secured = SiteMap.NeedsSecurity(Layout, Flights.Select(f => f.Plan));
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
    }

    public void Step()
    {
        if (Finished) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Time += Tuning.Tick; Ticks++;
        wages += wagesPerHour * Tuning.Tick / 300;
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
        foreach (var f in Flights) if (f.Phase != FlightPhase.Gone) return;
        // Close once the terminal has emptied, or after half an hour if someone is still wandering.
        double lastGone = Flights.Length == 0 ? 0 : Flights.Max(f => f.TookOffAt);
        if (PeopleInside == 0 || Time - lastGone > 30 * Tuning.SecondsPerGameMinute) Finished = true;
    }

    /// <summary>Changes the airport while people are in it. Everyone affected picks a new route.</summary>
    public void ApplyLayout(Layout changed)
    {
        Layout = changed.Copy();
        Edits.Add((Ticks, Layout));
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
        if (Broken.Count > 0) brokenUntil = Time;
        Broken = [.. Map.Check([.. Flights.Where(f => f.PushedAt < 0).Select(f => f.Plan)]).Where(i => i.Blocks)];
    }

    /// <summary>
    /// Every change made during the day. The simulation is deterministic, so the start of the day plus
    /// this list is enough to save and restore any moment.
    /// </summary>
    public readonly List<(long tick, Layout layout)> Edits = [];

    double wages; float wagesPerHour;

    /// <summary>Changes made today that stop the airport from working, such as a walled-off entrance.</summary>
    public List<Issue> Broken { get; private set; } = [];
    double brokenUntil = -1e9;
    /// <summary>The way through is cut off now, or was within the last game hour.</summary>
    bool CutOff => Broken.Count > 0 || Time - brokenUntil < 60 * Tuning.SecondsPerGameMinute;

    /// <summary>Nothing is happening, and nothing will for a while.</summary>
    public bool Quiet => !Finished && PeopleInside == 0 && Planes.Count == 0 && Cars.Count == 0 && !EmergencyNow
        && Flights.All(f => f.Phase == FlightPhase.Gone || f.ArrivalTime - 80 > Time) && (nextArrival >= arrivals.Count || arrivals[nextArrival].time > Time + 5);

    /// <summary>Runs through empty stretches in one go. Returns how many game minutes passed.</summary>
    public double SkipQuiet()
    {
        double from = Minute;
        while (Quiet) Step();
        return Minute - from;
    }

    /// <summary>The walkable map the crowd holds on to. Its contents are replaced when the layout changes.</summary>
    readonly NavGrid navWalk;

    float Range(float a, float b) => a + (float)Rng.NextDouble() * (b - a);
}
