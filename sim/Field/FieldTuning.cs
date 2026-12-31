namespace AirportSim;

/// <summary>
/// Numbers for the first stage, the recreational airfield. Prices follow docs/design.md. Everything here is a guess to be
/// tested by playing, unless it says otherwise. What planes and buildings cost is in data/field-planes.json and data/field-things.json.
/// </summary>
public static class FieldTuning
{
    public const float StartingMoney = 6000;
    public const int StartingGoodwill = 45;

    // The flying day, in minutes since midnight. There are no lights, so everyone must be down by dusk.
    public const int Dawn = 6 * 60 + 30, Dusk = 18 * 60 + 45;
    public const int NightWorkFrom = 19 * 60 + 15, NightWorkTo = 6 * 60;

    // Flying. Planes slow down less well on dirt (true in life; the amounts are guesses).
    public const float DirtBrake = 3.0f, PavedBrake = 4.5f, DirtPull = 2.3f, PavedPull = 3.2f;
    public const int TouchdownSection = 3;
    public const float Approach = 600;              // metres before touchdown where a landing begins and the runway is taken
    public const float DirtTaxi = 7f, PavedTaxi = 11f, TurnSpeed = 4f;
    public const float FollowGap = 21f;             // metres between the middles of two taxiing planes

    public const float TaxiMargin = 4, TaxiWaitAtMost = 45;     // seconds of play between two planes at a crossing, and the longest a plane sets off for if it will have to stop on the way
    public const float QueueFrom = 25;               // seconds of taxiing from which a plane sets off although another still waits at the same runway entry

    // Requests
    public const float AnswerMinutes = 30, AnswerMinutesAhead = 180;
    public const float VisitorsPerDay = 9f;         // at a goodwill of 50, on a weekday
    public const float WeekendFactor = 1.4f;
    public const int SlotStep = 5, OfferWithin = 150;
    public const float AskApart = 6;                // minutes between two requests, unless the second is in a hurry
    /// <summary>
    /// Moving someone. A pilot's slack is their patience plus 15 minutes. Up to MoveSure of it they always say yes, from MoveNever on they never do, and in between it gets less likely in a straight line.
    /// </summary>
    public const double MoveSure = 0.4, MoveNever = 2.4;
    public const int MostNoes = 2, MoveNotice = 20, ShortestStay = 30;
    /// <summary>Minutes people who are ready to go will wait when their flight is moved. For longer they go home first. A guess.</summary>
    public const float WaitAboard = 100;
    public const float LateAfter = 15, GiveUpAfter = 50;
    public const int MaxSeveralDays = 3;
    /// <summary>In daylight somebody turns up after this many minutes without a request, so there is always something to answer soon.</summary>
    public const float QuietAtMost = 75;

    // Goodwill, 0 to 100
    public const float GoodFlight = 0.32f, Ignored = -1.5f, LongWait = -1.2f, Diverted = -3f, NoFuel = -0.35f, BrokenPromise = -1f, BrokenPromiseSoon = -2.5f, Evicted = -4f, Bench = 0.04f;
    public const int UsefulBenches = 4;

    // Leases
    public const int LeaseDays = 10;
    public const float RenewMood = 35;
    public const float ApplicantsPerDay = 1.1f;     // at a goodwill of 50

    // Money
    public const float VisitorNight = 55;
    public const float BuilderWage = 45, ClerkWage = 90;    // per day
    public const float SellShare = 0.5f;            // what you get back for something already built
    public const int TruckCost = 2500, BuildersPerTruck = 2, MaxTrucks = 6;

    // Surfaces. Prices and builder hours are for one tile, 9 by 9 metres.
    public const int DirtTaxiCost = 45, PavedTaxiCost = 150, RoadCost = 30, DirtRunwayCost = 35, PavedRunwayCost = 75;
    public const float DirtTaxiHours = 0.15f, PavedTaxiHours = 0.75f, RoadHours = 0.25f, DirtRunwayHours = 0.35f, PavedRunwayHours = 0.4f;
    public const float ClearHours = 0.15f;

    // Getting about, in metres a second
    public const float CarSpeed = 11f, TruckRoadSpeed = 11f, TruckGrassSpeed = 5f, Walk = 1.9f;
    /// <summary>Meters: from how far a truck waiting at a runway moves aside for a plane, and how far off the plane's way it goes. Guesses.</summary>
    public const float TruckSeesPlane = 40f, TruckRoom = 10f;
    public const int CarSpaces = 8;
    public const int ShowUpEarliest = 45, ShowUpLatest = 28;    // minutes before a takeoff

    // What the next stage asks for
    public const float GoalGoodwill = 65; public const int GoalFlights = 130, GoalHangars = 4, GoalRunway = 50;
}
