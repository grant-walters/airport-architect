namespace AirportSim;

/// <summary>
/// Every number a designer might want to change. Times are in simulation seconds, which are
/// real seconds at normal speed. One game hour is 5 real minutes, so 1 game minute = 5 seconds.
/// </summary>
public static class Tuning
{
    public const float Tick = 0.1f;
    public const float SecondsPerGameMinute = 5f;
    public const int DayStartMinute = 4 * 60 + 15;

    // Passengers
    public const float WalkSpeed = 1.9f;
    public const float WalkSpeedSpread = 0.35f;
    public const float LostSpeedFactor = 0.72f;     // can't see the destination or a sign
    public const float HurryFactor = 1.35f;
    public const float BagShare = 0.6f;
    public const float SignRange = 16f;
    public const int EarliestArrival = 120;         // game minutes before departure
    public const int LatestArrival = 50;

    // Stations: seconds per person
    public const float CheckInTime = 8f;
    public const float HandCarriedBagTime = 5f;     // extra when a desk has no belt
    public const float SecurityTime = 2f;           // 150 an hour per lane
    public const float SecurityWalkThrough = 5f;
    public const float ToiletTime = 10f;
    public const float FoodTime = 4f;
    public const float GateScanTime = 1.2f;
    public const float SorterTime = 1.6f;
    public const float QueueTargetMinutes = 15f;    // longer than this is the airport's fault

    // Baggage
    public const float BeltStep = 0.4f;             // seconds to move half a metre
    public const int SortBuffer = 40;
    public const int CartCapacity = 45;
    public const float CartLoadPerBag = 0.25f;
    public const float CarouselPerBag = 0.35f;

    // Turnaround
    public const int TurnaroundMinutes = 60;
    public const float DeplanePerPerson = 0.45f;
    public const float CleaningBase = 15f;
    public const float CleaningPerSeat = 0.12f;
    public const float FuelBase = 25f;
    public const float FuelPerSeat = 0.3f;
    public const int BoardingOpensMinutes = 35;
    public const int DoorsCloseMinutes = 5;
    public const int MaxDoorHoldMinutes = 10;
    public const int MaxBagHoldMinutes = 20;
    public const int OnTimeGraceMinutes = 3;

    // Airfield
    public const float TaxiSpeed = 13f;
    public const float PushSpeed = 3.5f;
    public const float PlaneSpacing = 58f;
    public const float VehicleSpeed = 9f;

    // Money
    public const int StartingBudget = 175_000;
    public const float FeePerPassenger = 22f;
    public const float ParkingPerPassenger = 4f;
    public const float FoodSale = 11f;
    public const float MissedFlightCost = 90f;
    public const float LostBagCost = 60f;
    public const float DelayCostPerMinute = 120f;
    public const float CleanerWagePerHour = 18f;
    public const float VehicleCostPerHour = 20f;
}
