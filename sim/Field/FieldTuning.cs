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
    /// <summary>Minutes a pilot waits for an answer: this share of the time until the flight, within these limits. The further out, the longer. Guesses.</summary>
    public const float AnswerShare = 0.75f, AnswerLeast = 30, AnswerMost = 240;
    /// <summary>Minutes before a flight later the same day at which its pilot asks. A guess.</summary>
    public const float AskLeast = 75, AskMost = 240;
    public const float VisitorsPerDay = 9f;         // at a goodwill of 50, on a weekday
    public const float WeekendFactor = 1.4f;
    public const int SlotStep = 5, OfferWithin = 150;
    public const float AskApart = 6;                // minutes between two requests, unless the second is in a hurry
    /// <summary>
    /// Moving someone. A pilot's slack is their patience plus 15 minutes. Up to MoveSure of it they always say yes, from MoveNever on they never do, and in between it gets less likely in a straight line.
    /// </summary>
    public const double MoveSure = 0.4, MoveNever = 2.4;
    /// <summary>
    /// Some pilots mind one thing more than the rest: the first time, the last time, or how long they get. What they mind counts as this much further, and the rest as less.
    /// CareShare is how many mind each of the three. Guesses.
    /// </summary>
    public const double CareShare = 0.17, CareMore = 2.5, CareLess = 0.5;
    public const int MostNoes = 2, MoveNotice = 20, ShortestStay = 30;
    /// <summary>Minutes people who are ready to go will wait when their flight is moved. For longer they go home first. A guess.</summary>
    public const float WaitAboard = 100;
    /// <summary>Minutes a parking spot is kept free before a visitor lands, and after they should have left, in case they are early or late. Guesses.</summary>
    public const int HeldBefore = 10, HeldAfter = 20;
    /// <summary>Minutes a pilot circles for a parking spot before it costs goodwill. From there it grows with every minute. A guess.</summary>
    public const float SpotPatience = 5;
    public const float LateAfter = 15, GiveUpAfter = 50;
    public const int MaxSeveralDays = 3;
    /// <summary>In daylight somebody turns up after this many minutes without a request, so there is always something to answer soon.</summary>
    public const float QuietAtMost = 75;

    // Weather. How often it comes, when and how strong are guesses, made so that about half of all days have some, without thunderstorms, which are off unless switched on. That fog comes early and
    // lifts in the morning, and that wind is strongest and thunderstorms most common after noon, is true in life. So is stopping all work outside while lightning is close. How much wind a plane takes is in data/field-planes.json.
    // Begins is in minutes since midnight and Lasts in minutes, each from the least to the most.
    public const int FirstWeatherDay = 3;
    public const double FogChance = 0.17, WindChance = 0.14, RainChance = 0.22, StormChance = 0.10;     // for each day. Never more than one of them on a day
    public static readonly (int from, int to) FogBegins = (6 * 60, 6 * 60), FogLasts = (90, 180), WindBegins = (11 * 60 + 30, 14 * 60 + 30), WindLasts = (90, 190), WindKnots = (17, 26), StormBegins = (13 * 60, 16 * 60 + 30), StormLasts = (40, 75), RainBegins = (7 * 60, 14 * 60), RainLasts = (120, 300);
    public const double WetGap = 5;                 // more minutes between two landings in the rain
    public const float WaitedOut = -0.25f;          // goodwill for a flight that had to wait for the weather. Moving it in time costs nothing
    public const int HoldNotice = 60;               // minutes before a flight at which its pilot gives up on flying through it
    public const int ForecastToday = 6 * 60 + 5, ForecastAhead = 17 * 60;
    public const double WeatherMargin = 2, TurnBackWithin = 10;     // minutes to spare for a plane that sets off before bad weather, and how long one caught at the runway looks for a way back
    public const int BeamCost = 900; public const float BeamHours = 6;

    // Goodwill, 0 to 100
    public const float GoodFlight = 0.32f, Ignored = -1.5f, LongWait = -1.2f, Diverted = -3f, NoFuel = -0.35f, BrokenPromise = -1f, BrokenPromiseSoon = -2.5f, Evicted = -4f, Bench = 0.04f;
    public const int UsefulBenches = 4;

    // Leases
    public const int LeaseDays = 10;
    public const float RenewMood = 35;
    public const float ApplicantsPerDay = 1.1f;     // at a goodwill of 50

    // Money
    public const float VisitorNight = 70;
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
