// Vehicles on a grid of roads, turning at random crossings, with people walking about. For the driving model in DrivePath.cs.
using System.Diagnostics;
using System.IO.Hashing;
using System.Numerics;
using System.Runtime.InteropServices;
using AirportSim;

sealed class Town
{
    const float Block = 60; readonly int blocks; readonly Random rng = new(3); readonly List<Driver> all = []; readonly List<(int x, int y)> at = []; readonly List<Crosser> people = []; readonly List<Vector2> walk = []; readonly RightOfWay way = new();
    public double DecideMs, MoveMs; public readonly List<double> Decisions = []; readonly XxHash64 hash = new(); public string Print => hash.GetCurrentHashAsUInt64().ToString("x16") + $" gave up {way.GaveUp}";
    public Town(int vehicles, int walkers)
    {
        blocks = Math.Max(2, (int)MathF.Sqrt(vehicles / 2.5f)); VehicleShape[] kinds = [VehicleShape.FuelTruck, VehicleShape.BagCart, VehicleShape.Tug, VehicleShape.Car];
        for (int i = 0; i < vehicles; i++) { int x = rng.Next(blocks), y = rng.Next(blocks); var d = new Driver(kinds[i % 4]); d.Put(new(x * Block + 12 + i % 4 * 11, y * Block + 2), new(1, 0)); all.Add(d); at.Add((x + 1, y)); }
        for (int i = 0; i < walkers; i++) { people.Add(new(new(rng.NextSingle() * blocks * Block, rng.NextSingle() * blocks * Block), 0.9f, 8)); walk.Add(new(rng.NextSingle() * 2 - 1, rng.NextSingle() * 2 - 1)); }
    }
    void Send(int i)
    {   // along a few blocks, keeping right
        var road = new List<Vector2> { all[i].Now.At }; var (x, y) = at[i]; var last = all[i].Now.Face; int legs = 3;
        for (int k = 0; k < legs; k++)
        {
            (int dx, int dy)[] ways = [(1, 0), (-1, 0), (0, 1), (0, -1)]; var (dx, dy) = ways[rng.Next(4)];
            if (x + dx < 0 || y + dy < 0 || x + dx > blocks || y + dy > blocks || Vector2.Dot(new(dx, dy), last) < -0.5f) { k--; continue; }
            var from = new Vector2(x, y) * Block; var side = new Vector2(-dy, dx) * 2 + new Vector2(-last.Y, last.X) * 2; if (Vector2.Dot(new(dx, dy), last) > 0.5f) side /= 2;
            road.Add(from + side); last = new(dx, dy); x += dx; y += dy;
        }
        road.Add(new Vector2(x, y) * Block + new Vector2(-last.Y, last.X) * 2 - last * 12); at[i] = (x, y); all[i].Go(road, null, [], new DriveSpace());
    }
    public void Step(float dt)
    {
        for (int i = 0; i < all.Count; i++) if (all[i].Left < 0.5f) Send(i);
        for (int i = 0; i < people.Count; i++) people[i] = people[i] with { At = people[i].At + walk[i] * dt };
        long t = Stopwatch.GetTimestamp(); way.Decide(dt, all, people); double ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds; DecideMs += ms; Decisions.Add(ms);
        t = Stopwatch.GetTimestamp(); foreach (var d in all) d.Advance(dt, 1); MoveMs += Stopwatch.GetElapsedTime(t).TotalMilliseconds;
        foreach (var d in all) hash.Append(MemoryMarshal.AsBytes<float>(new[] { d.Now.At.X, d.Now.At.Y, d.Now.Angle, d.Speed }));
    }

    public static void Run()
    {
        foreach (int n in new[] { 12, 50, 200, 500 })
        {
            var town = new Town(n, n); for (int i = 0; i < 200; i++) town.Step(0.1f);
            town.DecideMs = town.MoveMs = 0; town.Decisions.Clear(); for (int i = 0; i < 300; i++) town.Step(0.1f);
            Bench.Show($"{n} vehicles, who gives way", [.. town.Decisions]); Console.WriteLine($"    moving them all {town.MoveMs / 300:F3} ms, {town.Print}");
        }
    }
    public static string Fingerprint(int n) { var t = new Town(n, n); for (int i = 0; i < 1200; i++) t.Step(i % 3 == 0 ? 0.05f : 0.1f); return t.Print; }
}
