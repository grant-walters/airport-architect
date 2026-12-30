using System.Numerics;

namespace AirportSim;

/// <summary>A flight in the day plan: an arrival that turns around and leaves again.</summary>
/// <param name="Fee">What the airline pays for each passenger who flies.</param>
/// <param name="Quick">A shorter turnaround the airline insists on. 0 means the plane's normal time.</param>
/// <param name="Contract">The contract this flight belongs to, or 0.</param>
public sealed record FlightPlan(int Number, string Airline, string City, string Aircraft, int Departs, int Stand,
    float Fee = Tuning.FeePerPassenger, int Quick = 0, int Contract = 0)
{
    public AircraftType Type => AircraftType.Get(Aircraft);
    public int Seats => Type.Seats;
    public int Arrives => Departs - Turnaround;
    public int Turnaround => Quick > 0 ? Quick : Type.Turnaround;
    public bool Private => Type.Private;
    public Airline Owner => AirportSim.Airline.Get(Airline);
    public string Code => $"{Owner.Code}{Number}";
}

public static class Planner
{
    /// <summary>The standard morning: two rushes with a lull between them.</summary>
    public static List<FlightPlan> StandardDay() =>
    [
        new(210, "spike-air", "Port Merrow", "tylero-939", 6 * 60 + 30, 0),
        new(118, "maggie-air", "Alder Falls", "cleaver-c157", 6 * 60 + 45, 3),
        new(342, "pluto-airways", "Lake Tamsin", "tylero-939", 7 * 60, 1),
        new(127, "buddy-air", "Dry Creek", "dodidious-d420", 7 * 60 + 15, 2),
        new(218, "bodie-holidays", "Sandoval Bay", "dodidious-d420", 8 * 60 + 5, 0),
        new(133, "maggie-air", "Alder Falls", "cleaver-c157", 8 * 60 + 25, 3),
        new(226, "spike-air", "Port Merrow", "tylero-939", 9 * 60 + 40, 0),
        new(350, "pluto-airways", "Mount Verity", "tylero-939", 10 * 60, 1),
        new(141, "buddy-air", "Dry Creek", "dodidious-d420", 10 * 60 + 15, 2),
        new(149, "maggie-air", "Alder Falls", "cleaver-c157", 10 * 60 + 30, 3),
        new(231, "bodie-holidays", "Sandoval Bay", "tylero-939", 11 * 60 + 15, 0),
        new(358, "pluto-airways", "Lake Tamsin", "tylero-939", 11 * 60 + 30, 1),
    ];

    /// <summary>Overlaps on a stand, and planes using the runway too close together.</summary>
    public static List<string> Clashes(IReadOnlyList<FlightPlan> plan)
    {
        var list = new List<string>();
        for (int i = 0; i < plan.Count; i++)
            for (int j = i + 1; j < plan.Count; j++)
            {
                var (a, b) = plan[i].Departs <= plan[j].Departs ? (plan[i], plan[j]) : (plan[j], plan[i]);
                if (a.Stand == b.Stand && b.Arrives < a.Departs + 5)
                    list.Add($"{b.Code} arrives at stand {b.Stand + 1} before {a.Code} has left it.");
                else if (b.Departs - a.Departs < 5)
                    list.Add($"{a.Code} and {b.Code} leave within 5 minutes and share the runway.");
            }
        return list;
    }

    public static string Clock(double minutes)
    {
        int m = (int)Math.Floor(minutes);
        return $"{m / 60 % 24:00}:{m % 60:00}";
    }
}

public enum FlightPhase : byte { Expected, Landing, TaxiIn, AtStand, Pushback, TaxiOut, TakingOff, Gone }

public enum Cause : byte { LateArrival, Deplaning, Unloading, Cleaning, Fuel, Bags, Boarding, HeldForPassengers, Tug, Taxiway, Emergency }

public enum MissReason : byte { CheckInLine, SecurityLine, ArrivedLate, SlowWalk, InShopOrToilet, GateLine, NoRoute }

