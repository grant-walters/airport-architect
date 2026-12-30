using System.Numerics;

namespace AirportSim;

public enum VehicleKind : byte { FuelTruck, BagCart, Tug }
public enum Job : byte { None, Fuel, UnloadPlane, BagsToClaim, FetchBags, LoadPlane, Push, Return }

public sealed class Vehicle
{
    public int Id;
    public VehicleKind Kind;
    public Job Job;
    public Flight? Flight;
    public Vector2 Pos, Face = new(1, 0), Home;
    public readonly List<Vector2> Route = [];
    public bool Working;
    public float Timer;
    public int Bags;
    public bool Idle => Job is Job.None or Job.Return;
    public string Describe() => Job switch
    {
        Job.None => "Idle at the depot",
        Job.Return => "Driving back to the depot",
        Job.Fuel => $"Fueling {Flight!.Plan.Code}",
        Job.UnloadPlane => $"Collecting arriving bags from {Flight!.Plan.Code}",
        Job.BagsToClaim => $"Taking {Bags} bags to baggage claim",
        Job.FetchBags => $"Fetching bags for {Flight!.Plan.Code} from the sorting room",
        Job.LoadPlane => $"Taking {Bags} bags to {Flight!.Plan.Code}",
        _ => $"Pushing back {Flight!.Plan.Code}",
    };
}

/// <summary>
/// The service road is a U round the terminal: up the west side, along the north, down the east.
/// Position along it is one number, which keeps routing and queueing simple.
/// </summary>
public static class ServiceRoad
{
    const float West = -5, East = Layout.W + 5, South = 50, North = -4;
    const float L1 = South - North, L2 = East - West;

    public static Vector2 At(float s) =>
        s < L1 ? new(West, South - s) : s < L1 + L2 ? new(West + s - L1, North) : new(East, North + s - L1 - L2);

    /// <summary>The closest point on the road to a place, as a distance along it.</summary>
    public static float Nearest(Vector2 p)
    {
        if (p.Y <= 0) return L1 + Math.Clamp(p.X - West, 0, L2);
        float dw = MathF.Abs(p.X - West), de = MathF.Abs(East - p.X), dn = p.Y - North;
        if (dn < dw && dn < de) return L1 + Math.Clamp(p.X - West, 0, L2);
        return dw <= de ? Math.Clamp(South - p.Y, 0, L1) : L1 + L2 + Math.Clamp(p.Y - North, 0, L1);
    }

    public static void Drive(Vehicle v, Vector2 to)
    {
        v.Route.Clear();
        float a = Nearest(v.Pos), b = Nearest(to), dir = MathF.Sign(b - a);
        // Keep right: shift the lane sideways by the direction of travel.
        Vector2 Lane(float s)
        {
            var p = At(s); var q = At(s + 0.01f) - At(s - 0.01f);
            if (q.LengthSquared() < 1e-9f) return p;
            q = Vector2.Normalize(q) * dir;
            return p + new Vector2(-q.Y, q.X) * 1.5f;
        }
        v.Route.Add(Lane(a));
        if (dir > 0) { if (a < L1 && b > L1) Corner(West, North, 1); if (a < L1 + L2 && b > L1 + L2) Corner(East, North, 2); }
        if (dir < 0) { if (a > L1 + L2 && b < L1 + L2) Corner(East, North, 2); if (a > L1 && b < L1) Corner(West, North, 1); }
        v.Route.Add(Lane(b));
        v.Route.Add(to);
        void Corner(float x, float y, int which)
        {
            float inside = dir > 0 ? 1.5f : -1.5f;   // clockwise traffic keeps to the inside
            v.Route.Add(new(x + (which == 1 ? inside : -inside), y + inside));
        }
    }
}
