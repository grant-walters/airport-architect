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

/// <summary>
/// Finds things that are close together without comparing each with every other. The ground is cut into 8 m squares and each square
/// keeps a chain of who is in it. Squares may share a chain, so a caller still has to check the distance.
/// </summary>
public sealed class Nearby
{
    const float Cell = 8; const int Chains = 1024;
    readonly int[] head = new int[Chains]; int[] next = [], place = [];
    static int Chain(int x, int y) => (x * 73 + y * 1031) & (Chains - 1);
    static int Of(Vector2 p) => Chain((int)MathF.Floor(p.X / Cell), (int)MathF.Floor(p.Y / Cell));

    public void Clear(int count) { Array.Fill(head, -1); if (next.Length < count) { next = new int[count * 2]; place = new int[count * 2]; } }
    public void Add(int n, Vector2 at) { int c = Of(at); place[n] = c; next[n] = head[c]; head[c] = n; }
    public void Move(int n, Vector2 to)
    {
        if (Of(to) == place[n]) return;
        ref int link = ref head[place[n]]; while (link != n) link = ref next[link];
        link = next[n]; Add(n, to);
    }
    /// <summary>Adds everyone within 8 m of a place, and some others, to a list.</summary>
    public void Find(Vector2 at, List<int> found)
    {
        int cx = (int)MathF.Floor(at.X / Cell), cy = (int)MathF.Floor(at.Y / Cell);
        for (int y = cy - 1; y <= cy + 1; y++) for (int x = cx - 1; x <= cx + 1; x++) for (int n = head[Chain(x, y)]; n >= 0; n = next[n]) found.Add(n);
    }
}

/// <summary>Keeps a gap between vehicles that drive the same way.</summary>
public sealed class Traffic
{
    readonly Nearby near = new(); readonly List<int> found = [];
    public void Gather(List<Vehicle> all) { near.Clear(all.Count); for (int n = 0; n < all.Count; n++) near.Add(n, all[n].Pos); }
    public void Moved(int n, Vector2 to) => near.Move(n, to);

    /// <summary>How fast a vehicle may go in a direction: 1 is full speed, and 0 is stopped behind another.</summary>
    public float Pace(List<Vehicle> all, int me, Vector2 d)
    {
        found.Clear(); near.Find(all[me].Pos, found); int first = int.MaxValue; float pace = 1;
        foreach (int n in found) if (n < first && n != me && Behind(all[me], all[n], d) is < 1 and var p) { first = n; pace = p; }      // the first in the list decides
        return pace;
    }

    public static float Behind(Vehicle v, Vehicle o, Vector2 d)
    {
        if (o.Route.Count == 0 || Vector2.Dot(o.Face, d) < 0.7f) return 1;
        var gap = o.Pos - v.Pos;
        float ahead = Vector2.Dot(gap, d), side = MathF.Abs(gap.X * d.Y - gap.Y * d.X);
        return ahead > 0.1f && ahead < 6.5f && side < 1.2f ? ahead < 5f ? 0 : 0.5f : 1;
    }
}
