using System.Numerics;

namespace AirportSim;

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

    public Simulation(Layout layout, IEnumerable<FlightPlan> plan, int seed = 1)
    {
        Layout = layout.Copy();
        Rng = new Random(seed);
        Flights = [.. plan.OrderBy(f => f.Departs).ThenBy(f => f.Number).Select((f, i) => new Flight(f, i))];
        Map = new SiteMap(Layout);
        navWalk = Map.Nav;
        Crowd = new Crowd(navWalk, 6000);
        P = new Passenger[Crowd.Capacity];
        Crowd.SetSigns(Map.SeesSign);
        Map.Prebuild();
        BuildStations();
        SetUpPassengers();
        SetUpVehicles();
        SyncCleaners();
    }

    public void Step()
    {
        if (Finished) return;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        Time += Tuning.Tick; Ticks++;
        StepArrivingCars();
        Crowd.Step(Tuning.Tick);
        StepStations();
        StepPassengers();
        StepBags();
        StepPlanes();
        StepFlights();
        StepVehicles();
        if (Ticks % 10 == 0) StepComfort();
        CheckFinished();
        LastStepMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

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
        Map = new SiteMap(Layout);
        Array.Copy(Map.Nav.Walk, navWalk.Walk, navWalk.Walk.Length);
        Crowd.SetSigns(Map.SeesSign);
        Map.Prebuild();
        BuildStations();
        RerouteEveryone();
        DropOrphanedBags();
        SyncVehicles();
        SyncCleaners();
    }

    /// <summary>The walkable map the crowd holds on to. Its contents are replaced when the layout changes.</summary>
    readonly NavGrid navWalk;

    float Range(float a, float b) => a + (float)Rng.NextDouble() * (b - a);
}
