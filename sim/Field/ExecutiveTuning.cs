namespace AirportSim;

/// <summary>
/// Numbers for the second stage, the executive airport. All of them are guesses to be tested by playing. What each plane expects and pays
/// is in data/field-planes.json, what buildings cost is in data/field-things.json, and what comfort needs is in data/comfort.json.
/// </summary>
public static class ExecutiveTuning
{
    // Starting straight in this stage
    public const float StartingMoney = 12_000, StartingGoodwill = 68;
    /// <summary>Guesses: enough to try several levels of terminal in one sitting, and to go on building right away.</summary>
    public const float TerminalStartMoney = 25_000, BusyStartMoney = 15_000;

    // Who comes
    public const float JetsPerDay = 7f;           // at a goodwill of 50, on a weekday, shared between the planes that can come
    public const float WeekendFactor = 0.7f;        // private jets are mostly for work
    public const float CuriousShare = 0.4f;        // how much of the usual traffic tries you when comfort is one level short
    public const float ShedShare = 0.08f;          // and with only a shed to wait in: a Jack Air every few days, and nothing else
    public const float OwnersPerDay = 0.55f;        // people who would like hangar space, at a goodwill of 50
    public const int MostOwnersWaiting = 3;

    // Asking and leaving. Nobody knows exactly when a meeting ends.
    public const float AnswerMinutes = 20;
    public const int NoticeLeast = 30, NoticeSteps = 3;     // minutes of warning before a jet wants to leave: 30, 35 or 40
    public const float EarlierBy = 70, LaterBy = 100;       // how far the real departure can be from the time first given
    public const float DecideWithin = 12;                   // minutes to let an impatient jet go first
    public const int MoveOthersWithin = 60;
    public const float MovedForJet = -0.7f;                 // goodwill, from each flight that had to make way

    // What guests think of it, from 1 to 5 stars
    public const float LateLanding = 10, LateLeaving = 10, VeryLateLeaving = 25;
    public static readonly float[] StarGoodwill = [0, -3.5f, -1.8f, 0.2f, 0.9f, 1.6f];
    public const float Tip = 0.15f;                 // of the landing fee, for five stars

    // The terminal
    public const float CrowdedFor = 720;            // minutes that people remember standing around
    public const float CrowdedAfter = 6;            // minutes without enough seats before it counts
    public const int DaysToFix = 3;
    public const float CartSpeed = 7f, RideSpeed = 13f;
    public const float BoardEarly = 4;

    // Fuel trucks
    public const int TruckCost = 3200, MostTrucks = 3;       // for each depot, which comes with one
    public const float TruckWage = 95, Tank = 12, RefillMinutes = 18, TruckSpeed = 8;
    public const float WaitForFuel = 35;

    // Runway lights
    public const int LightsCost = 55; public const float LightsHours = 0.3f;    // for one section of 9 metres
    public const int LitDawn = 5 * 60 + 30, LitDusk = 22 * 60, LitWorkFrom = 22 * 60 + 30, LitWorkTo = 5 * 60;

    // What the next stage asks for
    public const int GoalComfort = 4, GoalJets = 100, GoalBased = 3; public const float GoalGoodwill = 80;
}
