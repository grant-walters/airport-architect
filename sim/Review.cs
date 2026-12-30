namespace AirportSim;

public sealed record ReviewLine(string Text, float Cost, System.Numerics.Vector2? At, int FlightIndex = -1);

/// <summary>The end-of-day report: what went wrong, ranked by what it cost.</summary>
public sealed class Review
{
    public int Flights, OnTime, Passengers, Boarded, Missed, MissedOurFault, BagsLost;
    public int Drivers, Spaces;
    public float Fees, Landing, Fuel, EmergencyCosts, Parking, Food, Wages, DelayCosts, MissedCosts, BagCosts, MoodAverage;
    public List<ReviewLine> Lines = [];
    public float Result => Fees + Landing + Fuel + Parking + Food - Wages - DelayCosts - MissedCosts - BagCosts - EmergencyCosts;
    public string Grade
    {
        get
        {
            float onTime = Flights == 0 ? 0 : (float)OnTime / Flights, made = Passengers == 0 ? 0 : (float)Boarded / Passengers;
            float s = onTime * 0.5f + made * 0.3f + Math.Clamp(MoodAverage / 80f, 0, 1) * 0.2f;
            return s switch { > 0.95f => "A", > 0.85f => "B", > 0.7f => "C", > 0.5f => "D", _ => "F" };
        }
    }
}