/// <summary>Live state of one flight.</summary>
public sealed class Flight(FlightPlan plan, int index)
{
    public readonly FlightPlan Plan = plan;
    public readonly int Index = index;
    public FlightPhase Phase;
    public int Expected, Boarded, Missed;
    public int ArrivalsAboard, ArrivalBags, ArrivalBagsPicked, ArrivalBagsUnloaded, ArrivalBagsOnCarousel;
    public int BagsAccepted, BagsSorted, BagsLoaded, BagsOnCarts, BagsLost;
    public double BoardingOpenedAt = -1;
    public bool Cleaned, Fueled, BoardingOpen, DoorsClosed, ReadyToPush;
    public float CleaningLeft = -1, FuelLeft = -1, DeplaneTimer;
    public double OnStandAt = -1, PushedAt = -1, DoorsClosedAt = -1, LandedAt = -1, TookOffAt = -1;
    public readonly float[] Delay = new float[Enum.GetValues<Cause>().Length];
    public Cause? Blocker;
    public int ClaimId;
    internal int bagsClaimed;
    /// <summary>Taken off today's plan before anything happened. It counts for nothing.</summary>
    public bool Dropped;
    public float DepartureTime => Plan.Departs * Tuning.SecondsPerGameMinute;
    public float ArrivalTime => Plan.Arrives * Tuning.SecondsPerGameMinute;
    public bool Deplaned => ArrivalsAboard == 0;
    public bool Unloaded => ArrivalBagsUnloaded >= ArrivalBags;
    public double MinutesLate => PushedAt < 0 ? 0 : Math.Max(0, (PushedAt - DepartureTime) / Tuning.SecondsPerGameMinute);
    public bool OnTime => PushedAt >= 0 && MinutesLate <= Tuning.OnTimeGraceMinutes;
    public Cause WorstCause => (Cause)Array.IndexOf(Delay, Delay.Max());
}

public sealed class Plane
{
    public required Flight Flight;
    public Vector2 Pos;
    public float Heading;       // radians, 0 = east, pi/2 = south
    public float Speed, Height;
    public Vector2[] Path = [];
    public int Leg;
    public bool Backward, Waiting;
    public float WaitTime;
    public bool OnRunway, AtHold;
    internal float creep;       // seconds left of easing past a standoff
}

/// <summary>Fixed airfield of the prototype. North is negative Y; the terminal starts at Y = 0.</summary>
public static class Airfield
{
    public const float RunwayY = -165, RunwayWest = -250;
    public const float TaxiwayY = -92, HoldY = -122, WestLink = -200, StandY = -30;
    /// <summary>The short runway of a private airfield can later be extended eastward for airliners.</summary>
    public static float RunwayEast(bool longRunway) => longRunway ? 520 : 262;
    public static float EastLink(bool longRunway) => longRunway ? 345 : 222;
    public static Vector2 Stand(int s) => new(Layout.StandX(s), StandY);
    /// <summary>The front door, where stairs stand. Planes park nose toward the terminal.</summary>
    public static Vector2 PlaneDoor(FlightPlan f) => f.Private ? new(Layout.StandX(f.Stand) - 2, StandY + 2) : new(Layout.StandX(f.Stand) + 3.2f, StandY + 13);
    public static float NorthRoadY => -4;

    /// <summary>Rounds the corners of a route so planes turn smoothly.</summary>
    public static Vector2[] Smooth(float radius, params Vector2[] pts)
    {
        var path = new List<Vector2> { pts[0] };
        for (int i = 1; i < pts.Length - 1; i++)
        {
            Vector2 a = pts[i - 1], b = pts[i], c = pts[i + 1];
            float r = MathF.Min(radius, MathF.Min(Vector2.Distance(a, b), Vector2.Distance(b, c)) * 0.5f);
            Vector2 p = b + Vector2.Normalize(a - b) * r, q = b + Vector2.Normalize(c - b) * r;
            for (int k = 0; k <= 8; k++)
            {
                float t = k / 8f;
                path.Add((1 - t) * (1 - t) * p + 2 * t * (1 - t) * b + t * t * q);
            }
        }
        path.Add(pts[^1]);
        return [.. path];
    }
}
